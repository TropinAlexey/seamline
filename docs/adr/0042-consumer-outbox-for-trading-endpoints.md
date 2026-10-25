# ADR-0042: Trading's consumers and saga publish through the consumer outbox

## Status

Accepted. Amends in part [ADR-0004](0004-transactional-outbox.md).

## Context

[ADR-0004](0004-transactional-outbox.md) promises that an event never leaves
without the write it describes, and says the saga's own messages go through
the same outbox as the endpoints'. The code wired only
`AddEntityFrameworkOutbox<TradingDbContext>` with `UseBusOutbox()`. The bus
outbox covers `IPublishEndpoint` resolved outside a consumer, that is the
HTTP endpoints. A publish through a `ConsumeContext` went straight to the
transport. That covers `TradeApprovalCompletedConsumer`,
`TradeApprovalCancelledConsumer` and the saga's `.Publish` and `Schedule`.

An integration test made it concrete. A trigger refused the history row
of a saga cancel. `TradeApprovalCancelledConsumer` had already published
`TradeCancelled`, then its `SaveChanges` failed. Audit recorded the
cancellation. The trade stayed in `CreditPending`. With retries, one bogus
event per attempt could go out.

## Decision

- **The consumer outbox on Trading's three receive endpoints.** These are
  the two consumers and the saga, configured with
  `UseEntityFrameworkOutbox<TradingDbContext>` through
  `AddConfigureEndpointsCallback`. A consumer's publishes are buffered in
  `messaging.OutboxMessage` and committed in the transaction with its
  writes and the saga row. A failed attempt drops them. The endpoint also
  gets the inbox (`messaging.InboxState`), so a redelivered message is
  not applied twice.
- **Only Trading's endpoints.** Other modules' consumers write to their own
  DbContext and publish nothing. `PublishingOwnershipTests` holds that.
  Wrapping them in Trading's transaction would be wrong.
- **The tenant is set before the transaction opens.** The outbox opens the
  connection before the consumer runs, and
  `TenantSessionVariableInterceptor` sets `app.tenant_id` once, on open. A
  scoped consume filter (`TenantFromMessageFilter`) sets the tenant from
  messages that carry it (`ITenantScopedMessage`, internal to Trading).
  The consumers no longer set it themselves. Without the filter, RLS hides
  the trade from the consumer, and the cancel and reject tests fail.
- **The bus outbox polls every second.** Between empty polls the
  delivery service sleeps `QueryDelay`, and a commit wakes it only while it
  sleeps. In MassTransit 8.5.10, `BusOutboxNotification.Delivered()`
  cancels the current wait and does nothing when no wait is running. A
  commit that lands during a poll is missed, and its message waits the
  whole delay, 10 s by default. In tests this showed up as a random test
  taking about 10.2 s, and with the delay set to 20 s as about 20.2 s.
  `QueryDelay = 1 s` bounds that wait at one cheap query per second per
  instance.

## Relationship to existing ADRs

| ADR | Effect |
|---|---|
| [0004](0004-transactional-outbox.md) | **Amended in part.** "The saga's messages go through the same outbox" now holds through the consumer outbox on Trading's endpoints, not the bus outbox alone. Why: the bus outbox does not cover `ConsumeContext.Publish`, so the promise was not kept. The single outbox in `messaging`, Trading as the only publisher and the global retry all stand. The retry intervals are `200, 500, 1000, 2000, 5000` ms, not the `100…2000` ADR-0004 lists. They were widened in commit `8ad4e9c` (2026-09-17) when an approve could exhaust its retries before the saga existed under CI load. The policy, one global retry, is unchanged. |
| [0005](0005-multi-tenancy.md) | Upheld. Both layers still apply to consumers. The tenant is set earlier, by a filter, not inside the consumer. |
| [0008](0008-saga-placement-and-ownership.md) | Upheld. The saga stays in Trading. Its state and its messages now commit together. |
| [0039](0039-integration-tests-wait-for-consumers.md) | Upheld. Tests still wait for events, not clocks. `ConsumeSignals.Faulted` waits for the consumer's final failure. The observer reports it once, after the last retry. |

## Consequences

- An event from a Trading consumer or the saga is visible only if its write
  committed. `ConsumerPublishAtomicityTests` refuses the consumer's write
  for cancel and approve. It asserts that no `TradeCancelled` or
  `TradeActivated` reached Risk or Audit. Both tests fail with the outbox
  removed.
- The credit reservation release and finalize were still written to
  Risk's table from these consumers, in a second transaction. They
  committed even when Trading's write then failed.
  [ADR-0043](0043-reservation-follows-the-approval-decision.md) moves them
  to Risk's consumers of the published events.
- A new Trading consumer or saga gets the outbox only when its endpoint is
  added to the list in `AddTradingMassTransitConfiguration`. Its messages
  need `ITenantScopedMessage` if it reads tenant-owned tables.
