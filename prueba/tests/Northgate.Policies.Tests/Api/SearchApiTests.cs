using System.Net;
using System.Text.Json;
using Northgate.Policies.Tests.Support;

namespace Northgate.Policies.Tests.Api;

/// <summary>
/// sbp-r06-search test cases TC-R06-01..10. Today 2026-09-01. Seed (created once per fixture):
/// A "Taller Ruiz SL" Active; B "Café Sol" cancelled effective 2026-08-15; C "Ruiz Office" term ended 2026-08-31;
/// D "Bar Ruiz" cancellation scheduled for 2026-10-01; 25 further Active policies without "ruiz".
/// </summary>
public class SearchApiTests : IClassFixture<ApiFactory>, IAsyncLifetime
{
    private static readonly DateOnly Today = new(2026, 9, 1);
    private readonly ApiFactory _api;
    private readonly HttpClient _client;
    private string A = "", B = "", C = "", D = "";

    public SearchApiTests(ApiFactory api)
    {
        _api = api;
        _api.SetToday(Today);
        _client = api.CreateAgentClient("agent-017");
    }

    public async Task InitializeAsync()
    {
        // Tests of one class run one after another, so seeding on first use is safe.
        if (_api.WithDb(db => db.Policies.Count()) == 0) await Seed();
        string Number(string name) => _api.WithDb(db => db.Policies.Single(p => p.BusinessName == name).PolicyNumber);
        (A, B, C, D) = (Number("Taller Ruiz SL"), Number("Café Sol"), Number("Ruiz Office"), Number("Bar Ruiz"));
        _api.SetToday(Today);
    }

    public Task DisposeAsync() => Task.CompletedTask;

    private async Task Seed()
    {
        C = await _api.IssuePolicyAsync(_client, "Office", 100_000m, new DateOnly(2025, 9, 1), "Ruiz Office");
        A = await _api.IssuePolicyAsync(_client, "Workshop", 200_000m, new DateOnly(2026, 4, 7), "Taller Ruiz SL");
        B = await _api.IssuePolicyAsync(_client, "Office", 100_000m, new DateOnly(2026, 8, 1), "Café Sol");
        _api.SetToday(new DateOnly(2026, 8, 15));
        Assert.Equal(HttpStatusCode.OK, (await _client.CancelAsync(B, "2026-08-15")).StatusCode);
        D = await _api.IssuePolicyAsync(_client, "Office", 100_000m, Today, "Bar Ruiz");
        Assert.Equal(HttpStatusCode.OK, (await _client.CancelAsync(D, "2026-10-01")).StatusCode);
        for (var i = 1; i <= 25; i++)
            await _api.IssuePolicyAsync(_client, "Office", 100_000m, Today, $"Business {i:D2}");
    }

    private async Task<JsonElement> Search(string queryString)
    {
        var response = await _client.GetAsync($"/api/policies{queryString}");
        var json = await response.ReadJsonAsync();
        Assert.True(response.StatusCode == HttpStatusCode.OK, json.ToString());
        return json;
    }

    private static List<string> Numbers(JsonElement result) =>
        result.GetProperty("items").EnumerateArray().Select(i => i.Str("policyNumber")).ToList();

    private async Task<JsonElement> Invalid(string queryString)
    {
        var response = await _client.GetAsync($"/api/policies{queryString}");
        var problem = await response.ReadJsonAsync();
        Assert.True(response.StatusCode == HttpStatusCode.BadRequest, problem.ToString());
        Assert.Equal("VALIDATION_FAILED", problem.ErrorCode());
        return problem;
    }

    [Fact]
    [Trait("Criterion", "TC-R06-01")]
    public async Task TC_R06_01_query_is_trimmed_and_case_insensitive()
    {
        var result = await Search("?query=%20%20RUIZ%20");

        Assert.Equal([D, A, C], Numbers(result));   // issue date descending
    }

    [Fact]
    [Trait("Criterion", "TC-R06-01")]
    public async Task TC_R06_01_items_carry_the_R06_API_fields()
    {
        var item = (await Search("?query=taller")).GetProperty("items").EnumerateArray().Single();

        Assert.Equal(A, item.Str("policyNumber"));
        Assert.Equal("Taller Ruiz SL", item.Str("businessName"));
        Assert.Equal("Workshop", item.Str("businessType"));
        Assert.Equal(200_000.00m, item.Dec("insuredValue"));
        Assert.Equal(900.00m, item.Dec("annualPremium"));
        Assert.Equal("Active", item.Str("status"));
        Assert.Equal("2026-04-07", item.Str("termStart"));
        Assert.Equal("2027-04-06", item.Str("termEnd"));
    }

    [Fact]
    [Trait("Criterion", "TC-R06-02")]
    public async Task TC_R06_02_query_matches_the_policy_number()
    {
        Assert.Equal("NGC-2026-000002", B);

        var result = await Search("?query=2026-000002");

        Assert.Equal([B], Numbers(result));
    }

