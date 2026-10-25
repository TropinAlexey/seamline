using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Npgsql;
using Testcontainers.PostgreSql;

namespace Seamline.IntegrationTests;

// One Postgres container for the whole test run, and one migrated template
// database in it. Each SeamlineApiFactory gets its own copy of the template,
// so test classes stay as isolated as with a container each, without 20-odd
// containers starting and every migration running 20-odd times. The app's
// own migrations then find nothing to do.
internal static class SharedPostgres
{
    private const string TemplateDatabase = "seamline_template";

    private static readonly PostgreSqlContainer Container = new PostgreSqlBuilder("postgres:17-alpine")
        .WithUsername("seamline")
        .WithPassword("seamline")
        .WithDatabase("seamline")
        // Every factory's host pools connections per module DbContext; the
        // default 100 was enough for one host, not for all of them at once.
        .WithCommand("-c", "max_connections=1000")
        .Build();

    private static readonly Lazy<Task> Template = new(PrepareTemplateAsync);

    // CREATE DATABASE ... TEMPLATE fails while any other session is connected
    // to the template, and a copy in progress is such a session.
    private static readonly SemaphoreSlim CopyGate = new(1, 1);

    // Owner connection string to a fresh, fully migrated database.
    public static async Task<string> CreateDatabaseAsync()
    {
        await Template.Value;
        var database = $"seamline_{Guid.NewGuid():N}";

        await CopyGate.WaitAsync();
        try
        {
            await ExecuteAsync(Container.GetConnectionString(), $"CREATE DATABASE {database} TEMPLATE {TemplateDatabase}");
        }
        finally
        {
            CopyGate.Release();
        }
        return ConnectionString(database);
    }

    private static async Task PrepareTemplateAsync()
    {
        await Container.StartAsync();

        // Mirrors docker/postgres-init/01-create-app-role.sql. A role belongs
        // to the cluster, so once is enough for every copy.
        await ExecuteAsync(Container.GetConnectionString(), "CREATE ROLE seamline_app WITH LOGIN PASSWORD 'seamline_app'");
        await ExecuteAsync(Container.GetConnectionString(), $"CREATE DATABASE {TemplateDatabase}");

        // Starting the API runs every module's migrations against the template.
        await using (var host = new MigrationHost(ConnectionString(TemplateDatabase)))
            _ = host.Services;

        // Pooled connections to the template would block every copy.
        NpgsqlConnection.ClearAllPools();
    }

    private static string ConnectionString(string database) =>
        new NpgsqlConnectionStringBuilder(Container.GetConnectionString()) { Database = database }.ConnectionString;

    private static async Task ExecuteAsync(string connectionString, string sql)
    {
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        await command.ExecuteNonQueryAsync();
    }

    private sealed class MigrationHost(string connectionString) : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder) =>
            builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:PostgresMigrator"] = connectionString,
                ["ConnectionStrings:Postgres"] = new NpgsqlConnectionStringBuilder(connectionString)
                {
                    Username = "seamline_app",
                    Password = "seamline_app"
                }.ConnectionString
            }));
    }
}
