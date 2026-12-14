# RepoPilot

RepoPilot is a C# coding agent for two small .NET repositories. It searches an index, proposes a
patch and pauses for review. Approving a proposal changes a disposable copy. The registered source
tree stays intact. A reviewer can inspect the diff, tool calls, decision and Docker test output
after the copy is gone.

**Research question.** Does giving an agent control over repository search help it solve more
tasks than supplying one fixed set of excerpts? Both conditions can propose patches. The
[protocol](specs/001-governed-agent-run/evaluation-protocol.md) defines the paired comparison.
The current public evidence covers retrieval, grading controls and scripted execution.
Live model completion and time to first reviewable diff remain unmeasured.

[Architecture](docs/architecture.md) · [Run locally](specs/001-governed-agent-run/quickstart.md) ·
[Benchmark](docs/retrieval.md) · [Acceptance matrix](specs/001-governed-agent-run/checklists/acceptance.md) ·
[Contributions and dependencies](docs/provenance.md)

## Results

On [30 synthetic tasks](evals/tasks), the retriever found at least one labeled file in the
first five chunks for **25/30 tasks (83.3% Hit@5)**, above the 80% development target.
Mean file recall@5 was **75.0%**. The gap comes from five test-writing tasks where only
one of two relevant files appeared. These tasks have informed development. They do not
constitute an independent test of generalization.

![Hit@5 is 12/15 for Orders and 13/15 for Billing. Mean file recall is 73.3% and 76.7%, respectively.](evals/results/20261214-retrieval/retrieval.svg)

