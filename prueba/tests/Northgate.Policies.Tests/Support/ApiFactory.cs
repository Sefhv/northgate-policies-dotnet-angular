using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Time.Testing;
using Northgate.Policies.Api.Infrastructure;

namespace Northgate.Policies.Tests.Support;

/// <summary>
/// Hosts the real API with a private in-memory SQLite database (real SQL, constraints and triggers)
/// and a fixed clock. One instance per test class.
/// </summary>
public sealed class ApiFactory : WebApplicationFactory<Program>
{
    private readonly string _connectionString = $"Data Source=file:test-{Guid.NewGuid():N}?mode=memory&cache=shared";
    private readonly SqliteConnection _keepAlive;

    public ApiFactory()
    {
        // The shared in-memory database lives as long as one connection stays open.
        _keepAlive = new SqliteConnection(_connectionString);
        _keepAlive.Open();
    }

    /// <summary>Defaults to 2026-04-07 10:00 Europe/London (09:00 UTC, BST).</summary>
    public FakeTimeProvider Clock { get; } = new(new DateTimeOffset(2026, 4, 7, 9, 0, 0, TimeSpan.Zero));

    public void SetToday(DateOnly today) =>
        Clock.SetUtcNow(new DateTimeOffset(today.ToDateTime(new TimeOnly(9, 0)), TimeSpan.Zero));

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.UseSetting("ConnectionStrings:Default", _connectionString);
        builder.ConfigureServices(services =>
        {
            services.RemoveAll<TimeProvider>();
            services.AddSingleton<TimeProvider>(Clock);
            services.AddControllers().AddApplicationPart(typeof(ApiFactory).Assembly);
        });
    }

    public HttpClient CreateAgentClient(string agentId = "agent-test")
    {
        var client = CreateClient();
        client.DefaultRequestHeaders.Add("X-Agent-Id", agentId);
        return client;
    }

    public T WithDb<T>(Func<AppDbContext, T> action)
    {
        using var scope = Services.CreateScope();
        return action(scope.ServiceProvider.GetRequiredService<AppDbContext>());
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing) _keepAlive.Dispose();
    }
}

public static class HttpAssertions
{
    public static async Task<JsonElement> ReadJsonAsync(this HttpResponseMessage response) =>
        await response.Content.ReadFromJsonAsync<JsonElement>();

    public static string ErrorCode(this JsonElement problem) => problem.GetProperty("errorCode").GetString()!;
}
