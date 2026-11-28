# 0002 – Transactional outbox for integration events

**Status:** Accepted

## Context
When an order is booked, the row must be saved **and** `OrderCreated` must be published. Writing to SQL and then
publishing to RabbitMQ can lose the event if the process crashes in between. Publishing first can announce an order
that was never saved.

## Decision
- Use **MassTransit's Entity Framework outbox**.
  - `IPublishEndpoint.Publish` inside a request writes the message to `OutboxMessage` in the **same transaction** as the order.
  - A background delivery service forwards it to the broker and marks it sent.
- Consumers are **idempotent**:
  - Tracking inserts by tracking number and ignores duplicate-key errors.
  - Status updates skip events they have already applied.
- MassTransit is pinned to **v8**, which is Apache-2.0. v9 and later require a commercial license.

## Consequences
- **Good:** delivery is at-least-once, with no dual-write inconsistency.
- **Good:** the broker is swappable (RabbitMQ locally, Azure Service Bus in Azure, in-memory in tests) without changing any producer or consumer code. See `ShipTrack.Messaging`.
- **Trade-off:** there is a small delivery latency (`QueryDelay = 1s`), and the outbox tables live in the Orders database.