The [task rows](evals/results/20261214-retrieval/snapshot/retrieval.json) and
[replay](evals/results/20261214-retrieval/snapshot/replay.json) come from
[8038c60](https://github.com/allen6711/repopilot-coding-agent/commit/8038c60).
All 30 ordered path lists matched on five warm passes and after rebuilding the index.
The [analysis](docs/retrieval.md) includes earlier results, query timings and the five misses.

The [grader experiment](docs/grading.md) ran 105 Docker commands. Across the same 30 tasks,
the grader rejected every unchanged and irrelevant edit and accepted each reference edit.
Those edits were supplied to test the grading rules. Live task completion remains unmeasured.

## Reproduce retrieval

Use a Git checkout and Python 3.10 or newer. The first two commands require no Docker daemon,
database, model key or Python packages. Run them at the repository root.

```bash
python3 -B -m unittest discover -s scripts
python3 -B scripts/verify_results.py
```

To rerun search, install the .NET 10 SDK and start Docker with Linux containers.
The first run needs network access for NuGet packages and container images. Use a fresh output
directory each time. The runner reads the committed fixtures, migrates a disposable pgvector
database and checks the ranking at the task level. It never starts the chat adapter.

```bash
python3 -B scripts/benchmark.py artifacts/retrieval
python3 -B scripts/verify_results.py --compare artifacts/retrieval
```

## How changes are reviewed

```mermaid
flowchart LR
    UI[React reviewer] --> API[ASP.NET Core]
    API --> Run[Run orchestrator]
    Run --> Agent[Chat adapter and tools]
    Agent --> Index[(PostgreSQL and pgvector)]
    Agent --> Proposal[Proposal and content hash]
    Proposal --> Review{Human decision}
    Review -->|Reject| Clean[Discard copy]
    Review -->|Approve| Apply[Apply in private copy]
    Apply --> Test[Isolated Docker tests]
    Test -->|Failure, up to two revisions| Agent
    Test -->|Finished| Clean
```

- **Retrieval** combines PostgreSQL text search with cosine distances over deterministic
  384-dimensional signed token hashes. Reciprocal rank fusion combines the rankings.
  These vectors encode token overlap. No trained embedding model is required.
- **Agent** uses a provider adapter and structured tool calls. The model can list, search,
  read and propose within the configured limits. Only the orchestrator can apply or test.
  Each revision requires its own approval.
- **Execution** runs an allow-listed command in a non-root container with a read-only root
  filesystem, disabled networking and resource limits. The host orchestrates Docker and
  owns the database. Run on a trusted local machine with synthetic fixtures only.
- **Review** uses a React and TypeScript client over the [HTTP API](specs/001-governed-agent-run/contracts/rest-api.yaml)
  and server-sent events. The supplied actor label is unauthenticated. Keep the API private.

The evaluation harness can issue programmatic decisions scoped to evaluation runs. These
are separate from human approvals. A policy decision under [Principle I](.specify/memory/constitution.md)
is required before treating that path as release evidence.

## Build and test

Use Node.js 22 and pnpm 10 for the UI. Run the credential-free suites in a shell without model
credentials. The Docker image is required for end-to-end tests.

```bash
dotnet restore RepoPilot.slnx
dotnet build RepoPilot.slnx --no-restore -warnaserror
docker build -f sandbox/Dockerfile.dotnet -t repopilot/fixture-dotnet:1 .
REPOPILOT_REQUIRE_DOCKER=1 dotnet test RepoPilot.slnx --no-build
pnpm --dir web/repopilot-ui install --frozen-lockfile
pnpm --dir web/repopilot-ui lint
pnpm --dir web/repopilot-ui build
pnpm --dir web/repopilot-ui test --run
```

The [quickstart](specs/001-governed-agent-run/quickstart.md) covers migrations, fixture
registration, the review UI and optional provider access. Two provider latency tests skip
without credentials. Scripted conversations exercise the application and real Docker tests
without measuring the ability of a live model.

## Repository layout

| Location | Responsibility |
| --- | --- |
| [Domain](src/RepoPilot.Domain) and [Application](src/RepoPilot.Application) | Run transitions, budgets, decisions and orchestration |
| [Agent](src/RepoPilot.Agent) and [Infrastructure](src/RepoPilot.Infrastructure) | Tools, indexing, model adapter, EF Core persistence and Docker |
| [API](src/RepoPilot.Api) and [review UI](web/repopilot-ui) | HTTP, event replay, proposal review and test output |
| [Evaluator](src/RepoPilot.Evals), [inputs](evals) and [scripts](scripts) | Task catalog, paired harness and reproducibility checks |
| [Tests](tests) and [sandbox](sandbox) | Unit, integration, end-to-end and offline fixture execution |

## MVP acceptance criteria

The MVP is still open. Each row identifies the evidence available for review.

| # | Criterion | Status | Evidence |
|---|---|---|---|
| 1 | A repository fixture can be indexed and searched | **Met** | `Indexing/*Tests`, `Retrieval/HybridRetrieverTests` |
| 2 | The agent can call `search_code`, `read_file`, and `search_docs` | **Met** | `ReadCapabilities`, `ToolInvokerTests` |
| 3 | The agent can produce a structured patch proposal | **Met** | `ProposePatchCapability`, `ProposalValidatorTests` |
| 4 | No code change can be applied without a recorded approval | **Partly met** | `ApprovalGateTests` and `ApplicationAuditTests` cover each write. Evaluation policy remains open. |
| 5 | Approved patches apply only to a disposable workspace | **Partly met** | `FixtureIsReadOnlyTests` and the scripted sweep cover selected paths. Independent observation remains open. |
| 6 | Tests run inside Docker with a timeout and allow-listed command | **Met** | `SandboxIsolationTests`, `SandboxTimeoutTests`, `AllowedCommandTests` |
| 7 | Final diff and test output are visible in the React UI | **Met** | `DiffViewer`, `TestOutput`, and their Vitest suites |
| 8 | All tool calls are traceable by run ID | **Partly met** | `RunEventSequenceTests`, `ReconstructabilityTests`. Verify refused calls before dispatch. |
| 9 | The same 30 tasks have retrieval and completion metrics | **Partly met** | Task Hit@5 and [grading controls](docs/grading.md) are recorded. Live completion is open. |
| 10 | The fixed-context and tool-enabled workflows have a reproducible comparison | **Open** | No complete paired report is available. |

## Limitations and future work

The grader accepts a single labeled C# file per task. Structural checks can reject equivalent
solutions, and a small test suite can miss regressions. Independent review, held-out tasks and a
complete paired live run are needed to assess model performance. Refusal events alone cannot
establish how many accesses succeeded outside a workspace. The [release checklist](specs/001-governed-agent-run/checklists/release-readiness.md)
keeps these questions separate from passing CI.

## Explicit non-goals

RepoPilot does not provide arbitrary shell access, production deployment, autonomous merging,
model training or general IDE features. The supported inputs are the two reviewed synthetic
.NET fixtures. Multi-user authentication, external repository integration and additional
model comparisons are outside the current MVP.

## License

No open-source license has been selected for the repository. Dependency references and
the scope of the contribution record are in [provenance](docs/provenance.md).
