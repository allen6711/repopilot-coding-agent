# Evaluating a governed run

This protocol defines the next evaluation of the [governed agent](spec.md). The
[acceptance matrix](checklists/acceptance.md) tracks which checks still need evidence.
The two [archived reports](../../evals/results) cover retrieval only.

The question is whether an agent that can search and read files during a run completes more
of the same tasks than an agent given a fixed set of excerpts. Both can propose changes.
Both use the same approval policy, patch application and test runner. The comparison measures
the two workflows together, including differences in prompts and available context.

## Select the task

The evaluation set consists of 15 Orders and 15 Billing tasks. The adversarial fixture is
reserved for control tests. These are development fixtures. Results on them cannot establish
performance on unfamiliar repositories.

For an interactive request, trim the ID and description and treat blank values as absent.
Resolve the ID against the same version of the [task definitions](../../evals/tasks) as the CLI.
The following requirements extend FR-007 and describe the intended API behavior.

| Input for an indexed repository | Expected result |
| --- | --- |
| Description only | Start a free-form run with the fixture's default verify command. Exclude it from benchmark totals. |
| Known ID scoped to this fixture | Use the stored task description and success command. Persist the resolved ID and command before queueing. |
| ID and identical description after trimming | Treat as the same seeded request. |
| Unknown ID, wrong fixture, conflicting description, or neither field supplied | Return 422 without creating a run, queue entry or workspace. |
| Valid task but no active, nonempty index | Return 409 before scheduling work. |

For example, `bugfix-discount-rounding-02` must select `unit-discount` on
`sample-dotnet-api`. A run using the default `unit` command would test a different defect.
Validate all IDs through both entry points. A seeded ID never grants programmatic approval.

## Freeze the comparison

Before the first model call, save the following in a versioned manifest alongside the report.

- Pin the source commit, ordered task IDs, task and fixture digests, grader version, index
  fingerprint, chunking and ranking settings, database and extension versions, SDK versions
  and sandbox image digest. Tie-break equally ranked chunks by normalized path and line range.
- Record the provider, requested model, prompts or prompt digests with source references,
  decoding settings, turn and token limits, context budget, timeout, retry policy, approval mode,
  concurrency, total spend cap and start time in UTC. Record the returned model ID when available.
  Do not infer it from a configured alias.
- Use one paired pass as the primary comparison. Sort IDs in ordinal order. For the first task
  in each pair of consecutive IDs run fixed context first, then reverse the order for the next ID.
  Run each condition in a fresh copy with independent history. One pass over 30 tasks has 60
  runs. Declare any additional repetitions before starting and retain each pass separately.
- Use the same task text, model version, verification command, environment and budgets in both
  conditions. Each run gets an initial attempt and at most two revisions. Each revision requires
  its own approval. Keep the original task, prior proposal and redacted test feedback available
  in both conditions. Record changes to budgets or prompts as a new experiment.

| Condition | Context at the first turn | Model permissions throughout the run |
| --- | --- | --- |
| Fixed context | Retrieve once using the task description. Include whole excerpts within the shared budget and preserve them for revisions. | `propose_patch` only |
| Tool-enabled | Task description. The agent chooses what to retrieve within the same budget. | `list_files`, `search_code`, `search_docs`, `read_file`, `propose_patch` |

Enforce the selected set when a call is dispatched. Correlate each tool result with its call ID.
Only the orchestrator can apply a patch or run tests. Keep relevance labels, reference notes,
grader code and expected file lists outside model context. Log the reasons for denied calls.
The credential-free `--retrieval-only` command never attempts either completion condition.

## Score retrieval

Run one query per task using its description verbatim. Take the first five ranked chunks
before deduplicating paths. Normalize path separators to `/` and compare paths without case
sensitivity. Retain their order. A short result list stays short. An empty valid result is a
miss. A failed query or missing label invalidates the pass.

For task *i*, let *Gᵢ* be the nonempty set of relevant paths and *Pᵢ* the unique paths from
those chunks. Use all *N* tasks once, regardless of the number of model runs.

- **Hit@5** is the fraction of tasks for which *Gᵢ* and *Pᵢ* intersect. This is the meaning
  of the existing JSON field `recallAt5` and the metric used for SC-005.
- **Mean file recall@5** is the mean across tasks of `|Gᵢ ∩ Pᵢ| / |Gᵢ|`. Report it separately.
  Finding one of two relevant files gives one hit and 0.5 file recall.

Repeat retrieval on the unchanged index, then rebuild it from the pinned inputs and repeat.
Compare the ordered paths and hit decisions by ID. Explain any difference even if the totals
agree. A recorded path list permits rescoring. Reproducing search also requires the index inputs.

## Decide whether a change solved the task

Before collecting outcomes, run the unmodified fixture, an irrelevant change and a reviewed
solution in separate copies for every task. The first two must fail the task criterion and the
solution must pass. If a control disagrees, repair and version the grader before measuring.
Never change the criterion for one condition after observing its patch.

