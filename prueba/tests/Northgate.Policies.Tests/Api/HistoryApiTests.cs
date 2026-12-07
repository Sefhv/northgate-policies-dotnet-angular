using System.Net;
using System.Text.Json.Nodes;
using Northgate.Policies.Tests.Support;

namespace Northgate.Policies.Tests.Api;

/// <summary>sbp-r05-history test cases TC-R05-01..08. Term 2026-04-07 → 2027-04-06 unless stated.</summary>
public class HistoryApiTests : IClassFixture<ApiFactory>
{
    private static readonly DateOnly Start = new(2026, 4, 7);
    private readonly ApiFactory _api;
    private readonly HttpClient _client;

    public HistoryApiTests(ApiFactory api)
    {
        _api = api;
        _api.SetToday(Start);
        _client = api.CreateAgentClient("agent-017");
    }

    private async Task Endorse(string number, decimal value, string effective, DateOnly today)
    {
        _api.SetToday(today);
        var response = await _client.EndorseAsync(number, value, effective);
        Assert.True(response.StatusCode == HttpStatusCode.Created, await response.Content.ReadAsStringAsync());
    }

    private async Task Cancel(string number, string effective, DateOnly today)
    {
        _api.SetToday(today);
        var response = await _client.CancelAsync(number, effective);
        Assert.True(response.StatusCode == HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
    }

    [Fact]
    [Trait("Criterion", "TC-R05-01")]
    public async Task TC_R05_01_premium_in_force_is_the_sum_of_movements_1167_12()
    {
        var number = await _api.IssuePolicyAsync(_client, "Workshop", 266_666.67m, Start);
        await Endorse(number, 400_000.00m, "2026-12-28", new DateOnly(2026, 12, 28));
        await Cancel(number, "2027-02-26", new DateOnly(2027, 2, 26));

        var policy = await _client.GetPolicyAsync(number);

        Assert.Equal([1200.00m, 164.38m, -197.26m], policy.GetProperty("movements").EnumerateArray().Select(m => m.Dec("amount")));
        Assert.Equal(["Issue", "Endorsement", "Cancellation"], policy.GetProperty("movements").EnumerateArray().Select(m => m.Str("type")));
        Assert.Equal(1167.12m, policy.Dec("premiumInForce"));
    }

    [Fact]
    [Trait("Criterion", "TC-R05-02")]
    public async Task TC_R05_02_scheduled_cancellation_shows_Active_with_indicator_and_601_64()
    {
        var number = await _api.IssuePolicyAsync(_client, "Workshop", 266_666.67m, Start);
        await Cancel(number, "2026-10-07", new DateOnly(2026, 10, 1));

        var policy = await _client.GetPolicyAsync(number);

        Assert.Equal("Active", policy.Str("status"));
        Assert.True(policy.GetProperty("cancellationScheduled").GetBoolean());
        Assert.Equal("2026-10-07", policy.Str("cancellationEffectiveDate"));
        Assert.Equal(-598.36m, policy.GetProperty("movements")[1].Dec("amount"));
        Assert.Equal(601.64m, policy.Dec("premiumInForce"));
    }

    [Fact]
    [Trait("Criterion", "TC-R05-03")]
    public async Task TC_R05_03_versions_are_ascending_and_the_header_uses_the_latest()
    {
        var number = await _api.IssuePolicyAsync(_client, "Workshop", 200_000.00m, Start);
        await Endorse(number, 220_000.00m, "2026-06-01", new DateOnly(2026, 6, 1));
        await Endorse(number, 240_000.00m, "2026-08-01", new DateOnly(2026, 7, 15));

        var policy = await _client.GetPolicyAsync(number);

        var versions = policy.GetProperty("versions").EnumerateArray().ToList();
        Assert.Equal([1, 2, 3], versions.Select(v => v.GetProperty("versionNumber").GetInt32()));
        Assert.Equal(versions[2].Dec("insuredValue"), policy.Dec("insuredValue"));
        Assert.Equal(versions[2].Dec("annualPremium"), policy.Dec("annualPremium"));
        Assert.Equal(240_000.00m, policy.Dec("insuredValue"));
        Assert.Equal(1080.00m, policy.Dec("annualPremium"));
    }

    [Fact]
    [Trait("Criterion", "TC-R05-04")]
    public async Task TC_R05_04_movements_with_identical_timestamps_keep_creation_order()
    {
        var number = await _api.IssuePolicyAsync(_client, "Office", 100_000.00m, Start);
        await Endorse(number, 200_000.00m, "2026-04-07", Start);
        await Endorse(number, 300_000.00m, "2026-04-07", Start);

        var movements = (await _client.GetPolicyAsync(number)).GetProperty("movements").EnumerateArray().ToList();

        Assert.Single(movements.Select(m => m.Str("createdAtUtc")).Distinct());
        Assert.Equal(["Issue", "Endorsement", "Endorsement"], movements.Select(m => m.Str("type")));
        Assert.Equal([150.00m, 90.00m, 120.00m], movements.Select(m => m.Dec("amount")));
    }

    [Fact]
    [Trait("Criterion", "TC-R05-05")]
    public async Task TC_R05_05_unknown_policy_is_POLICY_NOT_FOUND_with_trace_id()
    {
        var response = await _client.GetAsync("/api/policies/NGC-2026-999999");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType!.MediaType);
        var problem = await response.ReadJsonAsync();
        Assert.Equal("POLICY_NOT_FOUND", problem.ErrorCode());
        Assert.Equal(response.Headers.GetValues("X-Correlation-Id").Single(), problem.Str("traceId"));
    }

