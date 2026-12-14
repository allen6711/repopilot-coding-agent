# RepoPilot — Governed Repository Coding Agent

RepoPilot is a C# and ASP.NET Core coding agent for small, registered repository fixtures.
It retrieves code, proposes changes and runs allow-listed tests in Docker. Interactive runs
require a reviewer's approval before applying a change to a disposable copy.

**Under development.** Two retrieval reports are available. The end-to-end tests use a scripted
chat adapter. A live comparison of task completion is still open. See the
[acceptance matrix](specs/001-governed-agent-run/checklists/acceptance.md) for evidence by requirement.

## Why this project

RepoPilot is designed to demonstrate:

- a real agent that can use tools instead of only answering with RAG context;
- retrieval over source code and repository documentation;
- explicit read/write permission boundaries;
- human approval before code modification;
- sandboxed test execution;
- measurable agent and retrieval evaluation;
- C#/.NET backend development plus a React UI;
- OpenTelemetry-based observability for agent runs and tool calls.

## Architecture

```text
              React Web UI
                   |
                   v
           ASP.NET Core API
                   |
                   v
        Task / Run Coordinator
                   |
                   v
        Run Orchestrator owns
       the loop; single agent
       supplies one turn at a time
                   |
      +------------+-------------+
      |            |             |
      v            v             v
 search_code    read_file    propose_patch
      |            |             |
      +------------+-------------+
                   |
             approval gate
                   |
                   v
              apply_patch
                   |
                   v
           Docker test sandbox
                   |
                   v
        test result + final diff

PostgreSQL/pgvector: repository chunks and run metadata
Redis: optional short-lived run/cache state
OpenTelemetry: run latency, tool calls, errors, token/cost metadata where available
```

## Agent design principle

Use the simplest agent pattern that satisfies the task.

MVP should use **one agent with a small set of well-defined tools**. Do not introduce a planner/coder/reviewer multi-agent architecture unless the MVP has been completed and a measured evaluation shows a clear reason to add it.

## Planned technology stack

| Area | Technology |
| --- | --- |
| Backend | C#, ASP.NET Core |
| Agent loop | Owned by `RunOrchestrator` in backend code. No orchestration framework: the loop is where stage transitions are decided, and Principle IV puts those in code that can be tested (constitution v2.0.0) |
| Frontend | React, TypeScript |
| Relational/vector store | PostgreSQL + pgvector |
| Cache/state | Redis (only where justified) |
| Sandbox | Docker |
| Observability | OpenTelemetry |
| CI | GitHub Actions |
| Model provider | Configurable; provider-specific code kept behind an adapter |

## Core user flow

1. User registers/selects a repository fixture.
2. User chooses an issue/task from the included evaluation set or enters a task.
3. RepoPilot indexes relevant source/docs if needed.
4. Agent searches repository context and reads selected files.
5. Agent returns a short implementation plan.
6. Agent proposes a patch but cannot apply it yet.
7. UI shows files/diff and asks for approval.
8. After approval, the patch is applied inside a disposable working copy.
9. Tests run in an isolated Docker sandbox.
10. Agent may inspect test failures and propose at most two follow-up patch attempts.
11. Final UI shows status, diff, tests, tool-call trace, and evaluation metadata.

## Required tools

The model can use the four read tools and propose a change. Only the backend can invoke
`apply_patch` and `run_tests`.

| Tool | Permission | Purpose |
| --- | --- | --- |
| `list_files` | read | List repository files within allowed root |
| `search_code` | read | Lexical/vector-assisted code search |
| `read_file` | read | Read bounded file content |
| `search_docs` | read | Search README/docs content |
| `propose_patch` | no direct write | Return structured diff proposal |
| `apply_patch` | write, approval required | Apply approved diff to disposable working copy |
| `run_tests` | sandbox execution | Execute allow-listed test command |

The model must not receive arbitrary shell access in MVP.

## Retrieval

Repository indexing should include source files and project documentation, excluding binaries, build artifacts, secrets, dependency directories, and files beyond configured limits.

A retrieval result should contain:

- repository-relative path;
- chunk identifier;
- code/text content;
- start/end line;
- retrieval score;
- optional symbol/language metadata.

Hybrid search combines PostgreSQL lexical ranking with pgvector cosine ranking. The default
embedding hashes token features, so overlap in vocabulary matters. Semantic retrieval remains
unverified.

## Governance and safety controls

- Require explicit approval of each interactive change and record programmatic decisions separately.
- Run only fixture-approved test commands inside the isolated container.
- Reject paths outside the working copy and keep secrets out of model context.
- Enforce file size and context limits at invocation.
- Record timing, status and run ID for each tool call and audit each approval or rejection.

