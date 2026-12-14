# Contributions, dependencies and sharing scope

RepoPilot is a personal research and engineering project maintained by
[allen6711](https://github.com/allen6711). The maintainer defines the project goals,
selects the material available for public review and owns decisions about acceptance,
licensing and release. There is no claim of a team study or external evaluation.

The commit and pull request history records development assistance. Claude and Codex have
assisted with implementation, tests and documentation. The retrieval replay, control edits, grading rules
and associated analysis in this revision were developed and run with Codex assistance.
Scripted chat responses test the control flow. They supply no evidence of a live model's
task-solving ability. Review the [recorded inputs and outputs](../evals/results) separately
from changes to the software.

## Inputs

The Orders and Billing repositories and their tasks are synthetic. Paths and identifiers in
the reports refer to those fixtures. The adversarial fixture includes deliberate test strings
for exclusion checks. Do not replace them with real credentials. Do not include local
configuration, reviewer identities, private source, database files or model transcripts in
a public report.

## Third-party components

| Component | Use and version source |
| --- | --- |
| .NET, ASP.NET Core, EF Core, Anthropic SDK, Npgsql, Pgvector, DiffPlex, Docker.DotNet and OpenTelemetry | See [infrastructure](../src/RepoPilot.Infrastructure/RepoPilot.Infrastructure.csproj), [API](../src/RepoPilot.Api/RepoPilot.Api.csproj) and the other project files in [src](../src). |
| Roslyn (`Microsoft.CodeAnalysis.CSharp` 5.0.0) | The [evaluator](../src/RepoPilot.Evals/RepoPilot.Evals.csproj) parses fixture changes for the [grading checks](grading.md). |
| xUnit, Testcontainers and the .NET test SDK | [Integration test project](../tests/integration/RepoPilot.IntegrationTests/RepoPilot.IntegrationTests.csproj) and [sandbox warmup](../sandbox/nuget-warmup/warmup.csproj) |
| React, TanStack Query, TypeScript, Vite, Vitest, Testing Library and openapi-typescript | [Package manifest](../web/repopilot-ui/package.json) and [locked dependency tree](../web/repopilot-ui/pnpm-lock.yaml) |
| PostgreSQL, pgvector, pg_trgm and OpenTelemetry Collector | [Development services](../docker-compose.yml) and [measured environment](../evals/results/20261214-retrieval/snapshot/manifest.json) |
| .NET SDK container | [Pinned base image and offline test dependencies](../sandbox/Dockerfile.dotnet) |

The UI types are generated from the [API contract](../specs/001-governed-agent-run/contracts/rest-api.yaml).
EF Core generates the migration metadata. Third-party packages, container layers, template
files and UI assets retain their upstream terms. Review their licenses and notice requirements
before distributing a bundle. The project has no open-source license grant at this revision.

To inventory the resolved packages in an installed checkout, run the following from the root.

```bash
dotnet list RepoPilot.slnx package --include-transitive
pnpm --dir web/repopilot-ui licenses list
```