    [Fact]
    [Trait("Criterion", "TC-R05-06")]
    public async Task TC_R05_06_status_turns_Expired_after_term_end_without_writes()
    {
        var number = await _api.IssuePolicyAsync(_client, "Office", 100_000.00m, Start);
        var stored = _api.Snapshot(number);

        _api.SetToday(new DateOnly(2027, 4, 6));
        var lastDay = await _client.GetPolicyAsync(number);
        _api.SetToday(new DateOnly(2027, 4, 7));
        var dayAfter = await _client.GetPolicyAsync(number);

        Assert.Equal("Active", lastDay.Str("status"));
        Assert.Equal("Expired", dayAfter.Str("status"));
        Assert.False(dayAfter.GetProperty("cancellationScheduled").GetBoolean());
        Assert.Equal(System.Text.Json.JsonValueKind.Null, dayAfter.GetProperty("cancellationEffectiveDate").ValueKind);
        Assert.Equal(stored, _api.Snapshot(number));
    }

    [Fact]
    [Trait("Criterion", "TC-R05-07")]
    public async Task TC_R05_07_reading_twice_returns_identical_bodies()
    {
        var number = await _api.IssuePolicyAsync(_client, "Workshop", 200_000.00m, Start);
        await Endorse(number, 300_000.00m, "2026-06-01", new DateOnly(2026, 6, 1));
        var stored = _api.Snapshot(number);

        var first = await (await _client.GetAsync($"/api/policies/{number}")).Content.ReadAsStringAsync();
        var second = await (await _client.GetAsync($"/api/policies/{number}")).Content.ReadAsStringAsync();

        Assert.Equal(first, second);
        Assert.Equal(stored, _api.Snapshot(number));
    }

    [Fact]
    [Trait("Criterion", "TC-R05-08")]
    public async Task TC_R05_08_body_equals_the_R05_API_example()
    {
        using var issuer = _api.CreateAgentClient("agent-017");
        issuer.DefaultRequestHeaders.Add("X-Correlation-Id", "3f1c9a2e-0b7d-4e55-9a41-6d2b8c0e7f13");
        using var endorser = _api.CreateAgentClient("agent-021");
        endorser.DefaultRequestHeaders.Add("X-Correlation-Id", "endorse-20261220-01");
        using var canceller = _api.CreateAgentClient("agent-017");
        canceller.DefaultRequestHeaders.Add("X-Correlation-Id", "a7e4d0c2-91b8-4f36-8c5e-2b0d6f9a1c47");

        _api.SetToday(new DateOnly(2026, 4, 1));
        var quote = await issuer.CreateQuoteAsync("Workshop", 200_000.00m, "2026-04-07", "Taller Ruiz SL");
        var number = (await issuer.IssueOkAsync(quote.Str("id"))).Str("policyNumber");

        _api.Clock.SetUtcNow(new DateTimeOffset(2026, 12, 20, 10, 30, 0, TimeSpan.Zero));
        Assert.Equal(HttpStatusCode.Created, (await endorser.EndorseAsync(number, 400_000.00m, "2026-12-28", "New machinery added")).StatusCode);
        _api.Clock.SetUtcNow(new DateTimeOffset(2027, 2, 20, 15, 45, 0, TimeSpan.Zero));
        Assert.Equal(HttpStatusCode.OK, (await canceller.CancelAsync(number, "2027-02-26", "Business closing")).StatusCode);
        _api.SetToday(new DateOnly(2027, 3, 1));

        var actual = await (await _client.GetAsync($"/api/policies/{number}")).Content.ReadAsStringAsync();

        var expected = """
        {
          "policyNumber": "{number}", "businessName": "Taller Ruiz SL", "businessType": "Workshop",
          "termStart": "2026-04-07", "termEnd": "2027-04-06",
          "status": "Cancelled", "cancellationScheduled": false, "cancellationEffectiveDate": "2027-02-26",
          "insuredValue": 400000.00, "annualPremium": 1800.00, "premiumInForce": 949.32,
          "versions": [
            { "versionNumber": 1, "effectiveDate": "2026-04-07", "insuredValue": 200000.00, "annualPremium": 900.00,
              "createdAtUtc": "2026-04-01T09:00:00Z", "agentId": "agent-017", "correlationId": "3f1c9a2e-0b7d-4e55-9a41-6d2b8c0e7f13" },
            { "versionNumber": 2, "effectiveDate": "2026-12-28", "insuredValue": 400000.00, "annualPremium": 1800.00,
              "createdAtUtc": "2026-12-20T10:30:00Z", "agentId": "agent-021", "correlationId": "endorse-20261220-01" }
          ],
          "movements": [
            { "type": "Issue", "effectiveDate": "2026-04-07", "amount": 900.00, "agentId": "agent-017",
              "createdAtUtc": "2026-04-01T09:00:00Z", "reason": "Policy issued from quote {quoteId}",
              "correlationId": "3f1c9a2e-0b7d-4e55-9a41-6d2b8c0e7f13" },
            { "type": "Endorsement", "effectiveDate": "2026-12-28", "amount": 246.58, "agentId": "agent-021",
              "createdAtUtc": "2026-12-20T10:30:00Z", "reason": "New machinery added", "correlationId": "endorse-20261220-01" },
            { "type": "Cancellation", "effectiveDate": "2027-02-26", "amount": -197.26, "agentId": "agent-017",
              "createdAtUtc": "2027-02-20T15:45:00Z", "reason": "Business closing", "correlationId": "a7e4d0c2-91b8-4f36-8c5e-2b0d6f9a1c47" }
          ]
        }
        """.Replace("{number}", number).Replace("{quoteId}", quote.Str("id"));

        Assert.Equal(PolicyHelpers.Canonical(JsonNode.Parse(expected)), PolicyHelpers.Canonical(JsonNode.Parse(actual)));
    }
}
