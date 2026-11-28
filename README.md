# dotnet-development-portfolio

A portfolio of work using the .NET tech stack with various implementations.

## Projects

| Project | Summary | Stack |
|---|---|---|
| [**ShipTrack**](shiptrack/README.md) | Logistics platform: book shipments, track them live on a map, get email updates. Runs fully local with `docker compose up`, with IaC ready for Azure. | ASP.NET Core 10 microservices, YARP, EF Core + SQL Server, MongoDB, Redis, RabbitMQ / MassTransit, JWT + GitHub OAuth, SignalR, React + Angular, xUnit + Testcontainers, Docker, GitHub Actions, Azure DevOps, Bicep, Kubernetes |

## Conventions

- Feature branches and pull requests (see [CONTRIBUTING.md](CONTRIBUTING.md) and the PR template).
- CI per project under `.github/workflows/<project>-*.yml`, scoped by path so projects build independently.
