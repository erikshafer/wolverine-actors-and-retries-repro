using JasperFx.Core;
using Wolverine.Tracking;

namespace OnCommitFailed;

[ClassDataSource<App>(Shared = SharedType.PerTestSession)]
[NotInParallel]
public class Tests(App app)
{
    // Passes
    [Test]
    public Task it_runs_on_an_ordinary_handler() => LoseTheRaceAsync("ordinary handler", id => new OpenOrder(id), id => new ShipOrder(id));

    // The gap: the method is dropped with no warning, and the message ends as a dead letter
    [Test]
    public Task it_runs_on_a_document_saga() => LoseTheRaceAsync("document saga", id => new StartParcel(id), id => new DeliverParcel(id));

    [Test]
    public Task it_runs_on_an_event_sourced_saga() => LoseTheRaceAsync("event-sourced saga", id => new StartTrip(id), id => new EndTrip(id));

    [Test]
    public Task it_runs_on_an_event_sourced_actor() => LoseTheRaceAsync("event-sourced actor", id => new StartShift(id), id => new EndShift(id));

    private async Task LoseTheRaceAsync(string shape, Func<Guid, object> start, Func<Guid, object> lose)
    {
        var id = Guid.NewGuid();
        await app.Host.TrackActivity().Timeout(30.Seconds()).SendMessageAndWaitAsync(start(id));

        var session = await app.Host.TrackActivity().Timeout(30.Seconds()).DoNotAssertOnExceptionsDetected().SendMessageAndWaitAsync(lose(id));
        Console.WriteLine($"{shape}: OnCommitFailed ran: {Race.Compensated.Contains(shape)}; dead letters: {session.MovedToErrorQueue.Envelopes().Count()}");

        await Assert.That(Race.Compensated).Contains(shape);
    }
}
