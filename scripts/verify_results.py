"""Check the published retrieval rows, recompute metrics and render the figure offline."""

import argparse
import hashlib
import json
import math
import re
from pathlib import Path
import statistics

from benchmark import ROOT, INPUTS, command, digest


RESULTS = ROOT / "evals/results"
RUNS = RESULTS / "20261214-retrieval"
NAMES = ["original", "ordered", "snapshot"]


def check(ok, message):
    if not ok:
        raise ValueError(message)


def load(path):
    return json.loads(path.read_bytes())


def normalize(paths):
    return [path.replace("\\", "/").casefold() for path in paths]


def score(report, tasks):
    rows = report["tasks"]
    check(report["recallDepth"] == 5 and report["taskSetSize"] == len(tasks), "Wrong population or depth")
    check([row["taskId"] for row in rows] == sorted(tasks), "Missing, duplicated or unordered task")
    hits = []
    recalls = []
    for row in rows:
        task = tasks[row["taskId"]]
        gold = set(normalize(task["relevantFiles"]))
        top = normalize(row["topPaths"])
        check(gold and gold == set(normalize(row["relevantFiles"])), f"Bad labels for {task['id']}")
        check(row["repositorySlug"] == task["repositorySlug"], "Fixture mismatch")
        check(len(top) == len(set(top)) <= 5, "Expected up to five distinct paths")
        found = gold.intersection(top)
        check(bool(found) is row["relevantFileInTop5"], f"Wrong hit for {task['id']}")
        hits.append(bool(found))
        recalls.append(len(found) / len(gold))
    check(report["relevantFileInTopFive"] == sum(hits), "Wrong hit count")
    check(report["recallAt5"] == round(statistics.mean(hits), 4), "Wrong task hit rate")
    return {"hits": sum(hits), "n": len(hits), "fileRecall": statistics.mean(recalls)}


def verify_run(directory, tasks, strict=True):
    manifest = load(directory / "manifest.json")
    check(manifest["format"] == 1 and manifest["concurrency"] == 1, "Unexpected manifest")
    for name in ("retrieval.json", "replay.json"):
        actual = hashlib.sha256((directory / name).read_bytes()).hexdigest()
        check(actual == manifest["sha256"][name], f"Checksum mismatch for {directory / name}")
    for path in INPUTS:
        paths = command("git", "ls-files", "--", path).splitlines()
        check(digest((p, (ROOT / p).read_bytes()) for p in paths) == manifest["inputsSha256"][path],
              f"Input drift in {path}")
    report = load(directory / "retrieval.json")
    result = score(report, tasks)
    meta = load(directory / "replay.json")
    ranks = meta["rankings"]
    times = meta["milliseconds"]
    names = ["initial", *(f"warm{i}" for i in range(1, 6)), "rebuilt"]
    check(meta["taskIds"] == sorted(tasks), "Timing keys differ from task IDs")
    check(list(ranks) == names == list(times), "Missing or unexpected pass")
    check(ranks["initial"] == [row["topPaths"] for row in report["tasks"]], "Initial ranking mismatch")
    changes = {}
    for key in names:
        check(len(ranks[key]) == len(times[key]) == len(tasks), f"Short pass {key}")
        check(all(math.isfinite(x) and x > 0 for x in times[key]), f"Bad timing in {key}")
        rows = [dict(row, topPaths=paths) for row, paths in zip(report["tasks"], ranks[key])]
        score(dict(report, tasks=rows), tasks)
        changes[key] = sum(a != b for a, b in zip(ranks["initial"], ranks[key]))
        if strict or key != "rebuilt":
            check(changes[key] == 0, f"Path ranking drift in {key}")
    samples = sorted(x for key in names if key.startswith("warm") for x in times[key])
    result.update(rebuildChanges=changes["rebuilt"], queries=len(samples),
                  p50=samples[math.ceil(len(samples) * .50) - 1],
                  p95=samples[math.ceil(len(samples) * .95) - 1])
    return result