    [Fact]
    [Trait("Criterion", "TC-R06-03")]
    public async Task TC_R06_03_no_parameters_applies_defaults()
    {
        var result = await Search("");

        Assert.Equal(20, result.GetProperty("items").GetArrayLength());
        Assert.Equal(1, result.GetProperty("page").GetInt32());
        Assert.Equal(20, result.GetProperty("pageSize").GetInt32());
        Assert.Equal(29, result.GetProperty("totalCount").GetInt32());
        Assert.Equal(2, result.GetProperty("totalPages").GetInt32());

        var second = await Search("?page=2");
        Assert.Equal(9, second.GetProperty("items").GetArrayLength());
        Assert.Equal([B, A, C], Numbers(second).TakeLast(3));
    }

    [Fact]
    [Trait("Criterion", "TC-R06-04")]
    public async Task TC_R06_04_query_and_status_combine_and_scheduled_is_Active()
    {
        var result = await Search("?query=ruiz&status=Active");

        Assert.Equal([D, A], Numbers(result));
    }

    [Fact]
    [Trait("Criterion", "TC-R06-05")]
    public async Task TC_R06_05_status_filter_follows_today_without_writes()
    {
        var movements = _api.WithDb(db => db.PremiumMovements.Count());

        var expired = await Search("?status=Expired");
        _api.SetToday(new DateOnly(2026, 10, 1));
        var cancelled = await Search("?status=Cancelled");

        Assert.Equal([C], Numbers(expired));
        Assert.Equal([D, B], Numbers(cancelled));
        Assert.All(cancelled.GetProperty("items").EnumerateArray(), i => Assert.Equal("Cancelled", i.Str("status")));
        Assert.Equal(movements, _api.WithDb(db => db.PremiumMovements.Count()));
    }

    [Fact]
    [Trait("Criterion", "TC-R06-06")]
    public async Task TC_R06_06_newest_issue_first_then_policy_number_ascending()
    {
        using var api = new ApiFactory();
        var client = api.CreateAgentClient();
        var older = await api.IssuePolicyAsync(client, "Office", 100_000m, new DateOnly(2026, 4, 7), "Older");
        var tieFirst = await api.IssuePolicyAsync(client, "Office", 100_000m, new DateOnly(2026, 4, 8), "Tie one");
        var tieSecond = await api.IssuePolicyAsync(client, "Office", 100_000m, new DateOnly(2026, 4, 8), "Tie two");

        var response = await client.GetAsync("/api/policies");
        var result = await response.ReadJsonAsync();

        Assert.Equal([tieFirst, tieSecond, older], Numbers(result));
        Assert.True(string.CompareOrdinal(tieFirst, tieSecond) < 0);
    }

    [Fact]
    [Trait("Criterion", "TC-R06-07")]
    public async Task TC_R06_07_page_size_is_capped_at_100()
    {
        var result = await Search("?pageSize=500");

        Assert.Equal(100, result.GetProperty("pageSize").GetInt32());
        Assert.Equal(29, result.GetProperty("items").GetArrayLength());
        Assert.Equal(1, result.GetProperty("totalPages").GetInt32());
    }

    [Fact]
    [Trait("Criterion", "TC-R06-08")]
    public async Task TC_R06_08_page_beyond_the_end_is_empty()
    {
        var result = await Search("?page=9");

        Assert.Equal(0, result.GetProperty("items").GetArrayLength());
        Assert.Equal(9, result.GetProperty("page").GetInt32());
        Assert.Equal(29, result.GetProperty("totalCount").GetInt32());
        Assert.Equal(2, result.GetProperty("totalPages").GetInt32());
    }

    [Fact]
    [Trait("Criterion", "TC-R06-09")]
    public async Task TC_R06_09_invalid_page_and_page_size_are_reported_by_name()
    {
        var problem = await Invalid("?page=0&pageSize=abc");

        var errors = problem.GetProperty("errors");
        Assert.Equal(["page", "pageSize"], errors.EnumerateObject().Select(p => p.Name).OrderBy(n => n, StringComparer.Ordinal));
        Assert.Equal("page must be an integer of at least 1.", errors.GetProperty("page")[0].Str("message"));
        Assert.Equal("pageSize must be an integer of at least 1.", errors.GetProperty("pageSize")[0].Str("message"));
    }

    [Theory]
    [Trait("Criterion", "TC-R06-10")]
    [InlineData("?status=Open", "status")]
    [InlineData("?status=active", "status")]
    [InlineData("?pageSize=1.5", "pageSize")]
    public async Task TC_R06_10_invalid_status_is_reported(string queryString, string field)
    {
        var problem = await Invalid(queryString);

        Assert.True(problem.GetProperty("errors").TryGetProperty(field, out _), problem.ToString());
    }

    [Fact]
    [Trait("Criterion", "TC-R06-10")]
    public async Task TC_R06_10_query_longer_than_100_is_reported()
    {
        var problem = await Invalid("?query=" + new string('x', 101));

        Assert.True(problem.GetProperty("errors").TryGetProperty("query", out _), problem.ToString());
        await Search("?query=" + new string('x', 100));   // 100 is accepted
    }
}
