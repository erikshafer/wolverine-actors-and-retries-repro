using Bobcat.Engine;
using Bobcat.Runtime;
using JasperFx.Core;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Wolverine.Bobcat;

namespace ShareClockReminders;

// Bobcat's clock is one for the whole process, so the tests run one at a time
[ClassDataSource<Database>(Shared = SharedType.PerTestSession)]
[NotInParallel]
public class Tests(Database database)
{
    // The gap: WhenTimePasses returns first, and the slot's own poll fires the reminder afterwards
    [Test]
    public async Task a_reminder_is_handled_when_time_passes_on_a_host_that_calls_ShareClock()
    {
        using var host = await database.StartHostAsync("shared", services => services.ShareClock());
        await new Spec(host).TheReminderIsHandledInsideTheStepAsync();
    }

    // Passes. The host's TimeProvider is the very clock that WhenTimePasses moves
    [Test]
    public async Task a_reminder_is_handled_when_time_passes_on_a_host_that_registers_the_clock_itself()
    {
        var clock = BobcatClock.Controllable();
        using var host = await database.StartHostAsync("itself", services => services.AddSingleton<TimeProvider>(clock));
        BobcatClock.Set(clock);
        await new Spec(host).TheReminderIsHandledInsideTheStepAsync();
    }
}

// No [BobcatScenario], so a Then step that finds a wrong throws
public class Spec(IHost host) : WolverineSpec(host)
{
    public async Task TheReminderIsHandledInsideTheStepAsync()
    {
        await WhenReceived(new OpenTab(Guid.NewGuid()));
        await WhenTimePasses(16.Minutes());
        ThenHandled<CloseOverdue>();
    }
}
