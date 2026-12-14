# How RepoPilot handles a change

RepoPilot works on registered fixtures. The repository on disk is a source of input. The only
destination for a patch is a private working copy that the service removes at the end of a run.
The human-facing output is a diff, a decision history and test results.

## Components and trust boundaries

```mermaid
flowchart LR
  UI[React reviewer] -->|HTTP and event stream| API[ASP.NET Core]
  API --> Run[RunOrchestrator]
  CLI[Evaluation CLI] --> Run
  Run --> Agent[Single model turn]
  Agent <-->|Prompt and tool results| Provider[Chat provider]
  Run --> Tools[Capability dispatcher]
  Tools --> Search[Hybrid search]
  Search --> DB[(PostgreSQL and pgvector)]
  API --> Index[Index builder]
  Fixtures[Allowed read-only fixtures] --> Index
  Index --> DB
  Fixtures --> Copy[Disposable working copy]
  Tools -->|Approved entries| Copy
  Tools -->|Allow-listed argument vector| Runner[Docker runner]
  Runner --> Box[Offline test container]
  Copy -->|Only writable host mount| Box
  Run -->|Stages and decisions| DB
  CLI --> Report[Evaluation report]
```

The API process has access to a Docker daemon. Run it on a trusted development host. The
container running a fixture command gets no daemon socket. The model sees bounded repository
content, never a shell. A read request crosses a separate boundary from indexing, so exclusions
and size limits apply to both. Provider credentials belong in the host environment. Use synthetic
fixtures that are cleared for transmission before enabling model calls.

| Location | Responsibility |
| --- | --- |
| [Domain](../src/RepoPilot.Domain) | Legal transitions, capability declarations, path checks and content hashes |
| [Application](../src/RepoPilot.Application) | Orchestration, decisions, cancellation and ports |
| [Agent](../src/RepoPilot.Agent) | Tool schemas, invocation checks, patch and test capabilities, service wiring |
| [Infrastructure](../src/RepoPilot.Infrastructure) | EF migrations, hybrid search, provider transport, working copies and sandbox |
| [API](../src/RepoPilot.Api) and [UI](../web/repopilot-ui) | Queue, review, event replay, diff and test display |
| [Evals](../src/RepoPilot.Evals) | Task definitions, retrieval scoring, paired runs and reports |

## The review boundary

```mermaid
sequenceDiagram
  actor Reviewer
  participant API
  participant Run as Orchestrator
  participant DB as Run store
  participant Docker
  Reviewer->>API: Start on an indexed fixture
  API->>Run: Queue resolved task
  Run->>Run: Create copy, retrieve, plan and propose
  Run->>DB: Persist proposal and hash
  Run-->>Reviewer: Display complete diff and release slot
  alt Reject
    Reviewer->>API: Reject proposal
    API->>DB: Record rejection
    Run->>Run: End without applying
  else Approve
    Reviewer->>API: Approve proposal and echo hash
    API->>DB: Record decision
    Run->>DB: Read decision for current proposal
    Run->>Run: Recompute hash and apply to copy
    Run->>Docker: Execute named command
    Docker-->>Run: Return redacted result
    alt Failed and revisions remain
      Run->>DB: Persist a new proposal
      Run-->>Reviewer: Request a fresh decision
    else Terminal outcome
      Run->>DB: Save outcome and evidence
      Run->>Run: Dispose working copy
    end
  end
```

An approval covers one immutable proposal. A failed command can produce a second review, which
explains why a client waiting only for a terminal state can stall. A client expecting a
single-attempt success should surface that second review and the previous test result immediately.
The two permitted revisions each require a new approval. The caller-supplied actor label does
not authenticate a person. The offline evaluation harness can issue programmatic decisions for
evaluation runs only. The [policy review](../specs/001-governed-agent-run/checklists/acceptance.md#before-release)
remains open.

## Reproducing a run

Keep the task catalog and the test command bound together. A seeded request and its evaluation
must use the same fixture, task text and verification command. Keep relevance labels and
reference notes out of the model context. Test the fixed-context condition with proposal-only
access and the tool-enabled condition with four extra read capabilities.

The orchestrator persists the fixed excerpts and context usage while waiting for a decision.
The API excludes the excerpts from run responses. Terminal transitions, cancellation and
startup recovery clear the excerpt field. Index entries, approved diffs and test results remain
in the local database. Treat backups as sensitive. Apply the chat-model and run-context EF
migrations before starting the API. Existing runs start with no cached excerpts and zero
recorded context usage. Historical events without a content hash cannot prove a match.

The retrieval benchmark measures search before any model turn. Record the source revision,
fixture and task digests, ranking parameters and environment. Break ties using stable source
coordinates so that database-generated IDs cannot decide a rank. Compare both repeated queries
and a fresh index. See the [protocol](../specs/001-governed-agent-run/evaluation-protocol.md)
for the distinction between file recall, task hits and verified changes.

## Failure and evidence boundaries

- Approval evidence must join each application to its own decision. Counting proposals per
  run can conceal a missing decision on a revision.
- A refusal log records blocked attempts. An independent observer is needed to quantify
  successful access outside the copy, especially reads and short-lived writes.
- A failed assertion and a failed environment setup require different handling. Check the
  original command, image digest and redacted output before drawing conclusions about a patch.
- Persist terminal events, diffs and test results independently of disposable directories.
  Restore service after interruption by failing unfinished runs and checking for orphaned copies
  and containers. A local database, raw trace or reviewer identifier is never a public artifact.
