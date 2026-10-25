using MassTransit;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Configuration;
using Npgsql;

namespace Seamline.IntegrationTests;

public sealed class SeamlineApiFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    // Program.cs reads MessageBroker:Transport synchronously, before
    // builder.Build() — by which point ConfigureWebHost's
    // ConfigureAppConfiguration override hasn't been applied yet (it's
    // wired in at Build() time). An env var, read as part of
    // WebApplication.CreateBuilder(args) itself, is early enough; set it
    // once, statically, before any host in this test run gets created.
    // Process-wide and never unset — safe only because every
    // SeamlineApiFactory in this test run wants the same value.
    static SeamlineApiFactory()
    {
        Environment.SetEnvironmentVariable("MessageBroker__Transport", "InMemory");
        Environment.SetEnvironmentVariable("RateLimiting__LoginPermitLimit", "10000");
    }

    // This factory's own database, copied from SharedPostgres's migrated
    // template before the host is built.
    private string _connectionString = string.Empty;

    // Exposed so tests can assert against tables no module exposes over HTTP
    // (e.g. audit.audit_event) without punching an InternalsVisibleTo hole
    // through the module boundary just for test access.
    public string ConnectionString => _connectionString;

    // Consumers this host has finished — what tests wait on instead of a
    // clock (ConsumeSignals).
    public ConsumeSignals Bus { get; } = new();

    // Same restricted role the app itself connects as — for tests that need
    // to prove the RLS policies (ADR-0005 layer 2) hold even for a raw SQL
    // connection that never goes through EF Core's query filter at all.
    public string AppConnectionString => new NpgsqlConnectionStringBuilder(_connectionString)
    {
        Username = "seamline_app",
        Password = "seamline_app"
    }.ConnectionString;

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        var migratorConnectionString = _connectionString;

        var appConnectionStringBuilder = new NpgsqlConnectionStringBuilder(migratorConnectionString)
        {
            Username = "seamline_app",
            Password = "seamline_app"
        };

        builder.ConfigureTestServices(services =>
        {
            // The host does not finish starting until the bus has: the first
            // request of a test can no longer outrun the consumers and the
            // outbox delivery service. MassTransit's default lets StartAsync
            // return while the bus is still starting in the background,
            // which under a fully parallel test run took seconds.
            services.Configure<MassTransitHostOptions>(options => options.WaitUntilStarted = true);
            services.AddConsumeObserver(_ => Bus);
        });

        builder.ConfigureAppConfiguration((_, config) =>
        {
            config.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:PostgresMigrator"] = migratorConnectionString,
                ["ConnectionStrings:Postgres"] = appConnectionStringBuilder.ConnectionString
            });
        });
    }

    public async Task InitializeAsync() => _connectionString = await SharedPostgres.CreateDatabaseAsync();

    // The shared container outlives every factory; Testcontainers removes it
    // when the test process exits.
    async Task IAsyncLifetime.DisposeAsync() => await base.DisposeAsync();
}
