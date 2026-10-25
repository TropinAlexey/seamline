using MassTransit;
using Seamline.SharedKernel;

namespace Seamline.Modules.Trading.Internal;

// A message whose consumer reads tenant-owned Trading tables.
internal interface ITenantScopedMessage
{
    Guid TenantId { get; }
}

// Sets the tenant before the consumer outbox opens its transaction (ADR-0042).
// TenantSessionVariableInterceptor sets app.tenant_id once, when the
// connection opens; the outbox opens it before the consumer runs, so a tenant
// set inside the consumer would come too late and RLS would hide the trade.
internal sealed class TenantFromMessageFilter<T>(TenantContext tenantContext) : IFilter<ConsumeContext<T>>
    where T : class
{
    public Task Send(ConsumeContext<T> context, IPipe<ConsumeContext<T>> next)
    {
        if (context.Message is ITenantScopedMessage message)
            tenantContext.SetTenant(new TenantId(message.TenantId));
        return next.Send(context);
    }

    public void Probe(ProbeContext context) => context.CreateFilterScope("tenantFromMessage");
}
