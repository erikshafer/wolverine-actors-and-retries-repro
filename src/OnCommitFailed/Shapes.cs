using System.Collections.Concurrent;
using JasperFx;
using Marten;
using Wolverine;
using Wolverine.Actors;
using Wolverine.Marten;
using Wolverine.Persistence.Sagas;

namespace OnCommitFailed;

// The same lost race four times: another session writes first, so the commit fails its version check.
// Each shape has the same OnCommitFailed method, which only the ordinary handler gets called on

public static class Race
{
    // The names of the shapes whose OnCommitFailed ran
    public static readonly ConcurrentQueue<string> Compensated = new();

    public static async Task LoseAsync(IDocumentStore store, Guid id)
    {
        await using var other = store.LightweightSession();
        other.Events.Append(id, new Outside());
        await other.SaveChangesAsync();
    }
}

public record Outside;

// 1. An ordinary aggregate handler
public record OpenOrder(Guid OrderId);
public record ShipOrder(Guid OrderId);
public record OrderOpened;
public record OrderShipped;

public class Order
{
    public Guid Id { get; set; }
    public void Apply(OrderOpened e) { }
    public void Apply(OrderShipped e) { }
    public void Apply(Outside e) { }
}

public static class OpenOrderHandler
{
    public static void Handle(OpenOrder command, IDocumentSession session) =>
        session.Events.StartStream<Order>(command.OrderId, new OrderOpened());
}

public static class ShipOrderHandler
{
    public static async Task<OrderShipped> Handle(ShipOrder command, [WriteAggregate] Order order, IDocumentStore store)
    {
        await Race.LoseAsync(store, command.OrderId);
        return new OrderShipped();
    }

    public static void OnCommitFailed(Exception e) => Race.Compensated.Enqueue("ordinary handler");
}

// 2. A saga stored as a document, with its version checked
public record StartParcel(Guid Id);
public record DeliverParcel(Guid Id);

public class Parcel : Saga, IRevisioned
{
    public Guid Id { get; set; }
    public int Attempts { get; set; }

    public static Parcel Start(StartParcel command) => new() { Id = command.Id };

    public async Task Handle(DeliverParcel command, IDocumentStore store)
    {
        Attempts++;
        await using var other = store.LightweightSession();
        var copy = await other.LoadAsync<Parcel>(command.Id);
        copy!.Attempts += 100;
        other.Store(copy);
        await other.SaveChangesAsync();
    }

    public static void OnCommitFailed(Exception e) => Race.Compensated.Enqueue("document saga");
}

// 3. An event-sourced saga
public record StartTrip(Guid Id);
public record EndTrip(Guid Id);
public record TripStarted(Guid Id);
public record TripEnded;

public class Trip : EventSourcedSaga
{
    public Guid Id { get; set; }

    public static TripStarted Start(StartTrip command) => new(command.Id);

    public async Task<TripEnded> Handle(EndTrip command, IDocumentStore store)
    {
        await Race.LoseAsync(store, command.Id);
        return new TripEnded();
    }

    public static void OnCommitFailed(Exception e) => Race.Compensated.Enqueue("event-sourced saga");

    public void Apply(TripStarted e) => Id = e.Id;
    public void Apply(TripEnded e) { }
    public void Apply(Outside e) { }
}

// 4. An event-sourced actor
public record StartShift(Guid Id);
public record EndShift(Guid Id);
public record ShiftStarted(Guid Id);
public record ShiftEnded;

[Actor("driver")]
public class Driver : EventSourcedActor
{
    public Guid Id { get; set; }

    public static ShiftStarted Start(StartShift command) => new(command.Id);

    public async Task<ShiftEnded> Handle(EndShift command, IDocumentStore store)
    {
        await Race.LoseAsync(store, command.Id);
        return new ShiftEnded();
    }

    public static void OnCommitFailed(Exception e) => Race.Compensated.Enqueue("event-sourced actor");

    public void Apply(ShiftStarted e) => Id = e.Id;
    public void Apply(ShiftEnded e) { }
    public void Apply(Outside e) { }
}
