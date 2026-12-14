# Retrieval experiment

Can a task description locate the files a developer would need to change? Each task supplies
one unmodified query and a set of relevant paths. The retriever sees the description and the
selected fixture. Labels and reference notes stay outside the index.

## Scoring

Take the first five chunks, normalize path separators, then deduplicate paths in rank order
without regard to case. A task contributes one hit if any labeled path appears. For mean file
recall, divide the number of labeled paths returned by the number of labels for that task and
average the 30 fractions. The historical JSON field `recallAt5` stores the task hit rate.

| Task category | Tasks | Hits | Mean file recall@5 |
| --- | ---: | ---: | ---: |
| API behavior | 6 | 6 | 100.0% |
| Bug fix | 8 | 7 | 87.5% |
| Input validation | 6 | 4 | 66.7% |
| Refactor | 5 | 3 | 60.0% |
| Test work | 5 | 5 | 50.0% |
| **All tasks** | **30** | **25** | **75.0%** |

[Orders and Billing results](../evals/results/20261214-retrieval/snapshot/retrieval.json)
contain 12 and 13 hits out of 15 respectively. All five test-writing tasks return one of two
labels. Across the set that gives 20 full recalls, five half recalls and five zeros.

## Replay and timing

The [first archived run](../evals/results/20260926-011429-retrieval.json) recorded 21 hits.
The [revised lexical search](../evals/results/20260926-013445-retrieval.json) recorded 25.
Those reports permit rescoring but lack a full environment manifest. The December experiment
used three successive revisions and fresh PostgreSQL containers. The date in each directory
uses UTC. Each linked directory contains the input hashes, revision, runtime, ranked paths and
per-query times.

| Query implementation | Hit@5 | Changed lists after rebuild | Warm p50 | Warm p95 |
| --- | ---: | ---: | ---: | ---: |
| [90f9227 • original](../evals/results/20261214-retrieval/original) | 25/30 | 7/30 | 4.25 ms | 5.63 ms |
| [9ec227c • stable ordering and candidate join](../evals/results/20261214-retrieval/ordered) | 25/30 | 0/30 | 4.61 ms | 6.37 ms |
| [8038c60 • single statement](../evals/results/20261214-retrieval/snapshot) | 25/30 | 0/30 | 4.17 ms | 5.50 ms |

The original query allowed ties to depend on database order. Both retrieval arms and the
final fused score now break ties by path under C collation and chunk ordinal. The join uses
only candidates from the two rankings. The last change reads the active index version and its
entries in one PostgreSQL statement, eliminating a round trip and the gap during which a rebuild
could replace the selected version. The last two revisions returned the same paths in the same order.

Each run uses the local signed token hash adapter, 384 dimensions, reciprocal rank constant
60 and up to 50 candidates per arm at depth five. Orders has 37 indexed files and 43 chunks,
Billing 35 files and 40 chunks. On an ARM64 Mac with .NET SDK 10.0.302 and PostgreSQL 17.10
with pgvector 0.8.6, the runner issued queries serially in task ID order. The first pass and a
separate rebuild check are excluded from timing percentiles. Five further passes supply 150
samples per revision. Each sample covers local embedding, retrieval and path scoring.
Percentiles use nearest rank. The [replay file](../evals/results/20261214-retrieval/snapshot/replay.json)
also records indexing time separately.

The single-statement version had lower observed warm times than the two preceding versions.
There was one process run per revision. Cache state, Docker scheduling and JIT compilation
could explain small differences. These measurements cannot establish a general speedup or
predict end-to-end agent latency.

## Misses and limits

| Task | Missing label | Highest-ranked file |
| --- | --- | --- |
| `bugfix-order-total-04` | `OrderTotals.cs` | `README.md` |
| `refactor-fee-table-04` | `FeeSchedule.cs` | `AmountValidator.cs` |
| `refactor-receipt-building-05` | `ReceiptFormatter.cs` | `README.md` |
| `validation-postal-code-02` | `AddressValidator.cs` | `README.md` |
| `validation-quantity-bounds-01` | `LineItemValidator.cs` | `README.md` |

Documentation ranks first on four misses. This suggests testing document weighting on a
separate set. Removing documentation after inspecting these examples would change the
experiment. One task moves Hit@5 by 3.33 percentage points. Tasks share code within two
fixtures, so repeated queries and the 30 labels do not represent independent repository draws.

## Reproduction

Follow the [README](../README.md#reproduce-retrieval). The [runner](../scripts/benchmark.py)
uses a Git archive of the committed inputs. Each input hash covers sorted repository-relative
file names, a zero byte after each name and the raw SHA-256 of each file. Compare the pgvector
image digest to the [manifest](../evals/results/20261214-retrieval/snapshot/manifest.json) when
reproducing the environment. Docker tags may change. To replay an earlier implementation, use
its recorded revision in a separate checkout and a new output directory.

```bash
python3 -B scripts/verify_results.py --write-figure
```

This regenerates the [SVG](../evals/results/20261214-retrieval/retrieval.svg) from the scored
rows. Normal verification checks the published SVG without rewriting it. The verifier rejects
missing tasks, altered inputs, inaccurate hit flags and path drift in the fixed implementations.
These reports contain no generated patches and provide no comparison of model completion.

## Negative control for task grading

The [unchanged run](../evals/results/20261214-unchanged.json) checked the fixture commands
independently of retrieval, patch generation and review. At revision
[3a17cad](https://github.com/allen6711/repopilot-coding-agent/commit/3a17cad),
each command ran once in its own offline container over a fresh copy of the committed source.
There were 146 individual test executions, including 44 failed test cases and
no skipped cases. These are deliberate defects in the synthetic inputs, separate from the
tests of RepoPilot itself.

| Grading rule | Tasks | Observed on the unchanged fixture |
| --- | ---: | --- |
| Pass after a failing baseline | 22 | All 22 commands had a failing test before any change. |
| Pass the existing suite | 5 | All five refactor suites passed without any refactoring. |
| Match the test count in runner output | 3 | All three commands passed, but the count was insufficient. |

A count does not establish that the tests exercise the requested behavior. A passing suite can leave
the original implementation untouched. Require structural checks for
refactors and mutation or behavioral controls for new tests before interpreting command
outcomes as completed tasks. A zero-change input is a grading control, separate from the
fixed-context model condition.

To repeat the control on a Unix host, start Docker, build the fixture image and use a new
destination. Each copy has networking disabled, a read-only root filesystem, a temporary
writable directory and the fixture's resource limits. Only aggregate test counts leave the
container in the saved report.

```bash
docker build -f sandbox/Dockerfile.dotnet -t repopilot/fixture-dotnet:1 .
python3 -B scripts/baselines.py artifacts/controls.json
python3 -c 'import json,sys
def rows(path):
    with open(path) as source:
        return json.load(source)["rows"]
sys.exit(0 if rows("artifacts/controls.json") == rows("evals/results/20261214-unchanged.json") else 1)'
```
