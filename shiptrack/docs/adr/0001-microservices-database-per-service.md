# 0001 – Microservices with database per service

**Status:** Accepted

## Context
ShipTrack has four bounded contexts with different data shapes and load profiles:

- **Identity:** relational and security-sensitive.
- **Orders:** relational and transactional, with heavy reads from the dashboard.
- **Tracking:** an append-heavy event timeline per parcel, plus real-time pushes.
- **Notifications:** stateless side effects.

## Decision
- Each context is its own ASP.NET Core service with **its own datastore**:
  - Identity → SQL Server `ShipTrackIdentity`
  - Orders → SQL Server `ShipTrackOrders` plus Redis
  - Tracking → MongoDB
- No service queries another's database.
- Synchronous traffic enters through a **YARP gateway**, and cross-service state changes travel as **integration events**.
- The events in `ShipTrack.Contracts` evolve additively.

## Consequences
- **Good:** services deploy and scale independently. Tracking runs a warm replica for SignalR while Orders scales on CPU.
- **Good:** each store fits its data. The tracking timeline is a single document read; orders need relational integrity and rowversion concurrency.
- **Trade-off:** data is eventually consistent. A tracking page can 404 for about a second after booking, so the clients retry 404s briefly.
- **Trade-off:** there are more moving parts. ServiceDefaults gives every service identical logging, tracing and health checks to keep that manageable.
