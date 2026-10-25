# ADR-0043: The credit reservation follows the approval decision through events

## Status

Accepted. Extends [ADR-0031](0031-risk-read-models-for-the-ui.md).

## Context

[ADR-0031](0031-risk-read-models-for-the-ui.md) made reservations follow
the trade. Risk's `TradeDeliveredConsumer` releases a reservation, and
`TradeAmendedConsumer` moves it. The approval decision was the exception.
`TradeApprovalCompletedConsumer` and `TradeApprovalCancelledConsumer` in
Trading called `ICreditReservationService.FinalizeAsync` / `ReleaseAsync`.
Those calls wrote Risk's table through Risk's DbContext, in a second
transaction.

[ADR-0042](0042-consumer-outbox-for-trading-endpoints.md) made the Trading
side atomic, and that exposed the gap. When the trade's write failed, the
release had already committed. A trade still in `CreditPending` then
stopped counting against its counterparty's limit. That held for every
retry and for good if the consumer gave up. No test checked that reject or
cancel released anything. The test named "…releases the reservation…"
checked only positions.

## Decision

- **Risk applies the decision from Trading's events, in its own
  transaction.**
  - `TradeActivatedConsumer` confirms a provisional reservation, in the
    same `SaveChanges` as the position.
  - New `TradeRejectedConsumer` and `TradeCancelledConsumer` release it.
    A draft cancelled before submit has no reservation, and that is fine.
- **The credit check stays synchronous; nothing else does.**
  `ICreditReservationService` keeps only `TryReserveAsync`, because submit
  needs its answer. `FinalizeAsync` and `ReleaseAsync` are removed. Trading
  no longer writes to Risk at all.
- **Confirmation never revives a release.** `MarkReserved` moves only a
  `Provisional` reservation. A redelivered `TradeActivated` that arrives
  after delivery released the reservation leaves it released.

## Relationship to existing ADRs

| ADR | Effect |
|---|---|
| [0031](0031-risk-read-models-for-the-ui.md) | Extended. "Reservations follow the trade" now covers approval, rejection and cancellation too, by the same mechanism as delivery and amendment. |
| [0008](0008-saga-placement-and-ownership.md) | Upheld. Compensation still releases the reservation on rejection or expiry. Risk does it on `TradeRejected` instead of Trading doing it through a Risk service. |
| [0042](0042-consumer-outbox-for-trading-endpoints.md) | Completes it. The events are published only with the trade's write, and the reservation changes only when they arrive. A failed decision leaves both sides untouched. |

## Consequences

- Trade state and reservation can no longer disagree for good. Between
  Trading's commit and Risk's consumer they can disagree briefly. In that
  window a rejected or cancelled breach still counts against the limit,
  which errs on the safe side.
- Tests: `RiskViewsTests` asserts exposure after approve, reject and cancel
  of a breach (the reject and cancel tests fail without the new consumers).
  `ConsumerPublishAtomicityTests` asserts that a failed cancel keeps the
  exposure. Two unit tests cover `MarkReserved`.