Optional authentication stretch goal: Microsoft Entra ID / OIDC with Viewer, Developer, and Admin roles.

## API summary

| Method | Endpoint | Purpose |
| --- | --- | --- |
| POST | `/api/repositories` | Register/import an allowed repository fixture |
| POST | `/api/repositories/{id}/index` | Build/update retrieval index |
| POST | `/api/runs` | Create coding-agent run |
| GET | `/api/runs/{id}` | Read current state/result |
| GET | `/api/runs/{id}/events` | Stream run/tool events |
| POST | `/api/runs/{id}/approval` | Approve/reject proposed write |
| GET | `/api/runs/{id}/diff` | Read proposed/final diff |
| GET | `/api/runs/{id}/tests` | Read test results |
| POST | `/api/evaluations` | Run evaluation suite |
| GET | `/api/evaluations/{id}` | Read evaluation metrics |

## Run state machine

```text
CREATED
  -> INDEXING (optional)
  -> RETRIEVING
  -> PLANNING
  -> PROPOSING_PATCH
  -> WAITING_FOR_APPROVAL
       -> REJECTED
       -> APPLYING_PATCH
           -> RUNNING_TESTS
               -> SUCCEEDED
               -> NEEDS_REVISION
                    -> PROPOSING_PATCH (max 2 retries)
               -> FAILED
```

State transitions must be explicit in backend code rather than inferred only from natural-language model output.

## Evaluation plan

Each [task](evals/tasks) identifies its fixture, relevant files, baseline and verification
commands, and success condition. Reference notes live outside the model's workspace.

### Metrics

The [evaluation protocol](specs/001-governed-agent-run/evaluation-protocol.md) defines the
comparison, grading controls, approval checks and timing measurements. In the existing reports,
`recallAt5` measures **task Hit@5**. A task scores one hit when any labeled file appears in
the first five ranked chunks. Finding one of two labeled files gives full credit for Hit@5
and half credit for that task's file recall.

### Measured

The [development set](evals/tasks) has 30 seeded tasks split evenly between the Orders
and Billing fixtures. It includes eight bug fixes, six input validation changes, six API
behavior changes, five refactors and five test tasks. A separate adversarial fixture tests
controls.

| Retrieval report | Orders | Billing | Task Hit@5 |
| --- | ---: | ---: | ---: |
| [Initial search](evals/results/20260926-011429-retrieval.json) | 10/15 | 11/15 | 21/30 (70.0%) |
| [Revised lexical search](evals/results/20260926-013445-retrieval.json) | 12/15 | 13/15 | 25/30 (83.3%) |

The first pass exposed a problem with requiring all query terms to match a single chunk.
The revised query accepts any of the terms and adjusts identifier matching. On the same
tasks, four misses became hits and no hits were lost. The second pass met the 80%
development target in SC-005. Both passes used the same development set, so performance
on unseen repositories remains an open question.

### Not yet measured

The ranges below are planning estimates. No complete provider-backed report is available.

| Figure | Target | Status |
|---|---|---|
| Fixed-context completion baseline | ~35–50% | Not measured |
| Tool-enabled completion | ~60–75% | Not measured |
| Start of run to reviewable diff, p95 | under 3 min | Not measured |

With both fixtures registered and indexed in PostgreSQL, the retrieval pass needs no chat
provider credential. See the [quickstart](specs/001-governed-agent-run/quickstart.md) for setup.

```bash
RepoPilot__Evaluation__TasksDirectory="$PWD/evals/tasks" \
RepoPilot__Evaluation__ResultsDirectory="$PWD/evals/results" \
  dotnet run --project src/RepoPilot.Evals -- --retrieval-only
```

The full harness runs the same tasks in two conditions. The fixed-context agent receives
retrieved excerpts and can propose a patch. The tool-enabled agent can also search and read.
Both require a configured provider and may incur charges. See the
[release checklist](specs/001-governed-agent-run/checklists/release-readiness.md) before
collecting a comparison.

### Release gates

A reviewer must be able to match each application, including revisions, to a distinct prior
approval. The harness currently aggregates runs with changes. Its programmatic decisions
need a governance review under [Principle I](.specify/memory/constitution.md).

The scripted `EvaluationSetNoOutsideWritesTests` compares selected directories. A count of
refused paths alone cannot establish that there were zero successful outside accesses.
Release evidence must cover both reads and writes, including transient changes.

## Testing

Automated tests should cover the following behavior.

- Path restrictions, retrieval exclusions, file size and context budgets
- Run-state transitions, recorded tool calls and rejection without a write
- Proposal validation, content hashing and approval before each application
- Command allow lists, container timeouts and evaluation arithmetic

Integration tests should cover PostgreSQL/pgvector and the sandbox runner.

An end-to-end test must execute at least one seeded issue from task creation through approval, patch application, test execution, and final result.

