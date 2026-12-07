using System.Net;
using Northgate.Policies.Tests.Support;

namespace Northgate.Policies.Tests.Api;

/// <summary>sbp-r03-endorsement test cases 1..14. Term 2026-04-07 → 2027-04-06 (365 days); today 2026-12-28 unless stated.</summary>
public class EndorsementApiTests : IClassFixture<ApiFactory>
{
    private static readonly DateOnly Start = new(2026, 4, 7);
    private static readonly DateOnly Today = new(2026, 12, 28);
    private readonly ApiFactory _api;
    private readonly HttpClient _client;

    public EndorsementApiTests(ApiFactory api)
    {
        _api = api;
        _api.SetToday(Today);
        _client = api.CreateAgentClient("agent-007");
    }

    /// <summary>Issues a policy starting 2026-04-07, then sets today.</summary>
    private async Task<string> Policy(string type = "Workshop", decimal value = 266_666.67m, DateOnly? today = null)
    {
        var number = await _api.IssuePolicyAsync(_client, type, value, Start);
        _api.SetToday(today ?? Today);
        return number;
    }

    private async Task<System.Text.Json.JsonElement> AssertRejected(HttpResponseMessage response, HttpStatusCode status, string code,
        string number, (int, int, DateOnly?, decimal) before)
    {
        var problem = await response.ReadJsonAsync();
        Assert.True(status == response.StatusCode, problem.ToString());
        Assert.Equal(code, problem.ErrorCode());
        Assert.Equal(before, _api.Snapshot(number));
        return problem;
    }

    [Fact]
    [Trait("Criterion", "R03-T1")]
    public async Task T1_increase_creates_version_2_and_additional_premium_164_38()
    {
        var number = await Policy();

        var response = await _client.EndorseAsync(number, 400_000.00m, "2026-12-28");
        var raw = await response.Content.ReadAsStringAsync();
        var body = System.Text.Json.JsonDocument.Parse(raw).RootElement;

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.Equal($"/api/policies/{number}", response.Headers.Location!.OriginalString);
        var correlationId = response.Headers.GetValues("X-Correlation-Id").Single();

        var version = body.GetProperty("version");
        Assert.Equal(2, version.GetProperty("versionNumber").GetInt32());
        Assert.Equal(400_000.00m, version.Dec("insuredValue"));
        Assert.Equal(1800.00m, version.Dec("annualPremium"));
        Assert.Equal("2026-12-28", version.Str("effectiveDate"));
        Assert.Equal("2026-12-28T09:00:00Z", version.Str("createdAtUtc"));
        Assert.Equal("agent-007", version.Str("agentId"));
        Assert.Equal(correlationId, version.Str("correlationId"));

        var movement = body.GetProperty("movement");
        Assert.Equal("Endorsement", movement.Str("type"));
        Assert.Equal("2026-12-28", movement.Str("effectiveDate"));
        Assert.Equal(164.38m, movement.Dec("amount"));
        Assert.Equal("Customer added new equipment", movement.Str("reason"));
        Assert.Equal("agent-007", movement.Str("agentId"));
        Assert.Equal("2026-12-28T09:00:00Z", movement.Str("createdAtUtc"));
        Assert.Equal(correlationId, movement.Str("correlationId"));
        Assert.Equal(1364.38m, body.Dec("premiumInForce"));
        Assert.Contains("\"annualPremium\":1800.00", raw);
        Assert.Contains("\"amount\":164.38", raw);

        var policy = await _client.GetPolicyAsync(number);
        Assert.Equal(1800.00m, policy.Dec("annualPremium"));
        Assert.Equal(1200.00m, policy.GetProperty("versions")[0].Dec("annualPremium"));   // version 1 unchanged
    }

