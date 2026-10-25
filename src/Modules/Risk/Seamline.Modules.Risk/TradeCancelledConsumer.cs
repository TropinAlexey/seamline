using MassTransit;
using Microsoft.EntityFrameworkCore;
using Seamline.Modules.Trading.Contracts;
using Seamline.SharedKernel;

namespace Seamline.Modules.Risk.Internal;

// A trade cancelled while awaiting approval releases its provisional
// reservation (ADR-0043). A draft was never credit-checked and has none.
internal sealed class TradeCancelledConsumer(RiskDbContext db, TenantContext tenantContext) : IConsumer<TradeCancelled>
{
    public async Task Consume(ConsumeContext<TradeCancelled> context)
    {
        var message = context.Message;
        tenantContext.SetTenant(new TenantId(message.TenantId));

        var reservation = await db.CreditReservations.FirstOrDefaultAsync(r => r.TradeId == message.TradeId, context.CancellationToken);
        reservation?.Release();
        await db.SaveChangesAsync(context.CancellationToken);
    }
}