| Original task rule | Additional evidence required for completion |
| --- | --- |
| 22 require a failing baseline and passing verification | Establish the intended assertion failed before the change. Require the relevant tests to run and pass afterward. Exclude setup errors from the baseline failure signal. |
| 5 refactors require passing tests | Preserve behavior and check the requested structural property. For the loyalty-tier task, verify all affected methods use one shared definition of the thresholds. |
| 3 test additions use a pattern on test output | Verify the requested case against the original behavior and confirm that the new test detects a predefined incorrect variant. A higher test count alone is insufficient. |

Score completion only after an authorized change, successful verification and a passing
task-specific check. Preserve independent checks outside the writable copy. Reject changes
that weaken the grader. The [fixture-v2 controls](../../docs/grading.md) cover the 30
development tasks. Each solution changes one labeled C# file. Review the reference edits
and the scope restrictions independently before treating a pass as a semantic completion.

For the primary pass, keep exactly one row per task and condition. A wrong patch, exhausted
revisions, no change or a candidate that exceeds the test deadline scores zero. A provider
outage, invalid baseline, unavailable sandbox, interrupted collection or missing row makes the
pass incomplete. Keep the affected rows and reasons. Publish no paired completion estimate
from an incomplete pass. Retain failed passes when repeating a collection. Never substitute
a better attempt from a different pass.

For a complete pass, each rate is successes divided by *N*. Report counts for both succeeding,
fixed-only, tool-only and neither. The difference in percentage points is
`100 × (tool-only − fixed-only) / N`. For example, with four hypothetical tasks, two
tool-only wins, one fixed-only win and one tie yield +25 points. Show the paired counts per
fixture as well as overall. Treat one pass as descriptive. Report the range across any planned
repetitions without counting repeated tasks as independent observations. Retain null and
negative differences. The report groups pairs by task ID and fixture, requires distinct run
IDs and includes both success rates and the signed difference in percentage points. A report
with inconsistent or missing pairs suppresses completion estimates. The CLI returns 3 for an
incomplete comparison or 2 if approval coverage is flagged. SC-006 requires a complete comparison regardless of direction.

## Verify approvals and confinement

The [constitution](../../.specify/memory/constitution.md) requires human approval. The
existing evaluation harness issues programmatic decisions. That exception needs an explicit
governance decision before a release can rely on it. Interactive changes always require a
recorded human decision. A supplied actor label has no authentication guarantee.

Use a successful application of a proposal as the counting unit, including every revision.
Match each application to one earlier, unused approval with identical run ID, proposal ID,
mode and recomputed content hash. Reject duplicate use, mismatches and rejected proposals.
For each mode report matched applications divided by applications, plus both counts. One
matched change followed by one unmatched revision has 1/2 coverage and blocks release.
An unused decision cannot compensate for another change. An empty denominator is unmeasured.
Require positive observations for each exercised write path before certifying it.

Observe reads and writes independently of tool refusals. Record the observation boundary,
attempts, refusals by reason, successful accesses outside the copy and fixture changes.
Check fixture and surrounding test directories before and after each run, and observe accesses
during execution to cover reads and transient writes. Verify the observer on controlled test
events. A refusal log alone cannot establish zero successful accesses. Missing observation
or an observed violation blocks a confinement claim and release.

## Report timing and cost

Compute metrics per condition. Preserve raw counts and durations. Use milliseconds for time,
nearest rank `ceil(p × n)` for p50 and p95, and full precision before rounding for display.
For 20 observations, p95 is the 19th sorted duration. Report an empty denominator as unavailable.

| Measure | Population and calculation |
| --- | --- |
| Time to review | From run start to the first complete diff visible to a watching reviewer. Compute p95 on observed diffs. Separately require at least 95% of all starts to meet the 180-second deadline, including missing proposals as misses. |
| End-to-end duration | Start to terminal event, including tests and revisions. Report queue time and time awaiting approval separately. Missing timestamps are unknown. |
| Live visibility | From recorded stage or action to display on a connected client. Count missing updates as late. Report updates within two seconds divided by all expected updates. |
| Tool success | Successful calls divided by all attempted calls, including refused calls. Separate model calls from orchestrator actions. For example, three successes and one refusal yield 75%. |
| Calls per completion | Model tool calls in completed runs divided by completed runs. Keep failed-run calls in the overall usage totals. |
| Cost | Sum provider-reported token counts by class and apply the recorded price schedule and currency. Leave cost unavailable if usage or prices are missing. |

For example, if 18 of 20 starts reach review in one minute and two never produce a diff,
observed p95 is one minute but only 90% meet the deadline. SC-003 fails. A completed run
with three model tool calls at a recorded flat rate of one currency unit per thousand tokens
and 2,000 billable tokens contributes three calls and two currency units.

Keep a sanitized row for each task and condition with its run reference, terminal reason, test
and grading outcomes, tool counts, timing, usage and links to approval and observation evidence.
Publish the manifest, retrieval paths, paired rows and aggregate calculation together. Keep
credentials, actor identifiers, private prompts, working copies and raw traces out of public artifacts.
