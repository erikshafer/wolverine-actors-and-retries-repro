using System.Net.Http.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Wolverine;
using Wolverine.ErrorHandling;
using Wolverine.Http;

namespace MultipliedRetries;

// One application-wide RetryTimes(2): one attempt and two retries, so the handler should run 3 times
[NotInParallel]
public class Tests
{
    // Passes. InvokeAsync() alone follows the rule
    [Test]
    public async Task invoking_the_handler_runs_it_3_times()
    {
        await using var app = await StartAsync();
        await using var scope = app.Services.CreateAsyncScope();
        await Assert.ThrowsAsync<GatewayDown>(() =>
            scope.ServiceProvider.GetRequiredService<IMessageBus>().InvokeAsync(new Charge(1)));
        await Assert.That(ChargeHandler.Runs).IsEqualTo(3);
    }

    // The gap. InvokeAsync() uses up the retries, and then the endpoint retries the whole request: 9 runs
    [Test]
    public async Task posting_to_an_endpoint_that_relays_runs_it_3_times()
    {
        await using var app = await StartAsync();
        await PostAsync(app);
        await Assert.That(ChargeHandler.Runs).IsEqualTo(3);
    }

    // Passes. The way out today, for the whole application
    [Test]
    public async Task the_same_without_global_policies_on_endpoints_runs_it_3_times()
    {
        await using var app = await StartAsync(applyGlobalErrorPolicies: false);
        await PostAsync(app);
        await Assert.That(ChargeHandler.Runs).IsEqualTo(3);
    }

    private static async Task<WebApplication> StartAsync(bool applyGlobalErrorPolicies = true)
    {
        ChargeHandler.Runs = 0;
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "Development" });
        builder.Logging.ClearProviders();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Host.UseWolverine(opts =>
        {
            opts.ApplicationAssembly = typeof(Tests).Assembly;
            opts.Policies.OnException<GatewayDown>().RetryTimes(2);
        });
        builder.Services.AddWolverineHttp();
        var app = builder.Build();
        app.MapWolverineEndpoints(opts => opts.ApplyGlobalErrorPolicies = applyGlobalErrorPolicies);
        await app.StartAsync();
        return app;
    }

    private static async Task PostAsync(WebApplication app)
    {
        using var client = new HttpClient { BaseAddress = new Uri(app.Urls.Single()) };
        await client.PostAsJsonAsync("/charge", new Charge(1));
    }
}

public record Charge(int No);

public class GatewayDown : Exception;

public static class ChargeEndpoint
{
    [WolverinePost("/charge")]
    public static Task Post(Charge command, IMessageBus bus) => bus.InvokeAsync(command);
}

public static class ChargeHandler
{
    public static int Runs;

    public static void Handle(Charge command)
    {
        Runs++;
        throw new GatewayDown();
    }
}
