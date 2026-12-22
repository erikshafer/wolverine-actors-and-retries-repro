using JasperFx.Core;
using JasperFx.Resources;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Wolverine.Actors;
using Wolverine.Bobcat;

namespace ResetReminders;

[ClassDataSource<Database>(Shared = SharedType.PerTestSession)]
[NotInParallel]
public class Tests(Database database)
{
    // The gap: the reminder's row is gone, but the slot has it in memory and fires it at the next specification's actor
    [Test]
    public Task a_reminder_is_forgotten_after_ResetAsync() => TheReminderIsForgottenAsync("bobcat", (spec, _) => spec.ResetAsync());

    // Fails on 7.3.0 too. Fixed on Wolverine's main branch for 7.4, by JasperFx/wolverine PR 6880
    [Test]
    public Task a_reminder_is_forgotten_after_ResetResourceState() => TheReminderIsForgottenAsync("resources", (_, host) => host.ResetResourceState());

    private async Task TheReminderIsForgottenAsync(string schema, Func<Spec, IHost, Task> reset)
    {
        var clock = new OwnClock();
        using var host = await database.StartHostAsync(schema, services => services.AddSingleton<TimeProvider>(clock));
        var spec = new Spec(host);
        var id = Guid.NewGuid();

        // One specification opens a tab, which sets its reminder
        await spec.WhenReceived(new OpenTab(id));
        var registry = host.Services.GetRequiredService<IActorRegistry>();
        var actor = new Uri($"actor://tab/{id}");
        await Assert.That((await registry.RemindersAsync(actor)).Count).IsEqualTo(1);

        await reset(spec, host);
        await Assert.That((await registry.RemindersAsync(actor)).Count).IsEqualTo(0);

        // The next one uses the same id, sets no reminder, and lets 16 minutes pass. A slot looks for due reminders every second
        await spec.GivenEvents<Tab>(id, new TabOpened(id));
        clock.Offset = 16.Minutes();
        await Task.Delay(3.Seconds());

        await Assert.That(Tab.Reminded).DoesNotContain(id);
    }
}

public class Spec(IHost host) : WolverineSpec(host);

public class OwnClock : TimeProvider
{
    public TimeSpan Offset { get; set; }

    public override DateTimeOffset GetUtcNow() => base.GetUtcNow() + Offset;
}
