using Seamline.SharedKernel;

namespace Seamline.Modules.Risk.Contracts;

// Synchronous, in-process command contract — the one write path Risk
// exposes. Risk owns no data anyone else enters; the only thing it ever
// writes is its own credit decisions. See ADR-0008. An index-priced trade
// passes its pricing terms instead of a price (ADR-0035). Only the credit
// check is synchronous, because submit needs its answer. What happens to
// the reservation afterwards follows Trading's events (ADR-0031, ADR-0043).
public interface ICreditReservationService
{
    Task<CreditReservationResult> TryReserveAsync(
        Guid tenantId, Guid counterpartyId, Guid tradeId,
        string commodityCode, string deliveryPeriod,
        decimal signedVolume, decimal? tradePrice,
        IndexPricingTerms? pricing = null,
        CancellationToken cancellationToken = default);
}
