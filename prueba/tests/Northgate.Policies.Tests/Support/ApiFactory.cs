using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Northgate.Policies.Api.Infrastructure;

namespace Northgate.Policies.Tests.Support;

/// <summary>
/// Hosts the real API with a private in-memory SQLite database (real SQL, constraints and triggers)
/// and a fixed clock. One instance per test class.
/// </summary>
public sealed class ApiFactory : WebApplicationFactory<Program>
{
    private readonly string _connectionString;
    private readonly IReadOnlyDictionary<string, string> _settings;
    private readonly SqliteConnection _keepAlive;

    public ApiFactory() : this(null, null) { }

    /// <param name="settings">Extra configuration, e.g. ReviewRule overrides.</param>
    /// <param name="databaseName">Reuse a database across factories (simulates a restart with new settings).</param>
    public static ApiFactory With(IReadOnlyDictionary<string, string>? settings, string? databaseName = null) =>
        new(settings, databaseName);

    private ApiFactory(IReadOnlyDictionary<string, string>? settings, string? databaseName)
    {
        _settings = settings ?? new Dictionary<string, string>();
        DatabaseName = databaseName ?? $"test-{Guid.NewGuid():N}";
        _connectionString = $"Data Source=file:{DatabaseName}?mode=memory&cache=shared";
        // The shared in-memory database lives as long as one connection stays open.
        _keepAlive = new SqliteConnection(_connectionString);
        _keepAlive.Open();
    }

    public string DatabaseName { get; }

    /// <summary>Defaults to 2026-04-07 10:00 Europe/London (09:00 UTC, BST).</summary>
    public SettableClock Clock { get; } = new(new DateTimeOffset(2026, 4, 7, 9, 0, 0, TimeSpan.Zero));

    public void SetToday(DateOnly today) =>
        Clock.SetUtcNow(new DateTimeOffset(today.ToDateTime(new TimeOnly(9, 0)), TimeSpan.Zero));

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.UseSetting("ConnectionStrings:Default", _connectionString);
        foreach (var (key, value) in _settings) builder.UseSetting(key, value);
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

/// <summary>
/// A test clock that can move in both directions. FakeTimeProvider refuses to go back in time, but tests
/// sharing one API host set "today" independently.
/// </summary>
public sealed class SettableClock(DateTimeOffset start) : TimeProvider
{
    private DateTimeOffset _now = start;

    public override DateTimeOffset GetUtcNow() => _now;

    public void SetUtcNow(DateTimeOffset value) => _now = value;
}

public static class HttpAssertions
{
    public static async Task<JsonElement> ReadJsonAsync(this HttpResponseMessage response) =>
        await response.Content.ReadFromJsonAsync<JsonElement>();

    public static string ErrorCode(this JsonElement problem) => problem.GetProperty("errorCode").GetString()!;

    public static string Str(this JsonElement json, string property) => json.GetProperty(property).GetString()!;

    public static decimal Dec(this JsonElement json, string property) => json.GetProperty(property).GetDecimal();

    public static Task<HttpResponseMessage> PostJsonAsync(this HttpClient client, string url, object? body) =>
        client.PostAsJsonAsync(url, body);

    /// <summary>Creates a quote and returns its JSON; fails the test when creation is rejected.</summary>
    public static async Task<JsonElement> CreateQuoteAsync(this HttpClient client, string businessType, decimal insuredValue,
        string startDate = "2026-04-07", string businessName = "Casa Lola")
    {
        var response = await client.PostAsJsonAsync("/api/quotes", new { businessName, businessType, insuredValue, startDate });
        var json = await response.ReadJsonAsync();
        Xunit.Assert.True(response.StatusCode == System.Net.HttpStatusCode.Created, json.ToString());
        return json;
    }
}
