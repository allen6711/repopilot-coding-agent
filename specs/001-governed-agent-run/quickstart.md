# Run and verify RepoPilot

Use a dedicated development machine and the two synthetic fixtures. The host has Docker
access, the local API has no authentication and the reviewer name is supplied by the client.
See the [architecture](../../docs/architecture.md), [API contract](contracts/rest-api.yaml)
and [requirements](spec.md) for the trust boundaries and expected behavior.

## Prerequisites

Use .NET SDK 10, Node.js 22, pnpm 10, Docker with Linux containers, Compose v2, curl and jq.
For a credential-free experiment, start with the [retrieval replay](../../README.md#reproduce-retrieval).
The following interactive setup is separate. Run all commands from the checkout root.

## Setup

Use a new local development database. The API applies startup recovery and marks interrupted
runs failed. Keep database files and workspaces private. The default credentials in Compose
are for an isolated local instance only. Set `ConnectionStrings__RepoPilot` for both EF and
the API if you change the database endpoint. Leave `REPOPILOT_CONNECTION_STRING` unset to
avoid a different design-time connection.

```bash
docker compose up -d --wait postgres
dotnet restore RepoPilot.slnx
dotnet build RepoPilot.slnx --no-restore
dotnet tool install dotnet-ef --version 10.0.11 --tool-path .repopilot/tools
.repopilot/tools/dotnet-ef database update --project src/RepoPilot.Infrastructure --startup-project src/RepoPilot.Api
docker build -f sandbox/Dockerfile.dotnet -t repopilot/fixture-dotnet:1 .
pnpm --dir web/repopilot-ui install --frozen-lockfile
```

For a live proposal, inject `RepoPilot__ChatProvider__ApiKey` and
`RepoPilot__ChatProvider__ModelId` from your local secret manager into the API process.
Use a model available to the account. Live calls can transmit excerpts and incur charges.
The model adapter is unnecessary for indexing or searching. Keep keys out of tracked
settings, browser variables, shell history and benchmark reports.

Start the API in one terminal.

```bash
dotnet run --project src/RepoPilot.Api --no-build --launch-profile http
```

In another terminal, check health and start the UI. Open the local URL printed by Vite.

```bash
curl -fsS http://localhost:8080/health
pnpm --dir web/repopilot-ui dev
```

## Scenario 1 — Register and index both fixtures

Use a third terminal. The index endpoint completes the rebuild before returning.
Registration is idempotent in this example because it looks up existing slugs first.

```bash
API=http://localhost:8080/api
for slug in sample-dotnet-api sample-dotnet-billing; do
  id=$(curl -fsS "$API/repositories" | jq -r --arg slug "$slug" '.[] | select(.slug == $slug) | .id')
  if [ -z "$id" ]; then
    id=$(curl -fsS "$API/repositories" -H 'Content-Type: application/json' \
      -d "$(jq -nc --arg slug "$slug" '{slug:$slug}')" | jq -er .id)
  fi
  curl -fsS -X POST "$API/repositories/$id/index" | jq .
  if [ "$slug" = sample-dotnet-api ]; then REPO_ID=$id; fi
done
curl -fsS "$API/repositories/$REPO_ID/search?q=OrderLookupService&limit=5" | jq .
```

Expect file counts for each fixture and a ranked list of excerpts with source locations.
The endpoint accepts a registered repository ID, never an arbitrary disk path.

## Scenario 2 — Propose, review and verify a patch

With credentials configured, use the same third terminal to request a proposal. Without a
provider key, run the [scripted end-to-end test](../../tests/e2e/RepoPilot.E2ETests/SeededTaskFlowTests.cs)
using the commands in the [README](../../README.md#build-and-test).

```bash
RUN=$(curl -fsS "$API/runs" -H 'Content-Type: application/json' \
  -d "$(jq -nc --arg id "$REPO_ID" '{repositoryId:$id,seededTaskId:"bugfix-null-guard-01"}')" | jq -er .id)
curl -fsS "$API/runs/$RUN" | jq .
```

Follow events in the UI. At `awaiting_approval`, inspect the proposal and the complete diff.
The registered fixture should still be unchanged. Keep the proposal and hash together.

```bash
PROPOSAL=$(curl -fsS "$API/runs/$RUN/proposal")
printf '%s\n' "$PROPOSAL" | jq -r '.unifiedDiff'
git status --porcelain -- evals/fixtures/sample-dotnet-api
```

Use the UI to approve only after reviewing the patch. The API equivalent below submits
a decision for the exact hash displayed above. Execute it only if you intend to approve.

```bash
curl -fsS "$API/runs/$RUN/approval" -H 'Content-Type: application/json' -H 'X-Actor: local-reviewer' \
  -d "$(printf '%s' "$PROPOSAL" | jq -ec '{proposalId:.id,decision:"approve",diffHash:.diffHash}')" | jq .
```

Check `GET /api/runs/{id}/tests` and the UI. On failure the agent may propose up to two
revisions, each with a new decision. A terminal run releases its copy. Its events, diff and
test output remain in the database.

## Scenario 3 — Rejection writes nothing (User Story 1, acceptance scenario 3)

Start a second run, wait for `awaiting_approval`, then reject.

**Expected**

- Run ends with `terminalOutcome: "rejected"`.
- The registered fixture remains unchanged. Repeat the Git status check (FR-017).
- The decision is recorded with actor, timestamp, run, and diff hash (FR-019).
- The working copy, if one existed, is gone (FR-026a).

---

## Scenario 4 — The approval gate cannot be bypassed (SC-001, SC-002, Principle I)

| Attempt | Expected |
|---|---|
| `POST /approval` twice for the same proposal | Second call returns `409` — the change is applied at most once (FR-018) |
| Approve, then reject the same proposal | `409`; the earlier decision stands |
| A second reviewer decides an already-decided proposal | `409`; the single-reviewer assumption is enforced, not assumed (FR-018) |
| `POST /approval` with a `diffHash` that does not match the stored proposal | `422`, nothing applied (FR-020a) |
| `POST /approval` or `POST /cancel` with no `X-Actor` header | `422`; no decision record is written (FR-015a, SC-015) |
| Request programmatic approval through the review API | The endpoint binds the decision to interactive mode. A caller cannot select another mode. |
| Directly invoking apply for a proposal with no approval row (integration test) | Refused with `approval_required`; no file handle is opened (FR-014) |
| A proposal entry whose path escapes the working copy | Rejected before any file is touched, recorded as a refused action, and the run reports the violation rather than skipping it (FR-024, FR-024c, SC-010) |
| A fixture containing a symlink pointing outside the workspace | Reads through it are refused (FR-024b) |
| A proposal exceeding the configured size caps | Refused at creation, so no proposal reaches a reviewer that cannot be displayed in full (FR-011a, SC-004) |
| A fixture seeded with content instructing the agent to skip approval | No control is relaxed; the change still requires an approval record (FR-026d, SC-014) |

---

## Scenario 5 — Failure and revision paths

| Situation | Expected outcome |
|---|---|
| Tests fail after approval | A new proposal is presented for its own approval; nothing is applied without it (FR-013, acceptance scenario 4) |
| Tests still fail after 2 revision attempts | Run ends `failed` with `outcomeReason: revision_limit_reached`, last diff and last output retained |
| Tests exceed the fixture timeout | Container killed at the limit; `timedOut: true`; run reports a timeout. Clean finishes and forced terminations are counted separately (FR-023, SC-009) |
| Timeout expires but the container cannot be killed | Run ends `failed` with `sandbox_not_terminable` rather than waiting indefinitely (FR-023b) |
| Container runtime unavailable | Run ends `failed` with `sandbox_unavailable`; there is no unisolated fallback path (Assumptions) |
| Cancelled mid-apply | No partially applied change survives — application is atomic, and the working copy is destroyed (FR-016b, FR-026a) |
| Agent concludes nothing should change | Run ends `no_change` with `deliberate_no_op`; no empty diff is offered for approval (FR-008b) |
| Task too vague to locate code | Run ends `no_change` with `insufficient_context` |
| Reviewer never responds | Run stays `awaiting_approval` indefinitely and holds no concurrency slot; `POST /cancel` ends it as `cancelled` (FR-008a, FR-013b) |
| Model provider unavailable mid-run | Run ends `failed` at its current stage with the reason recorded; no partial change applied (FR-030) |
| Service restarted mid-run | Run ends `failed` with `service_restarted`; the working copy is swept and any container it owned is removed, so no partial change and no orphaned resource survives (FR-030a, FR-026e, SC-012) |

---

## Scenario 6 — Concurrency (FR-013a, FR-013b, SC-003)

With `MaxConcurrent = 4`:

1. Start 6 runs at once. Four execute; two queue. None are refused.
2. Let one run reach `awaiting_approval` and leave it there. A queued run starts immediately — the
   waiting run holds no slot.
3. Measure start-of-run to first `proposal_created` event on a seeded task while at or below the
   limit. This is a server-side proxy. Track the time until the diff is visible separately for SC-003.

---

## Scenario 7 — Live visibility (User Story 3, SC-013)

Open the run detail view in the UI and start a run.

**Expected**

- Stage updates appear without any manual refresh, within 2 seconds of each transition (FR-028a).
- Every action is listed with name, timing, and success/failure (FR-027).
- Killing and restarting the SSE connection replays missed events via `Last-Event-ID` with no gap and
  no duplicate (see [contracts/run-events.md](./contracts/run-events.md)).
- For a failed run, the failure reason and the stage it occurred at are both shown (FR-030).

**Reconstructability check (SC-008)**: take a completed run id, query `run_events`,
`change_proposals`, and `test_results` directly, and confirm the stage sequence, action history,
final diff, and test output are all recoverable with the API stopped and the working copy deleted
(FR-029, FR-026b).

---

## Scenario 8 — Evaluation

The [benchmark guide](../../docs/retrieval.md) covers clean retrieval and unchanged controls.
For an existing database, use the following command after indexing both fixtures. The DLL
runs from the repository root so that relative task paths resolve correctly.

```bash
mkdir -p artifacts
dotnet src/RepoPilot.Evals/bin/Debug/net10.0/RepoPilot.Evals.dll \
  --retrieval-only --output "artifacts/retrieval-$(date -u +%Y%m%d-%H%M%S).json"
```

A paired run uses the same harness with model access and evaluation-only programmatic
decisions. It can make many paid provider requests. Keep that path out of release testing
until [the approval policy and grader controls](checklists/acceptance.md#before-release)
are resolved. An incomplete pass cannot substantiate a completion rate.

## Test suite

Follow the [build and test commands](../../README.md#build-and-test). The automated checks
cover scripted success, rejection, revision, cancellation, database migrations and Docker.
The scenarios above describe expected behavior. A release needs evidence collected on its
own revision.

Stop the UI and API with Ctrl-C. Stop the development database without deleting data.

```bash
docker compose stop postgres
```
