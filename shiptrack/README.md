# ShipTrack — .NET microservices logistics platform

A full-stack shipment booking and live-tracking system built to demonstrate the modern .NET stack end to end:
**ASP.NET Core 10 microservices**, **JWT + OAuth**, **SQL Server + MongoDB + Redis**, **RabbitMQ messaging**,
**React _and_ Angular** clients, **automated tests**, **Docker**, **CI/CD** (GitHub Actions + Azure DevOps) and
**infrastructure-as-code** for Azure (Bicep) and Kubernetes.

Everything runs locally with one command. No cloud account is needed until you choose to deploy.

```powershell
cd shiptrack
copy .env.example .env
docker compose up -d --build
```

| What | URL |
|---|---|
| React client | http://localhost:3000 |
| Angular client | http://localhost:4200 |
| API gateway / aggregated health | http://localhost:8080/api/status |
| Interactive API docs (Scalar) | http://localhost:5101/scalar · :5102/scalar · :5103/scalar |
| Traces, logs, metrics (Aspire dashboard) | http://localhost:18888 |
| Emails sent by the system (Mailpit) | http://localhost:8025 |
| RabbitMQ console | http://localhost:15672 (shiptrack / shiptrack) |

Demo accounts (seeded in Development): `customer@`, `dispatcher@`, `admin@shiptrack.local`, password `Passw0rd!`.

---

## Architecture

```mermaid
flowchart LR
  subgraph Clients
    R[React SPA<br/>Vite · TanStack Query]
    A[Angular SPA<br/>signals · RxJS]
  end
  R & A -->|/api, /hubs| NG[nginx]
  NG --> GW[YARP Gateway<br/>rate limit · CORS · health fan-out]
  GW --> ID[Identity API<br/>ASP.NET Identity · JWT · GitHub OAuth]
  GW --> OR[Orders API<br/>EF Core · HybridCache · outbox]
  GW --> TR[Tracking API<br/>MongoDB · SignalR hub]
  ID --> SQL[(SQL Server)]
  OR --> SQL
  OR --> RD[(Redis)]
  OR -- OrderCreated / OrderStatusChanged --> MQ{{RabbitMQ}}
  MQ --> TR
  MQ --> NO[Notifications worker]
  TR --> MG[(MongoDB)]
  TR -->|geocode| NOM[Nominatim API]
  TR -->|weather| OM[Open-Meteo API]
  NO -->|SMTP| MP[Mailpit]
  ID & OR & TR & NO & GW -. OTLP .-> AD[Aspire dashboard]
```

**Request flow for "book a shipment":**

1. The SPA posts to `/api/orders` with its JWT. nginx proxies the request to YARP, and YARP forwards it to **Orders**.
2. Orders validates the request and builds the `Order` aggregate, which owns pricing and the status lifecycle.
3. The order and an `OrderCreated` event are saved in **one SQL transaction**, using the MassTransit transactional outbox.
4. The outbox relays the event to RabbitMQ. **Tracking** and **Notifications** each consume it independently:
   - Tracking geocodes both addresses, fetches destination weather and creates the Mongo tracking document.
   - Notifications emails a confirmation.
5. When a dispatcher advances the status, Tracking pushes the change to every subscribed browser over **SignalR**.
   A background simulator moves in-transit parcels along their route so the live map has something to show.

## Job-description coverage

| Requirement | Where it lives |
|---|---|
| **.NET Core / ASP.NET Core backend** | 4 services + gateway on .NET 10 minimal APIs (`src/`) |
| **RESTful APIs** | Resource-oriented routes, ProblemDetails errors, `201 Created` + `Location`, paging, ETag/`If-Match` → `409` (`OrderEndpoints.cs`) |
| **Microservices** | Database-per-service, async integration events (`ShipTrack.Contracts`), API gateway (YARP) |
| **Authentication: JWT** | Identity issues HS256 access tokens + rotating, hashed refresh tokens with reuse detection (`TokenService`, `AuthService`) |
| **Authentication: OAuth** | GitHub OAuth login via `AspNet.Security.OAuth.GitHub`, with open-redirect protection (`AuthEndpoints`) |
| **Authorization** | Role policies (`Operations`, `AdminOnly`), resource ownership checks, SignalR group authorization |
| **Performance & scalability** | Redis-backed `HybridCache` with tag invalidation, covering indexes, `AsNoTracking` projections, rate limiting, HPA, k6 load test |
| **Reliability** | Transactional outbox, idempotent consumers, message retry, `Microsoft.Extensions.Http.Resilience` (retry, circuit breaker, timeout) on third-party calls, health probes |
| **SQL Server / Azure SQL** | EF Core 10 with migrations, complex types, owned collections, rowversion concurrency |
| **NoSQL** | MongoDB tracking documents (Cosmos DB for MongoDB in Azure) |
| **Frontend: React** | `web/react`: Vite, TypeScript, TanStack Query, React Router, Leaflet, SignalR |
| **Frontend: Angular** | `web/angular`: Angular 21 standalone components, signals, functional interceptors and guards, reactive forms, lazy routes |
| **Responsive and cross-browser** | Shared design tokens, CSS grid, mobile nav, tables that collapse into cards, dark mode, reduced-motion support; Leaflet + SignalR polyfill-free on evergreen browsers |
| **Consume APIs & client logic** | Typed API clients, transparent token refresh with de-duplication, optimistic live updates from SignalR |
| **Third-party APIs** | OpenStreetMap Nominatim (geocoding) and Open-Meteo (weather), with caching, throttling and graceful fallback; GitHub OAuth |
| **Front ↔ back communication** | REST + WebSockets (SignalR) through one gateway origin |
| **Unit tests** | xUnit v3 for domain, token, pricing, weather risk, email templates; Vitest for React; Vitest via Angular CLI for Angular |
| **Integration tests** | `WebApplicationFactory` + **Testcontainers** SQL Server (`tests/ShipTrack.Orders.IntegrationTests`) |
| **Code reviews & standards** | `.editorconfig`, analyzers with `-warnaserror` in CI, PR template, `CONTRIBUTING.md`, conventional commits |
| **Git** | Feature branches + PRs |
| **Deploy to Azure** | `deploy/azure/main.bicep`: Container Apps, Azure SQL (serverless), Cosmos DB (serverless), Azure Cache for Redis, Service Bus, App Insights |
| **Deploy to AWS / on-prem** | `deploy/k8s` Kustomize manifests (kind/k3s/EKS/AKS) with probes, HPA, ingress |
| **CI/CD: GitHub Actions** | `.github/workflows/shiptrack-ci.yml` (build/test/images/IaC lint), `shiptrack-deploy-azure.yml` (OIDC, what-if, smoke test) |
| **CI/CD: Azure DevOps** | `deploy/azure-devops/azure-pipelines.yml` (multi-stage with environment approvals) |
| **Monitor health & troubleshoot** | `/health/live` + `/health/ready` per service, gateway `/api/status` + UI page, OpenTelemetry traces/metrics/logs → Aspire dashboard locally / Application Insights in Azure, Serilog structured logs, custom business metrics |

