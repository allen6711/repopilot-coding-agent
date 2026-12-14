"""Run each allow-listed test filter on a clean, unchanged copy of its synthetic fixture."""

import argparse
from datetime import datetime, timezone
import json
import os
from pathlib import Path
import re
import shutil
import subprocess
import tempfile
import uuid

from benchmark import INPUTS, clean_revision, command, snapshot


IMAGE = "repopilot/fixture-dotnet:1"
SUMMARY = re.compile(r"Failed:\s+(\d+),\s+Passed:\s+(\d+),\s+Skipped:\s+(\d+),\s+Total:\s+(\d+)")


def counts(output, status):
    matches = SUMMARY.findall(output)
    if len(matches) != 1:
        raise ValueError("Expected a single completed test suite")
    failed, passed, skipped, total = map(int, matches[0])
    if (status != int(failed > 0) or total == 0 or skipped or total != failed + passed):
        raise ValueError("Test summary and exit code do not describe a complete suite")
    return {"failed": failed, "passed": passed, "skipped": skipped, "total": total}


def unchanged(task, fixture, directory, image):
    config = json.loads((fixture / "repopilot.fixture.json").read_bytes())
    sandbox = config["sandbox"]
    name = task["baselineTestCommand"]
    if name != task["successTestCommand"] or sandbox["image"] != IMAGE:
        raise ValueError("This probe needs the same test before and after a change")
    argv, = [entry["argv"] for entry in config["commands"] if entry["name"] == name]
    if len(argv) != 5 or argv[:2] != ["dotnet", "test"] or argv[3] != "--filter":
        raise ValueError("Unexpected fixture test command")
    workspace = Path(directory) / "workspace"
    shutil.copytree(fixture, workspace)
    container = "repopilot-probe-" + uuid.uuid4().hex
    uid = os.getuid() or 1000
    gid = os.getgid() or 1000
    args = [
        "docker", "run", "--rm", "--name", container, "--network", "none",
        "--cap-drop", "ALL", "--security-opt", "no-new-privileges", "--read-only",
        "--tmpfs", "/tmp:rw,noexec,nosuid,size=256m", "--user", f"{uid}:{gid}",
        "--memory", f"{sandbox['memoryMegabytes']}m", "--cpus", str(sandbox["cpuCount"]),
        "--pids-limit", str(sandbox["pidsLimit"]), "--workdir", "/workspace",
        "--mount", f"type=bind,src={workspace},dst=/workspace", image, *argv,
    ]
    try:
        result = subprocess.run(args, capture_output=True, text=True, timeout=sandbox["timeoutSeconds"])
    except subprocess.TimeoutExpired:
        subprocess.run(["docker", "stop", "--time", "2", container], check=False)
        raise
    observed = counts(result.stdout, result.returncode)
    condition = task["successCondition"]
    kind = condition["type"]
    if kind == "tests_pass_and_baseline_failed":
        passes = False
    elif kind == "tests_pass":
        passes = result.returncode == 0
    elif kind == "output_matches":
        passes = result.returncode == 0 and bool(re.search(condition["pattern"], result.stdout))
    else:
        raise ValueError("Unsupported grading rule")
    return {"taskId": task["id"], "command": name, **observed, "conditionMetUnchanged": passes}


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("report", type=Path, help="New JSON file for the negative control")
    args = parser.parse_args()
    revision = clean_revision()
    image = command("docker", "image", "inspect", IMAGE, "--format", "{{.Id}}")
    if args.report.exists():
        raise SystemExit("Choose a new report path.")
    rows = []
    started = datetime.now(timezone.utc).isoformat()
    with tempfile.TemporaryDirectory(prefix="repopilot-controls-") as folder:
        hashes = snapshot(revision, folder)
        tasks = sorted((Path(folder) / "evals/tasks").glob("*.json"))
        for path in tasks:
            task = json.loads(path.read_bytes())
            fixture = "evals/fixtures/" + task["repositorySlug"]
            if fixture not in INPUTS[1:]:
                raise ValueError("Unsupported fixture")
            with tempfile.TemporaryDirectory(prefix="repopilot-test-") as copy:
                print(task["id"], flush=True)
                rows.append(unchanged(task, Path(folder) / fixture, copy, image))
    report = dict(source=revision, started=started, image=image, inputsSha256=hashes, rows=rows)
    args.report.parent.mkdir(parents=True, exist_ok=True)
    with args.report.open("x", encoding="utf-8") as file:
        json.dump(report, file, indent=2)
        file.write("\n")


if __name__ == "__main__":
    main()