def figure(result):
    rows = load(RUNS / "snapshot/retrieval.json")["tasks"]
    bars = []
    for i, (name, suffix) in enumerate([("Orders", "api"), ("Billing", "billing"), ("All tasks", "")]):
        group = [r for r in rows if r["repositorySlug"].endswith(suffix)]
        hits = sum(r["relevantFileInTop5"] for r in group)
        recall = statistics.mean(len(set(normalize(r["topPaths"])) & set(normalize(r["relevantFiles"])))
                                 / len(set(normalize(r["relevantFiles"]))) for r in group)
        y = 128 + i * 76
        bars.append(f'<text x="30" y="{y + 22}" font-weight="bold">{name}</text>')
        for offset, value, color, label in [
            (0, hits / len(group), "#135c90", f"{hits}/{len(group)} ({hits / len(group):.1%})"),
            (22, recall, "#08796c", f"{recall:.1%}"),
        ]:
            bars.append(f'<rect x="150" y="{y + offset}" width="456" height="15" fill="#e7edf2"/>')
            bars.append(f'<rect x="150" y="{y + offset}" width="{456 * value:.2f}" height="15" fill="{color}"/>')
            bars.append(f'<text x="622" y="{y + offset + 13}">{label}</text>')
    content = "\n".join(bars)
    return f"""<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 800 375" role="img" aria-labelledby="title desc">
<title id="title">Retrieval on two synthetic C# repositories</title>
<desc id="desc">{result['hits']} hits in {result['n']} tasks. Mean file recall {result['fileRecall']:.1%}.</desc>
<rect width="800" height="375" fill="#ffffff"/>
<g fill="#152f42" font-family="system-ui,sans-serif" font-size="16">
<text x="30" y="39" font-size="23" font-weight="bold">Retrieval on two synthetic C# repositories</text>
<rect x="30" y="62" width="14" height="14" fill="#135c90"/>
<text x="53" y="75">Task Hit@5</text>
<rect x="185" y="62" width="14" height="14" fill="#08796c"/>
<text x="208" y="75">Mean file recall@5</text>
<g font-size="13" fill="#476075">
<text x="150" y="114">0%</text><text x="378" y="114" text-anchor="middle">50%</text>
<text x="606" y="114" text-anchor="end">100%</text>
</g>
{content}
<text x="30" y="354" font-size="14">Five chunks per query, deduplicated by path after ranking. No model calls.</text>
</g></svg>
"""


def unchanged_controls(tasks):
    recorded = load(RESULTS / "20261214-unchanged.json")
    check(recorded["inputsSha256"] == load(RUNS / "snapshot/manifest.json")["inputsSha256"],
          "The control and retrieval populations differ")
    rows = recorded["rows"]
    check([r["taskId"] for r in rows] == sorted(tasks), "Missing baseline command")
    for row in rows:
        task = tasks[row["taskId"]]
        check(row["command"] == task["baselineTestCommand"] == task["successTestCommand"],
              "A control used a different command")
        check(row["skipped"] == 0 and row["total"] > 0 and
              row["total"] == row["passed"] + row["failed"], "Incomplete test summary")
        rule = task["successCondition"]
        summary = f"Failed:  {row['failed']}, Passed:  {row['passed']}, Skipped:  {row['skipped']},"
        if rule["type"] == "tests_pass_and_baseline_failed":
            check(row["failed"] > 0, "Expected at least one failing test before the change")
            accepted = False
        elif rule["type"] == "output_matches":
            accepted = row["failed"] == 0 and bool(re.search(rule["pattern"], summary))
        else:
            check(rule["type"] == "tests_pass", "Unknown control rule")
            accepted = row["failed"] == 0
        check(accepted is row["conditionMetUnchanged"], "Unexpected result on the unchanged fixture")
    print("Unchanged controls", len(rows), "commands,", sum(r["total"] for r in rows), "test executions,",
          sum(r["conditionMetUnchanged"] for r in rows), "conditions already satisfied")


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--write-figure", action="store_true")
    parser.add_argument("--compare", type=Path, help="Check a fresh benchmark against the snapshot")
    args = parser.parse_args()
    definitions = [load(file) for file in (ROOT / "evals/tasks").glob("*.json")]
    tasks = {t["id"]: t for t in definitions}
    check(len(tasks) == len(definitions) == 30, "Expected 30 unique tasks")
    for name in ["20260926-011429-retrieval.json", "20260926-013445-retrieval.json"]:
        print(name, score(load(RESULTS / name), tasks))
    for name in NAMES:
        result = verify_run(RUNS / name, tasks, strict=name != "original")
        print(name, result)
    unchanged_controls(tasks)
    expected = load(RUNS / "snapshot/retrieval.json")["tasks"]
    check(load(RUNS / "ordered/retrieval.json")["tasks"] == expected, "SQL optimization changed ranks")
    if args.compare:
        print("new run", verify_run(args.compare, tasks))
        check(load(args.compare / "retrieval.json")["tasks"] == expected, "Fresh ranking differs")
    svg = RUNS / "retrieval.svg"
    rendered = figure(result)
    if args.write_figure:
        svg.write_text(rendered, encoding="utf-8")
    check(svg.read_text(encoding="utf-8") == rendered, "Stale figure")


if __name__ == "__main__":
    main()