## Repository layout

```
shiptrack/
├─ src/
│  ├─ BuildingBlocks/
│  │  ├─ ShipTrack.Contracts        integration events, roles, statuses
│  │  ├─ ShipTrack.Messaging        RabbitMQ | Azure Service Bus | in-memory switch
│  │  └─ ShipTrack.ServiceDefaults  Serilog, OpenTelemetry, health, JWT, OpenAPI
│  ├─ Gateway/ShipTrack.Gateway     YARP reverse proxy
│  └─ Services/
│     ├─ Identity/                  users, JWT, refresh tokens, GitHub OAuth
│     ├─ Orders/                    order aggregate, SQL Server, Redis, outbox
│     ├─ Tracking/                  MongoDB, geocoding, weather, SignalR, simulator
│     └─ Notifications/             email worker
├─ tests/                           xUnit v3 unit + Testcontainers integration tests
├─ web/react · web/angular          two clients with the same features and styles
├─ deploy/
│  ├─ docker/                       shared multi-stage Dockerfile
│  ├─ azure/                        Bicep (+ dev/prod parameters)
│  ├─ azure-devops/                 Azure Pipelines YAML
│  ├─ k8s/                          Kustomize manifests
│  └─ load/                         k6 script
├─ docs/                            architecture decisions, Azure guide
├─ docker-compose.yml
└─ ShipTrack.http                   runnable API walkthrough
```

## Running without Docker for the services (inner-loop dev)

Start only the infrastructure in containers, then run the services from your IDE or terminal:

```powershell
docker compose up -d sqlserver mongo redis rabbitmq mailpit aspire-dashboard
```

```powershell
dotnet run --project src/Services/Identity/ShipTrack.Identity.Api
```

Then `dotnet run` the same way for `Orders.Api`, `Tracking.Api`, `Notifications.Worker` and `Gateway`, each in its own terminal (ports 5101–5104 and 8080). Start a frontend with hot reload; both proxy `/api` to `:8080`:

```powershell
cd web/react; npm install; npm run dev        # http://localhost:5173
```

```powershell
cd web/angular; npm install; npx ng serve     # http://localhost:4200
```

## Tests

```powershell
dotnet test --solution ShipTrack.slnx -- --filter-not-trait "Category=Integration" --ignore-exit-code 8
```

```powershell
dotnet test --project tests/ShipTrack.Orders.IntegrationTests   # needs Docker
```

```powershell
cd web/react; npm test
```

```powershell
cd web/angular; npx ng test --watch=false
```

Load test (gateway must be running):

```powershell
docker run --rm -i --network host grafana/k6 run - < deploy/load/orders-load.js
```

## Configuration

| Setting | Purpose | Local default |
|---|---|---|
| `Jwt__SigningKey` | HMAC key shared by issuer and validators | dev-only key in `.env.example` |
| `Messaging__Transport` | `RabbitMq`, `AzureServiceBus` or `InMemory` | `RabbitMq` |
| `ConnectionStrings__Redis` | Enables the Redis L2 cache (omit to use memory only) | `redis:6379` |
| `GitHub__ClientId` / `__ClientSecret` | Turns on the "Continue with GitHub" button | empty (off) |
| `Integrations__Offline` | Skip Nominatim and use the built-in city table | `false` |
| `Simulator__Enabled` | Animate in-transit shipments on the map | `true` |

To enable GitHub login, create an OAuth App at <https://github.com/settings/developers> with callback
`http://localhost:8080/api/auth/signin-github` and put its id and secret in `.env`.

## Deploying to the cloud (when you're ready)

See [docs/deploy-azure.md](docs/deploy-azure.md). In short: run CI on `main` to publish images to GHCR, set up OIDC
once, and trigger **shiptrack-deploy-azure**. The defaults use serverless and scale-to-zero tiers, so an idle demo
costs very little. Tear it down with `az group delete -n rg-shiptrack-dev`.

## Design decisions

Short ADRs live in [docs/adr](docs/adr):

- [0001 – Microservices with database per service](docs/adr/0001-microservices-database-per-service.md)
- [0002 – Transactional outbox for integration events](docs/adr/0002-transactional-outbox.md)
- [0003 – Symmetric JWT with rotating refresh tokens](docs/adr/0003-jwt-refresh-tokens.md)
- [0004 – Two frontends sharing one API contract](docs/adr/0004-react-and-angular-clients.md)
