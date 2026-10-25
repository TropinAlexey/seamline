using System.Net.Http.Json;
using Npgsql;
using Seamline.Modules.Identity.Contracts;
using Seamline.Modules.Trading.Contracts;
using Seamline.Modules.Trading.Internal;
using Audit = Seamline.Modules.Audit.Internal;
using Risk = Seamline.Modules.Risk.Internal;
using Xunit;

namespace Seamline.IntegrationTests;

// ADR-0042: Trading's consumers publish through the consumer outbox, so an
// event leaves only with the write it describes. Before it, a consumer's
// context.Publish went straight to the transport: when the commit after it
// failed, Audit recorded a cancellation the trade never had.
//
// One class per test: a failing consumer is waited out through the whole
// retry schedule (8.7 s), and xUnit runs the tests of one class in sequence.
public sealed class SagaCancelDeliveryTests(SeamlineApiFactory factory)
    : ConsumerPublishAtomicityTests(factory), IClassFixture<SeamlineApiFactory>
{
    [Fact]
    public async Task Cancelling_through_the_saga_delivers_TradeCancelled_with_the_traders_login()
    {
        var tenantId = Guid.NewGuid();
        var (trader, login) = await AuthTestHelper.CreateAuthenticatedClientWithLoginAsync(Factory, tenantId, IdentityRoles.FrontOffice);
        var tradeId = await BookCreditPendingTradeAsync(trader);

        (await trader.PostAsync($"/trades/{tradeId}/cancel", content: null)).EnsureSuccessStatusCode();

        await Factory.Bus.Consumed<Audit.TradeCancelledAuditConsumer, TradeCancelled>(m => m.TradeId == tradeId);
        Assert.Equal([login], await AuditActorsAsync(tenantId, tradeId, "TradeCancelled"));
    }
}

public sealed class FailedSagaCancelTests(SeamlineApiFactory factory)
    : ConsumerPublishAtomicityTests(factory), IClassFixture<SeamlineApiFactory>
{
    [Fact]
    public async Task A_saga_cancel_whose_write_fails_publishes_no_TradeCancelled()
    {
        var tenantId = Guid.NewGuid();
        var trader = await AuthTestHelper.CreateAuthenticatedClientAsync(Factory, tenantId, IdentityRoles.FrontOffice);
        var tradeId = await BookCreditPendingTradeAsync(trader);

        await WithFailingHistoryInsertAsync(tradeId, async () =>
        {
            (await trader.PostAsync($"/trades/{tradeId}/cancel", content: null)).EnsureSuccessStatusCode();
            // After the last retry the outbox has dropped what the consumer
            // published; nothing can arrive later.
            await Factory.Bus.Faulted<TradeApprovalCancelledConsumer, TradeApprovalCancelled>(m => m.TradeId == tradeId);
        });

        Assert.Equal("CreditPending", (await trader.GetFromJsonAsync<StateDto>($"/trades/{tradeId}"))!.State);
        Assert.False(Factory.Bus.HasConsumed<Audit.TradeCancelledAuditConsumer, TradeCancelled>(m => m.TradeId == tradeId));
        Assert.Empty(await AuditActorsAsync(tenantId, tradeId, "TradeCancelled"));
        // The reservation follows the event, not the attempt (ADR-0043): a
        // trade still awaiting approval still counts against its limit.
        Assert.Equal(50_000m, await ExposureAsync(trader, tradeId));
    }
}

public sealed class FailedApprovalTests(SeamlineApiFactory factory)
    : ConsumerPublishAtomicityTests(factory), IClassFixture<SeamlineApiFactory>
{
    [Fact]
    public async Task An_approval_whose_write_fails_publishes_no_TradeActivated()
    {
        var tenantId = Guid.NewGuid();
        var trader = await AuthTestHelper.CreateAuthenticatedClientAsync(Factory, tenantId, IdentityRoles.FrontOffice);
        var risk = await AuthTestHelper.CreateAuthenticatedClientAsync(Factory, tenantId, IdentityRoles.MiddleOffice);
        var tradeId = await BookCreditPendingTradeAsync(trader);

        await WithFailingHistoryInsertAsync(tradeId, async () =>
        {
            (await risk.PostAsync($"/trades/{tradeId}/approve", content: null)).EnsureSuccessStatusCode();
            await Factory.Bus.Faulted<TradeApprovalCompletedConsumer, TradeApprovalCompleted>(m => m.TradeId == tradeId);
        });

        Assert.Equal("CreditPending", (await trader.GetFromJsonAsync<StateDto>($"/trades/{tradeId}"))!.State);
        Assert.False(Factory.Bus.HasConsumed<Risk.TradeActivatedConsumer, TradeActivated>(m => m.TradeId == tradeId));
        Assert.Empty(await trader.GetPositionsAsync<object>());
        Assert.Empty(await AuditActorsAsync(tenantId, tradeId, "TradeActivated"));
    }
}