## MVP acceptance criteria

The MVP is complete only when every row below is met. The list carries status because the
constitution makes it a gate rather than an aspiration: no stretch-goal work may begin until all of
it holds, and a gate whose state a reader has to reverse-engineer from the code is not a gate.

| # | Criterion | Status | Evidence |
|---|---|---|---|
| 1 | A repository fixture can be indexed and searched | **Met** | `Indexing/*Tests`, `Retrieval/HybridRetrieverTests` |
| 2 | The agent can call `search_code`, `read_file`, and `search_docs` | **Met** | `ReadCapabilities`, `ToolInvokerTests` |
| 3 | The agent can produce a structured patch proposal | **Met** | `ProposePatchCapability`, `ProposalValidatorTests` |
| 4 | No code change can be applied without a recorded approval | **Partly met** | `ApprovalGateTests` covers enforcement. Reconciliation across revisions remains open. |
| 5 | Approved patches apply only to a disposable workspace | **Partly met** | `FixtureIsReadOnlyTests` and the scripted sweep cover selected paths. Independent observation remains open. |
| 6 | Tests run inside Docker with a timeout and allow-listed command | **Met** | `SandboxIsolationTests`, `SandboxTimeoutTests`, `AllowedCommandTests` |
| 7 | Final diff and test output are visible in the React UI | **Met** | `DiffViewer`, `TestOutput`, and their Vitest suites |
| 8 | All tool calls are traceable by run ID | **Partly met** | `RunEventSequenceTests`, `ReconstructabilityTests`. Verify refused calls before dispatch. |
| 9 | The same 30 tasks have retrieval and completion metrics | **Partly met** | Task Hit@5 is recorded. Task-level grading controls and live completion are open. |
| 10 | The fixed-context and tool-enabled workflows have a reproducible comparison | **Open** | No complete paired report is available. |

## Stretch goals

Only after MVP:

- Microsoft Entra ID / OIDC authentication;
- Viewer / Developer / Admin RBAC;
- GitHub App integration and pull-request creation;
- checkpoint/resume for interrupted runs;
- second reviewer agent, only if evaluation justifies it;
- MCP tool exposure;
- model-provider comparison on the same evaluation set.

## Explicit non-goals

- replacing GitHub Copilot/Claude Code or building a general-purpose IDE;
- unrestricted shell access;
- autonomous merge/deploy to production;
- five-agent orchestration for presentation value;
- training/fine-tuning an LLM;
- supporting every programming language/repository type;
- claiming agent correctness without an evaluation dataset.

## Check the archived retrieval scores

Run this from the repository root with Python 3. It checks the saved rankings against the
task labels without starting the services. It cannot verify the index that produced them.

```bash
python3 -I - <<'PY'
import json
from pathlib import Path

def paths(items):
    return {item.replace("\\", "/").casefold() for item in items}

tasks = {}
for path in Path("evals/tasks").glob("*.json"):
    task = json.loads(path.read_text(encoding="utf-8"))
    assert task["id"] == path.stem and task["relevantFiles"]
    tasks[path.stem] = task

for stamp in ("20260926-011429", "20260926-013445"):
    path = Path("evals/results") / f"{stamp}-retrieval.json"
    report = json.loads(path.read_text(encoding="utf-8"))
    rows = report["tasks"]
    assert report["recallDepth"] == 5
    assert {row["taskId"] for row in rows} == tasks.keys()
    assert len(rows) == len(tasks) == report["taskSetSize"] == 30
    hits = 0
    for row in rows:
        task = tasks[row["taskId"]]
        assert row["repositorySlug"] == task["repositorySlug"]
        assert row["relevantFiles"] == task["relevantFiles"]
        assert len(row["topPaths"]) <= 5
        hit = bool(paths(task["relevantFiles"]) & paths(row["topPaths"]))
        assert hit == row["relevantFileInTop5"]
        hits += hit
    assert hits == report["relevantFileInTopFive"]
    assert round(hits / len(rows), 4) == report["recallAt5"]
    print(path.name, f"{hits}/{len(rows)} ({hits / len(rows):.1%})")
PY
```

## Repository layout

```text
repopilot/
├── src/
│   ├── RepoPilot.Api/
│   ├── RepoPilot.Application/
│   ├── RepoPilot.Domain/
│   ├── RepoPilot.Infrastructure/
│   ├── RepoPilot.Agent/
│   └── RepoPilot.Evals/
├── web/
│   └── repopilot-ui/
├── sandbox/
├── evals/
│   ├── fixtures/
│   ├── tasks/
│   └── results/
├── tests/
│   ├── unit/
│   ├── integration/
│   └── e2e/
├── deployments/
├── docker-compose.yml
└── README.md
```