    [Fact]
    [Trait("Criterion", "R03-T2")]
    public async Task T2_decrease_records_return_premium_minus_164_38()
    {
        var number = await Policy(value: 400_000.00m);

        var response = await _client.EndorseAsync(number, 266_666.67m, "2026-12-28");
        var raw = await response.Content.ReadAsStringAsync();
        var body = System.Text.Json.JsonDocument.Parse(raw).RootElement;

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.Equal(2, body.GetProperty("version").GetProperty("versionNumber").GetInt32());
        Assert.Equal(1200.00m, body.GetProperty("version").Dec("annualPremium"));
        Assert.Equal(-164.38m, body.GetProperty("movement").Dec("amount"));
        Assert.Contains("\"amount\":-164.38", raw);
        Assert.Equal(1635.62m, body.Dec("premiumInForce"));
    }

    [Fact]
    [Trait("Criterion", "R03-T3")]
    public async Task T3_unchanged_premium_still_records_a_zero_movement_and_a_new_version()
    {
        var number = await Policy("Office", 100_000.00m);

        var response = await _client.EndorseAsync(number, 110_000.00m, "2026-12-28");
        var raw = await response.Content.ReadAsStringAsync();
        var body = System.Text.Json.JsonDocument.Parse(raw).RootElement;

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.Equal(150.00m, body.GetProperty("version").Dec("annualPremium"));
        Assert.Equal(0.00m, body.GetProperty("movement").Dec("amount"));
        Assert.Contains("\"amount\":0.00", raw);
        Assert.Equal((2, 2, null, 150.00m), _api.Snapshot(number));
    }

    [Fact]
    [Trait("Criterion", "R03-T4")]
    public async Task T4_effective_on_term_start_charges_the_full_difference_450_00()
    {
        var number = await Policy(value: 400_000.00m, today: Start);

        var response = await _client.EndorseAsync(number, 500_000.00m, "2026-04-07");
        var body = await response.ReadJsonAsync();

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.Equal(2250.00m, body.GetProperty("version").Dec("annualPremium"));
        Assert.Equal(450.00m, body.GetProperty("movement").Dec("amount"));
    }

    [Fact]
    [Trait("Criterion", "R03-T5")]
    public async Task T5_effective_on_term_end_charges_one_day_1_64()
    {
        var number = await Policy(today: new DateOnly(2027, 4, 6));

        var response = await _client.EndorseAsync(number, 400_000.00m, "2027-04-06");
        var body = await response.ReadJsonAsync();

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.Equal(1.64m, body.GetProperty("movement").Dec("amount"));
    }

    [Fact]
    [Trait("Criterion", "R03-T6")]
    public async Task T6_effective_date_in_the_past_is_rejected()
    {
        var number = await Policy();
        var before = _api.Snapshot(number);

        var response = await _client.EndorseAsync(number, 400_000.00m, "2026-12-27");

        await AssertRejected(response, HttpStatusCode.UnprocessableEntity, "EFFECTIVE_DATE_IN_PAST", number, before);
    }

    [Fact]
    [Trait("Criterion", "R03-T7")]
    public async Task T7_effective_date_after_term_end_is_rejected()
    {
        var number = await Policy();
        var before = _api.Snapshot(number);

        var response = await _client.EndorseAsync(number, 400_000.00m, "2027-04-07");

        await AssertRejected(response, HttpStatusCode.UnprocessableEntity, "EFFECTIVE_DATE_OUT_OF_TERM", number, before);
    }

    [Fact]
    [Trait("Criterion", "R03-T8")]
    public async Task T8_effective_date_before_latest_version_is_rejected()
    {
        var number = await Policy();
        Assert.Equal(HttpStatusCode.Created, (await _client.EndorseAsync(number, 300_000.00m, "2027-01-10")).StatusCode);
        var before = _api.Snapshot(number);

        var response = await _client.EndorseAsync(number, 400_000.00m, "2027-01-05");

        await AssertRejected(response, HttpStatusCode.UnprocessableEntity, "EFFECTIVE_DATE_BEFORE_LATEST_VERSION", number, before);
    }