public abstract class ConsumerPublishAtomicityTests(SeamlineApiFactory factory)
{
    protected SeamlineApiFactory Factory { get; } = factory;

    protected static async Task<decimal> ExposureAsync(HttpClient trader, Guid tradeId)
    {
        var trade = (await trader.GetFromJsonAsync<CounterpartyRefDto>($"/trades/{tradeId}"))!;
        return (await trader.GetFromJsonAsync<ExposureDto>($"/counterparties/{trade.CounterpartyId}/exposure"))!.CurrentExposure;
    }

    // Notional 50,000 against a 1,000 limit: the trade parks in CreditPending
    // with a live saga.
    protected static async Task<Guid> BookCreditPendingTradeAsync(HttpClient trader)
    {
        var counterparty = await trader.PostAsJsonAsync("/counterparties/", new { name = "Small Cap Co", creditLimit = 1_000m });
        counterparty.EnsureSuccessStatusCode();
        var counterpartyId = (await counterparty.Content.ReadFromJsonAsync<IdDto>())!.Id;

        var created = await trader.PostAsJsonAsync("/trades/", new
        {
            commodityCode = "GAS",
            deliveryPeriod = "2027-04",
            direction = "Buy",
            volume = 1_000m,
            price = 50m,
            counterpartyId
        });
        created.EnsureSuccessStatusCode();
        var tradeId = (await created.Content.ReadFromJsonAsync<IdDto>())!.Id;

        var submitted = await trader.PostAsync($"/trades/{tradeId}/submit", content: null);
        Assert.Equal("CreditPending", (await submitted.Content.ReadFromJsonAsync<StateDto>())!.State);
        return tradeId;
    }

    // Any further history row for this trade fails, so the consumer that
    // applies the saga's decision fails on every retry. Keyed on the trade
    // id, so no other test is affected.
    protected async Task WithFailingHistoryInsertAsync(Guid tradeId, Func<Task> act)
    {
        var name = $"fail_{tradeId:N}";
        await ExecuteAsOwnerAsync($"""
            CREATE FUNCTION trading.{name}() RETURNS trigger LANGUAGE plpgsql AS
            $$ BEGIN RAISE EXCEPTION 'history insert refused by the test'; END $$;
            CREATE TRIGGER {name} BEFORE INSERT ON trading.trade_history
            FOR EACH ROW WHEN (NEW.trade_id = '{tradeId}') EXECUTE FUNCTION trading.{name}();
            """);
        try
        {
            await act();
        }
        finally
        {
            await ExecuteAsOwnerAsync($"""
                DROP TRIGGER {name} ON trading.trade_history;
                DROP FUNCTION trading.{name}();
                """);
        }
    }

    protected async Task<List<string>> AuditActorsAsync(Guid tenantId, Guid tradeId, string action)
    {
        await using var connection = new NpgsqlConnection(Factory.ConnectionString);
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText =
            "SELECT actor FROM audit.audit_event WHERE tenant_id = @tenantId AND entity_id = @tradeId AND action = @action";
        command.Parameters.AddWithValue("tenantId", tenantId);
        command.Parameters.AddWithValue("tradeId", tradeId);
        command.Parameters.AddWithValue("action", action);

        var actors = new List<string>();
        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
            actors.Add(reader.GetString(0));
        return actors;
    }

    private async Task ExecuteAsOwnerAsync(string sql)
    {
        await using var connection = new NpgsqlConnection(Factory.ConnectionString);
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        await command.ExecuteNonQueryAsync();
    }

    private sealed record IdDto(Guid Id);

    protected sealed record StateDto(string State);

    private sealed record CounterpartyRefDto(Guid CounterpartyId);

    private sealed record ExposureDto(decimal CurrentExposure);
}
