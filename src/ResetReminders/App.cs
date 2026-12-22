using System.Collections.Concurrent;
using JasperFx.Resources;
using Marten;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Testcontainers.PostgreSql;
using TUnit.Core.Interfaces;
using Wolverine;
using Wolverine.Actors;
using Wolverine.Marten;
using Wolverine.Persistence.Sagas;
using Wolverine.Postgresql;

namespace ResetReminders;

public class Database : IAsyncInitializer, IAsyncDisposable
{
    private readonly PostgreSqlContainer _postgres = new PostgreSqlBuilder("postgres:19.0").Build();

    public Task InitializeAsync() => _postgres.StartAsync();

    public ValueTask DisposeAsync() => _postgres.DisposeAsync();

    // A host of its own for each test, in a schema of its own
    public async Task<IHost> StartHostAsync(string schema, Action<IServiceCollection> addClock)
    {
        var host = Host.CreateDefaultBuilder().UseEnvironment("Development")
            .ConfigureLogging(x => x.ClearProviders())
            .UseWolverine(opts =>
            {
                opts.ApplicationAssembly = typeof(Database).Assembly;
                opts.Durability.Mode = DurabilityMode.Solo;
                addClock(opts.Services);
                opts.Services.AddMarten(m =>
                {
                    m.Connection(_postgres.GetConnectionString());
                    m.DatabaseSchemaName = schema;
                    m.DisableNpgsqlLogging = true;
                }).IntegrateWithWolverine(x => x.MessageStorageSchemaName = schema);
                opts.UseActors(actors => actors.GlobalPartitioned(t => t.UseShardedPostgresqlQueues(schema, 4)));
                opts.Services.AddResourceSetupOnStartup();
            }).Build();
        await host.StartAsync();
        return host;
    }
}

public record OpenTab([property: SagaIdentity] Guid Id);
public record TabOpened(Guid Id);
public record CloseOverdue;
public record TabClosed(Guid Id);

// Opening a tab sets its reminder, due in 15 minutes
[Actor("tab")]
[ActorReminder("close", typeof(CloseOverdue), IntervalSeconds = 900)]
public class Tab : EventSourcedActor
{
    public static readonly ConcurrentBag<Guid> Reminded = [];

    public Guid Id { get; set; }

    public static TabOpened Start(OpenTab command) => new(command.Id);

    public TabClosed Handle(CloseOverdue reminder)
    {
        Reminded.Add(Id);
        return new(Id);
    }

    public void Apply(TabOpened e) => Id = e.Id;
    public void Apply(TabClosed e) { }
}
