using MassTransit;
using Microsoft.EntityFrameworkCore;
using Seamline.Modules.Trading.Contracts;
using Seamline.SharedKernel;

namespace Seamline.Modules.Risk.Internal;

// A rejected breach, by risk or by the approval timeout, no longer counts
// against its counterparty's limit (ADR-0043).
internal sealed class TradeRejectedConsumer(RiskDbContext db, TenantContext tenantContext) : IConsumer<TradeRejected>
{
    public async Task Consume(ConsumeContext<TradeRejected> context)
    {
        var message = context.Message;
        tenantContext.SetTenant(new TenantId(message.TenantId));

        var reservation = await db.CreditReservations.FirstOrDefaultAsync(r => r.TradeId == message.TradeId, context.CancellationToken);
        reservation?.Release();
        await db.SaveChangesAsync(context.CancellationToken);
    }
}
