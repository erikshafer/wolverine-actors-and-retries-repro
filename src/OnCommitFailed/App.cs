using JasperFx.Resources;
using Marten;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Testcontainers.PostgreSql;
using TUnit.Core.Interfaces;
using Wolverine;
using Wolverine.Actors;
using Wolverine.Marten;
using Wolverine.Postgresql;

namespace OnCommitFailed;

public class App : IAsyncInitializer, IAsyncDisposable
{
    private readonly PostgreSqlContainer _postgres = new PostgreSqlBuilder("postgres:19.0").Build();

    public IHost Host { get; private set; } = null!;

    public async Task InitializeAsync()
    {
        await _postgres.StartAsync();
        Host = Microsoft.Extensions.Hosting.Host.CreateDefaultBuilder().UseEnvironment("Development")
            .ConfigureLogging(x => x.ClearProviders())
            .UseWolverine(opts =>
            {
                opts.ApplicationAssembly = typeof(App).Assembly;
                opts.Durability.Mode = DurabilityMode.Solo;
                opts.Services.AddMarten(m =>
                {
                    m.Connection(_postgres.GetConnectionString());
                    m.DisableNpgsqlLogging = true;
                }).IntegrateWithWolverine();
                opts.UseActors(actors => actors.GlobalPartitioned(t => t.UseShardedPostgresqlQueues("actors", 4)));
                opts.Policies.AutoApplyTransactions();
                opts.Services.AddResourceSetupOnStartup();
            }).Build();
        await Host.StartAsync();
    }

    public async ValueTask DisposeAsync()
    {
        if (Host is not null)
        {
            await Host.StopAsync();
            Host.Dispose();
        }

        await _postgres.DisposeAsync();
    }
}
