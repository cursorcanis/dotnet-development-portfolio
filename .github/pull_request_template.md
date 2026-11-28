## What & why

<!-- One or two sentences. Link the issue if there is one. -->

## How it was tested

- [ ] `dotnet test` (unit + integration) passes locally
- [ ] Frontend tests pass (`npm test` in `web/react`, `npx ng test --watch=false` in `web/angular`)
- [ ] Ran the stack with `docker compose up` and exercised the change in the UI / `ShipTrack.http`

## Checklist

- [ ] Commit messages follow [Conventional Commits](https://www.conventionalcommits.org) (`feat:`, `fix:`, `docs:`…)
- [ ] New endpoints have authorization, validation and an OpenAPI description
- [ ] EF Core model changes include a migration
- [ ] Integration events stay backward compatible (add fields; never rename/remove)
- [ ] No secrets, connection strings or tokens committed
