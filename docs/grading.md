# Testing the task grader

A green test run is ambiguous on this development set. The [original control](../evals/results/20261214-unchanged.json)
passed every refactoring suite before anyone edited the code. On three other tasks, a new test
of an unrelated function could raise the pass count. These cases motivated `fixture-v2`.

## What the controls measure

For each of the [30 tasks](../evals/tasks), the [runner](../src/RepoPilot.Evals/Grading/ControlRunner.cs)
tests three fresh copies. One copy stays unchanged, one receives an irrelevant edit and one receives a
[reference edit](../evals/controls/v2.json). The irrelevant change is a comment
except on test additions, where it adds a passing check of `Math.Abs`. The edits live outside
the indexed fixtures. No model, search, approval or agent run takes place during collection.

| Task group | Tasks | Unchanged accepted | Irrelevant accepted | Reference accepted |
| --- | ---: | ---: | ---: | ---: |
| Product changes with a named regression | 20 | 0 | 0 | 20 |
| Corrections to test expectations | 2 | 0 | 0 | 2 |
| Refactors | 5 | 0 | 0 | 5 |
| Additional tests | 3 | 0 | 0 | 3 |

The underlying test commands passed for eight unchanged copies and eight irrelevant changes.
The structural checks rejected five of those cases in each group. The three remaining tasks
required a new test that caught a specific boundary error.

The [recorded observations](../evals/results/20261214-grading.json) come from one sequential
collection at [58c4995](https://github.com/allen6711/repopilot-coding-agent/commit/58c4995).
The report records the image ID, input hashes, edit digest, test counts and failing method
names. An earlier concurrent trial stopped after 29 tasks when MSBuild could not read its
working directory. All 30 tasks were collected again. No rows were carried forward.

## How the decision works

The [grader](../src/RepoPilot.Evals/Grading/TaskGrader.cs) requires a passing verification
with at least as many executed tests as the original, a changed file and evidence specific
to the task. An invalid baseline or missing observation makes the comparison incomplete.

- **Regression.** One specified test must fail before the change. A build failure or a skipped
  test invalidates that evidence. For the two expectation fixes the C# syntax must also match
  the corrected expectation with the rest of the original test intact.
- **Refactor.** [Roslyn checks](../src/RepoPilot.Evals/Grading/SourceChecks.cs) inspect shared
  order projection, the fee table and rounding, loyalty thresholds, branch depth or receipt
  construction. Whitespace and comments alone cannot satisfy the rule.
- **Test addition.** Preserve the old test methods and add a passing xUnit test. Each
  [boundary change](../src/RepoPilot.Evals/Grading/BoundaryMutations.cs) must cause a new
  method to fail. Five changes cover equality at the credit limit, two overdue payment
  transitions and both ends of the refund cutoff. Each is run on all three copies.
  That adds 15 commands to the 90 ordinary checks, for **105 Docker commands**.

For agent runs the grader also checks the recorded applications and approved patch contents.
Across revisions it accepts one labeled C# file under `src/` for a product task or `tests/`
for test work. A correct multi-file solution can therefore fail. The structural rules may
reject equivalent implementations or accept a change that happens to fit the syntax. Test
output comes from the fixture runner and cannot establish correctness against hostile code.
The examples and rules were developed together and still need independent review.

## Reproduction

Use a Git checkout, Python 3.10 or newer and the .NET 10 SDK. From the root, check the input
hashes and counts, then run the [decision test](../tests/unit/RepoPilot.UnitTests/Evals/GradingControlTests.cs)
against every archived observation. The Python check alone does not run the C# grader.

```bash
python3 -B scripts/check_grading.py
dotnet test tests/unit/RepoPilot.UnitTests/RepoPilot.UnitTests.csproj --filter FullyQualifiedName~GradingControlTests
```

To collect the observations again, start Docker with Linux containers, use a clean checkout
and choose a new output directory. This compares every count and failing method name with
the archive. Initial package restore and image construction require network access.

```bash
docker build -f sandbox/Dockerfile.dotnet -t repopilot/fixture-dotnet:1 .
python3 -B scripts/check_grading.py --replay artifacts/controls
```

## Interpretation

Pull requests check the archived observations with Python and the C# test suite. A manual
CI run also executes the Docker replay.

The 30 reference edits are positive controls. They give no estimate of model performance.
The [paired protocol](../specs/001-governed-agent-run/evaluation-protocol.md) requires one
fixed-context run and one tool-enabled run per task. A complete comparison reports both
successes, wins in each direction and both failures overall and by fixture. An incomplete
set has no completion estimate. There is no live paired result for this revision.