    [Fact]
    [Trait("Criterion", "R03-T9")]
    public async Task T9_cancelled_policy_is_POLICY_NOT_ACTIVE()
    {
        var number = await Policy();
        Assert.Equal(HttpStatusCode.OK, (await _client.CancelAsync(number, "2026-12-28")).StatusCode);
        var before = _api.Snapshot(number);

        var response = await _client.EndorseAsync(number, 400_000.00m, "2026-12-28");

        await AssertRejected(response, HttpStatusCode.Conflict, "POLICY_NOT_ACTIVE", number, before);
    }

    [Fact]
    [Trait("Criterion", "R03-T10")]
    public async Task T10_scheduled_cancellation_is_CANCELLATION_SCHEDULED()
    {
        var number = await Policy();
        Assert.Equal(HttpStatusCode.OK, (await _client.CancelAsync(number, "2027-01-15")).StatusCode);
        var before = _api.Snapshot(number);

        var response = await _client.EndorseAsync(number, 400_000.00m, "2026-12-28");

        await AssertRejected(response, HttpStatusCode.Conflict, "CANCELLATION_SCHEDULED", number, before);
    }

    [Fact]
    [Trait("Criterion", "R03-T11")]
    public async Task T11_insured_value_below_minimum_is_INSURED_VALUE_OUT_OF_RANGE()
    {
        var number = await Policy();
        var before = _api.Snapshot(number);

        var response = await _client.EndorseAsync(number, 9_999.99m, "2026-12-28");

        await AssertRejected(response, HttpStatusCode.UnprocessableEntity, "INSURED_VALUE_OUT_OF_RANGE", number, before);
    }

    [Fact]
    [Trait("Criterion", "R03-T12")]
    public async Task T12_blank_reason_is_VALIDATION_FAILED_on_reason()
    {
        var number = await Policy();
        var before = _api.Snapshot(number);

        var response = await _client.EndorseAsync(number, 400_000.00m, "2026-12-28", "   ");

        var problem = await AssertRejected(response, HttpStatusCode.BadRequest, "VALIDATION_FAILED", number, before);
        Assert.Equal("VALIDATION_FAILED", problem.GetProperty("errors").GetProperty("reason")[0].ErrorCode());
    }

    [Fact]
    [Trait("Criterion", "R03-T13")]
    public async Task T13_unknown_policy_wins_over_an_invalid_body()
    {
        var response = await _client.EndorseAsync("NGC-2026-999999", null, null, "");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal("POLICY_NOT_FOUND", (await response.ReadJsonAsync()).ErrorCode());
    }

    [Fact]
    [Trait("Criterion", "R03-T14")]
    public async Task T14_policy_state_is_checked_before_dates()
    {
        var number = await Policy();
        Assert.Equal(HttpStatusCode.OK, (await _client.CancelAsync(number, "2026-12-28")).StatusCode);
        var before = _api.Snapshot(number);

        var response = await _client.EndorseAsync(number, 400_000.00m, "2026-12-01");

        await AssertRejected(response, HttpStatusCode.Conflict, "POLICY_NOT_ACTIVE", number, before);
    }

    [Fact]
    [Trait("Criterion", "R03-ENDORSE-8")]
    public async Task R03_ENDORSE_8_missing_fields_are_reported_together()
    {
        var number = await Policy();
        var before = _api.Snapshot(number);

        var response = await _client.EndorseAsync(number, 400_000.123m, null, null);

        var problem = await AssertRejected(response, HttpStatusCode.BadRequest, "VALIDATION_FAILED", number, before);
        var errors = problem.GetProperty("errors");
        Assert.True(errors.TryGetProperty("insuredValue", out _));
        Assert.True(errors.TryGetProperty("effectiveDate", out _));
        Assert.True(errors.TryGetProperty("reason", out _));
    }

    [Fact]
    [Trait("Criterion", "R03-ENDORSE-8")]
    public async Task R03_ENDORSE_8_agent_id_is_checked_before_the_policy()
    {
        using var anonymous = _api.CreateClient();

        var response = await anonymous.EndorseAsync("NGC-2026-999999", 400_000m, "2026-12-28");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("AGENT_ID_REQUIRED", (await response.ReadJsonAsync()).ErrorCode());
    }
}
