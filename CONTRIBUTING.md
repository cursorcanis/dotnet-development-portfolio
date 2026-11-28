# Contributing

## Workflow

1. Branch from `main`: `feature/<short-name>`, `fix/<short-name>` or `docs/<short-name>`.
2. Commit using [Conventional Commits](https://www.conventionalcommits.org): `feat(orders): add bulk cancel`.
3. Open a pull request. CI (`.github/workflows/shiptrack-ci.yml`) must be green: build with warnings-as-errors, unit and integration tests, both frontends, and Bicep/Kubernetes validation.
4. At least one approving review; squash-merge to keep `main` linear.

## Code review checklist

- **Correctness:** domain rules live in the aggregate (`Order.ChangeStatus`), not in endpoints.
- **Security:** every endpoint declares its authorization; customers can only see their own data (return 404, not 403).
- **Resilience:** outbound HTTP uses the standard resilience handler; message consumers are idempotent.
- **Observability:** log with message templates (`{OrderId}`), never string interpolation; no PII in logs.
- **Tests:** new behaviour ships with a unit test; new endpoints get an integration test.

## Coding standards

- `.editorconfig` and the analyzers (`AnalysisLevel=latest-recommended`, `EnforceCodeStyleInBuild`) are the source of truth; CI builds with `-warnaserror`.
- Package versions are managed centrally in `shiptrack/Directory.Packages.props`.
- Frontends: TypeScript strict mode, no `any` in API types (they mirror the C# DTOs).
