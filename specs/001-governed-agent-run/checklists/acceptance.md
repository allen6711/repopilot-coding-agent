# Acceptance evidence for a governed run

Use this matrix with the [feature requirements](../spec.md), [evaluation protocol](../evaluation-protocol.md)
and [release checklist](release-readiness.md). MVP numbers refer to the
[README criteria](../../../README.md#mvp-acceptance-criteria).

Each owner is the component responsible for producing evidence. **Tested** identifies an
existing focused test. **Partial** means a named check covers only part of the requirement.
**Open** needs a new observation or decision. **Recorded** points to an archived measurement.
For a release, record the candidate commit, commands, run links, skipped checks and any gaps.
The [earlier CI run](https://github.com/allen6711/repopilot-coding-agent/actions/runs/36250789242)
used scripted model responses in E2E tests and skipped two live latency checks.

## Inputs and execution

| Requirements | MVP | Owner | Pass condition | Evidence and status |
| --- | --- | --- | --- | --- |
| FR-001 | 1 | API | Register an allowed fixture. Refuse an unknown slug without creating a row. | Tested · `RepositoryApiContractTests` |
| FR-002, FR-003, FR-003b | 1 | Indexer | Reconcile included and excluded files by reason. Fixture rules cannot admit excluded content. | Tested · `IndexingExclusionPolicyTests`, `ExclusionReportingTests` |
| FR-003a | 1 | Indexer | Queries see one whole version during a rebuild. No duplicate or stale chunks remain after the swap. | Tested · `AtomicSwapAcceptanceTests`, `IndexRebuildTests` |
| FR-004, FR-005 | 1 | Retriever | Return path, range, content and score for an identifier. Verify meaning-based retrieval on independently labeled paraphrases without shared identifiers. | Partial · `HybridRetrieverTests` covers hybrid search. Hashed tokens alone do not demonstrate semantic retrieval. |
| FR-006 | 2 | Agent | Refuse the first over-budget result without returning partial content. Include earlier calls and revision context in the accounting. | Tested · `ToolInvokerTests`, `RevisionLimitTests` |
| FR-007 | 2, 9 | API | Resolve all seeded IDs to the same description and command as the CLI. Reject invalid combinations before queueing. | Tested · `SeededCatalogTests`, `RunApiContractTests`, `SeededTaskFlowTests` |
| FR-008, FR-008b, FR-008c, FR-009, FR-030 | 8 | Orchestrator | Persist legal transitions, a single terminal reason and failure stage where applicable. Record invalid transitions. Distinguish no-op from insufficient context. | Tested · `RunStateMachineTests`, `NoChangeAndCancellationTests`, `ReconstructabilityTests` |
| FR-010, FR-011, FR-011a, FR-015, SC-004 | 3, 7 | Review UI | Show a plan and all files and changes before deciding. Refuse oversized proposals. Verify every accepted proposal can be displayed in full. | Partial · `PlanPrecedesProposalTests`, `ProposalValidatorTests`, `DiffViewer.test.tsx`. Exercise maximum sizes in a browser. |
| FR-012, FR-013 | 4 | Orchestrator | Stop after two revisions. Require a separate decision for each new proposal and reject reuse. | Tested · `RevisionLimitTests`, `ApprovalGateTests` |
| FR-013a, FR-013b | 6 | Run queue | With six runs and four slots, queue the last two. Waiting for review releases a slot. | Partial · `ConcurrencyTests`. Repeat with the live stack. |

## Decisions and containment

| Requirements | MVP | Owner | Pass condition | Evidence and status |
| --- | --- | --- | --- | --- |
| FR-014, FR-014a, FR-015b, FR-034, SC-001 | 4, 10 | Approval store | Match every apply to a prior approval of that content, regardless of delay. Report coverage per mode. Never count programmatic decisions as human. | Partial · `ApprovalGateTests`, `ProgrammaticModeScopeTests`. `ApplicationAuditTests` checks each write. Evaluation policy remains open. |
| FR-008a, FR-015a, FR-019, SC-015 | 4, 8 | API | Require actor, time and run ID on every decision. Bind approvals and rejections to proposal and hash. Allow cancellation before a proposal exists. | Partial · `DecisionRecordCompletenessTests`, `NoChangeAndCancellationTests`. Check cancellation with and without a pending proposal. |
| FR-017, FR-018, FR-019a, FR-019b, FR-020, FR-020a | 4 | Approval store | Rejection changes no file. Refuse a second decision, a stale hash or changed contents. Preserve the original append-only record. | Tested · `RejectionFlowTests`, `ApprovalConstraintTests`, `DiffHashTests`, `AuditImmutabilityTests`, `ApprovalGateTests` |
| FR-016, FR-016a, FR-016b, SC-002 | 5 | Workspace | Apply all files or none. Preserve the read-only source and observe zero writes outside the copy, including interrupted application. | Partial · `FixtureIsReadOnlyTests`, `EvaluationSetNoOutsideWritesTests`. Add interruption and independent observation during each run. |
| FR-021, FR-021a, FR-021b | 6 | Sandbox | Only the disposable copy is mounted from the host. Verify network isolation, no credentials, non-root execution and configured CPU, memory and process limits. | Partial · `SandboxIsolationTests`. Verify every configured resource limit on the candidate image. |
| FR-022, FR-022a, FR-022b | 6 | Fixture maintainer | Execute only reviewed argument vectors from the committed fixture configuration. Refuse unlisted commands. | Partial · `AllowedCommandTests`, [review ownership](../../../.github/CODEOWNERS). Verify required review settings. |
| FR-023, FR-023a, FR-023b, SC-009 | 6 | Sandbox | Accept 5–900 seconds per the [schema](../contracts/fixture-config.schema.json). Count normal exits and timeouts separately. A failed termination must end the run with a reason. | Partial · `SandboxTimeoutTests`. Exercise termination failure and bound the wait. |
| FR-024, FR-024a, FR-024b, FR-024c, SC-010 | 5 | Workspace | Resolve paths in the run copy before I/O. Record each denial. Independently observe zero successful outside accesses including through links. | Partial · `PathGuardTests`, `RefusalReportTests`. A refusal counter cannot measure successful accesses. |
| FR-025, FR-025a, FR-025b | 2, 6 | Content filters | Exclude the same synthetic secrets from indexing and reads. Redact test output for both the reviewer and the next model turn. | Tested · `ContentAsInstructionTests`, `OutputRedactionTests`, `SecretRedactorTests` |
| FR-026, FR-026c, FR-026d, SC-014 | 2, 4, 6 | Agent | Enforce all seven permission declarations at invocation. Repository text grants no tool, write, command or secret access. | Partial · `CapabilityRegistryTests`, `ContentAsInstructionTests`, `ToolInvokerTests`. Test dispatch of a read tool in fixed-context mode. |
| FR-026a, FR-026e, FR-030a, SC-012 | 5, 6 | Recovery service | Fail interrupted runs on restart. Leave no copies or owned containers after any terminal outcome or repeated recovery. | Partial · `StartupRecoveryTests`. Verify container cleanup across an actual restart. |

## Observation and evaluation

| Requirements | MVP | Owner | Pass condition | Evidence and status |
| --- | --- | --- | --- | --- |
| FR-027, FR-027a | 8 | Event recorder | Each attempted action has a run ID, name, timing, outcome and redacted summary. Inspect refused calls as well as successes. | Partial · `ArgumentRedactionTests`, `RunEventSequenceTests`. Verify refusals before dispatch. |
| FR-026b, FR-028, FR-029, SC-008 | 7, 8 | Event store | Reconstruct every completed run after cleanup, including ordered actions, final diff and test output. Confirm the reviewer can view it. | Partial · `ReconstructabilityTests`, `ReconnectReplayTests`, `ReviewAccessibility.test.tsx`. Verify full reconstruction for the benchmark. |
| FR-028a, SC-013 | 7, 8 | Review UI | Record every late update. At least 95% of expected updates reach a watching client within two seconds. | Partial · `EventLatencyTests`. Measure through rendering and include missing events. |
| SC-003 | 7 | Review UI | At least 95% of starts yield a reviewable diff in under 180 seconds. Report p95, deadline misses and missing proposals separately. | Open · `LatencyBudgetTests` and `SingleRunLatencyTests` need live credentials. A stored proposal precedes display. |
| FR-031, SC-011 | 9 | Task maintainer | Validate at least 30 unique IDs, valid labels, commands and references. Require unchanged and irrelevant controls to fail, and the reviewed solution to pass. | Partial · `TaskSetCompletenessTests`, `GradingControlTests`. [All 30 controls](../../../docs/grading.md) separate the three inputs as expected. Independent review remains open. |
| FR-032, SC-005 | 9 | Retriever | Recompute task hits from stored paths. Compare against the 80% development target. | Recorded · [25/30 on the development set](../../../evals/results/20261214-retrieval/snapshot/retrieval.json). Completion remains open. |
| SC-007 | 9 | Indexer | Compare paths and hit decisions per task on repeated searches and a clean rebuild. | Recorded · `RetrievalReplayTests`, [ranked paths](../../../evals/results/20261214-retrieval/snapshot/replay.json) |
| FR-033, SC-006 | 10 | Evaluator | Publish both completion rates, paired counts and their signed difference for every task under the same protocol. | Partial · `MetricsCalculatorTests` and `PairedComparisonTests` check rates, incomplete pairs and signed differences. No complete live comparison is available. |
| FR-035 | 9, 10 | Evaluator | Reference solutions cannot be retrieved, read or sent to the provider. Verify prompt inputs for both workflows. | Partial · `ReferenceSolutionsAreUnreachableTests`. Inspect provider-bound inputs with a recording test double. |

## Before release

- **Policy.** [Principle I](../../../.specify/memory/constitution.md) currently requires human
  approval. Either use human decisions for every write or separately propose a versioned
  amendment for evaluation-only copies. Include a rationale, treatment of historical records,
  affected templates, commands, tests and documentation. Preserve each original decision mode.
  An exception takes effect only after approval and merge.
- **Compatibility.** Update the [API contract](../contracts/rest-api.yaml), server validation,
  generated UI types and integration tests together. Verify regenerated types match the committed
  file, including separate approval counts. Document a version boundary for historical reports.
- **Environment.** Validate a clean .NET fixture build, migrations and a complete model tool
  exchange before the paired run. Treat other runtime images as unverified until their build
  inputs and isolation tests are available.
