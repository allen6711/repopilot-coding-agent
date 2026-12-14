# Release readiness for the governed agent

Created 2026-09-26. Use the [acceptance matrix](acceptance.md) to locate tests and open
questions. Check an item only when evidence for the release revision is linked. Record
failed and skipped checks with the candidate SHA. A provider credential alone cannot
establish readiness.

## Before collecting model outcomes

- [ ] Resolve the evaluation approval policy under [Principle I](../../../.specify/memory/constitution.md). Verify per-application coverage and independent workspace observations on controlled cases.
- [ ] Verify task lookup and the unchanged, irrelevant and reference controls for every task. Check fixed-context tool restrictions and matching tool result IDs.
- [ ] Freeze the [evaluation protocol](../evaluation-protocol.md), input digests, model settings, prompts, budgets, grading rules and order. Verify a live multi-turn exchange with approved inputs.

## Paired evaluation

- [ ] CHK001 Has a complete evaluation produced a manifest and one outcome per task and condition across both fixtures? [MVP 9, T137]
- [ ] CHK002 Can a reviewer recompute both completion rates from the same 30 task IDs? [SC-006, FR-033, MVP 10]
- [ ] CHK003 Are the paired counts and signed difference reported, including any tie or regression? [SC-006, Principle V]
- [ ] CHK004 Does each exercised write path have a nonempty sample with 100% matching approvals, a passing gate and no unmatched or reused decision? [SC-001, Principle V]
- [ ] CHK005 Are programmatic and interactive approvals reported as **separate counts**, with no combined "approved" figure anywhere in the report or the README? [SC-001, FR-015b]
- [ ] CHK006 Do at least 95% of starts yield a reviewable diff in under 180 seconds, with missing proposals counted as misses and observed p95 reported separately? [SC-003]
- [ ] CHK007 Do `LatencyBudgetTests` and `SingleRunLatencyTests` now **run rather than skip**? They are the only skips `.github/scripts/check_skips.py` allows, and the allowance exists solely because CI has no credential. [SC-003]
- [ ] CHK008a Does the committed report name the model that produced it, and does the README row quoting a completion rate say which model? [Principle V, T151]
- [ ] CHK008 Have the three remaining `README.md` target rows — retrieval-only completion baseline, tool-enabled completion, start-of-run-to-diff p95 — been replaced with measured values citing the report they came from? [T137, Principle V]
- [ ] CHK009 Are MVP criteria 9 and 10 supported by the report, including the model identity, task set and limitations? [Principle V]

## Live quickstart

Preserve the [earlier validation record](../../../docs/quickstart-validation.md). Add a dated
entry for the following [quickstart scenarios](../quickstart.md).

- [ ] CHK010 Scenario 2 — approve a change and see it tested, end to end, with the fixture and working copy both unchanged before approval. [US1/AC1, US1/AC2]
- [ ] CHK011 Scenario 3 — a rejected proposal writes nothing anywhere and the decision is recorded. [US1/AC3, FR-017]
- [ ] CHK012 Scenario 6 — six concurrent runs: four execute, two queue, none are refused, and a run left awaiting approval holds no slot. [FR-013a, FR-013b]
- [ ] CHK013 Scenario 8 — the evaluation runs to completion rather than stopping at the baseline probe. [US4]
- [ ] CHK014 Does the new entry identify the revision and environment and distinguish unresolved scenarios? [T138]

## Checks without a provider credential

- [ ] CHK015 Are the build, unit, integration, E2E and UI results linked for the release commit, including every skip and its reason?
- [x] CHK016 Are the ranked paths and hit decisions reproducible on the same index and after a fresh rebuild? [SC-007] See the [recorded replay](../../../evals/results/20261214-retrieval/snapshot/replay.json) at 8038c60.
- [x] CHK017 Does the README link the measured task Hit@5 with its numerator, denominator and comparison to the 80% development target? [SC-005]
- [ ] CHK018 Has the force-added `.env` in `evals/fixtures/adversarial-content/config/` been checked against whatever secret scanner runs on the release? It is test data with a fake token and the exclusion test needs it committed, but it will look like a leaked credential to a scanner that does not read the surrounding comment. [FR-025a]
- [ ] CHK019 Has every security-relevant change on the branch been reviewed against Principles I and II explicitly, naming which tests cover it? The constitution requires the review to state its coverage, not merely to happen. [Constitution, Development Workflow]
- [ ] CHK020 Is the pull request's compliance review recorded, with any deviation carrying an expiry condition? Undocumented deviations are defects. [Constitution, Governance]

## Release decision

- [ ] CHK021 Does each [MVP criterion](../../../README.md#mvp-acceptance-criteria) have candidate-specific evidence? Keep stretch work on hold until all ten are met.
