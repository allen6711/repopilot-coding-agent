"""Check recorded VSTest observations or repeat the complete Docker control run."""

import argparse
import hashlib
import json
from pathlib import Path
import subprocess
import tempfile

from benchmark import ROOT, INPUTS, clean_revision, command, digest, snapshot


PUBLISHED = ROOT / "evals/results/20261214-grading.json"
SOLUTIONS = ROOT / "evals/controls/v2.json"
PROJECT = "src/RepoPilot.Evals/RepoPilot.Evals.csproj"
DLL = ROOT / "src/RepoPilot.Evals/bin/Debug/net10.0/RepoPilot.Evals.dll"


def check(condition, message):
    if not condition:
        raise ValueError(message)


def read(path):
    return json.loads(path.read_bytes())


def sorted_cases(directory):
    rows = [read(path) for path in sorted(directory.glob("*.json"))]
    for row in rows:
        for name in ("original", "irrelevant", "solution"):
            for item in [row[name], *row[name + "Variants"].values()]:
                item["failingTests"].sort()
    return rows


def validate(report):
    check(report["grader"] == "fixture-v2", "Unknown grader")
    for directory in INPUTS:
        paths = command("git", "ls-files", "--", directory).splitlines()
        actual = digest((p, (ROOT / p).read_bytes()) for p in paths)
        check(actual == report["inputsSha256"][directory], f"Changed inputs in {directory}")
    check(hashlib.sha256(SOLUTIONS.read_bytes()).hexdigest() == report["solutionsSha256"],
          "The control edits have changed")
    rows = report["rows"]
    ids = [r["taskId"] for r in rows]
    check(len(ids) == 30 and ids == sorted(read(SOLUTIONS)), "Expected all 30 task IDs in order")
    baseline = {r["taskId"]: r for r in read(ROOT / "evals/results/20261214-unchanged.json")["rows"]}
    executions = 0
    for row in rows:
        task = row["taskId"]
        for key in ("failed", "passed"):
            check(row["original"][key] == baseline[task][key], f"Changed baseline for {task}")
        for key in ("original", "irrelevant", "solution"):
            for item in [row[key], *row[key + "Variants"].values()]:
                executions += 1
                check(item["failed"] == len(item["failingTests"]) and item["passed"] >= 0
                      and item["passed"] + item["failed"] > 0, f"Invalid test counts for {task}")
    check(executions == 105, "Expected 90 base commands and 15 mutation commands")
    print(f"Verified {len(rows)} tasks, {executions} Docker command observations")


def collect(destination, no_restore):
    revision = clean_revision()
    check(not command("git", "status", "--porcelain", "--", "evals/controls"), "Uncommitted edits")
    destination.mkdir(parents=True, exist_ok=False)
    subprocess.run(["dotnet", "build", PROJECT, "-m:1", "-p:UseSharedCompilation=false",
                    *(["--no-restore"] if no_restore else [])], cwd=ROOT, check=True)
    image = command("docker", "image", "inspect", "repopilot/fixture-dotnet:1", "--format", "{{.Id}}")
    with tempfile.TemporaryDirectory(prefix="repopilot-controls-") as path:
        inputs = snapshot(revision, path)
        controls = Path(path) / "evals/controls"
        controls.mkdir()
        (controls / SOLUTIONS.name).write_bytes(SOLUTIONS.read_bytes())
        subprocess.run(["dotnet", str(DLL), "--collect-controls", "--output", str(destination / "raw")],
                       cwd=path, check=True)
    check(clean_revision() == revision, "Sources changed during collection")
    check(image == command("docker", "image", "inspect", "repopilot/fixture-dotnet:1", "--format", "{{.Id}}"),
          "Sandbox image changed during collection")
    observed = {"grader": "fixture-v2", "source": revision, "image": image, "inputsSha256": inputs,
                "solutionsSha256": hashlib.sha256(SOLUTIONS.read_bytes()).hexdigest(),
                "rows": sorted_cases(destination / "raw")}
    (destination / "observations.json").write_text(json.dumps(observed, indent=2) + "\n", encoding="utf-8")
    validate(observed)
    return observed


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    mode = parser.add_mutually_exclusive_group()
    mode.add_argument("--replay", type=Path, help="Run all controls and compare to published observations")
    mode.add_argument("--collect", type=Path, help="Collect a new observation set without comparing it")
    parser.add_argument("--no-restore", action="store_true", help="Use previously restored packages")
    args = parser.parse_args()
    if args.collect:
        collect(args.collect.resolve(), args.no_restore)
        return
    validate(read(PUBLISHED))
    if args.replay:
        observed = collect(args.replay.resolve(), args.no_restore)
        check(observed["rows"] == read(PUBLISHED)["rows"], "New observations differ from the published set")
        print("All test counts and failure names match the published observations")


if __name__ == "__main__":
    main()
