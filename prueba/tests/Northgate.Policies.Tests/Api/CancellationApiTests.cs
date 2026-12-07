using System.Net;
using System.Text.Json;
using Northgate.Policies.Tests.Support;

namespace Northgate.Policies.Tests.Api;

/// <summary>
/// sbp-r04-cancellation test cases T1..T14. Fixture: Workshop 266,666.67 (1,200.00), Term 2026-04-07 → 2027-04-06;
/// today 2026-10-07 unless stated.
/// </summary>
public class CancellationApiTests : IClassFixture<ApiFactory>
{
    private static readonly DateOnly Start = new(2026, 4, 7);
    private static readonly DateOnly Today = new(2026, 10, 7);
    private readonly ApiFactory _api;
    private readonly HttpClient _client;

    public CancellationApiTests(ApiFactory api)
    {
        _api = api;
        _api.SetToday(Today);
        _client = api.CreateAgentClient("agent-01");
    }

    private async Task<string> Policy(DateOnly? start = null, DateOnly? today = null)
    {
        var number = await _api.IssuePolicyAsync(_client, "Workshop", 266_666.67m, start ?? Start);
        _api.SetToday(today ?? Today);
        return number;
    }

    private async Task<JsonElement> Ok(HttpResponseMessage response)
    {
        var json = await response.ReadJsonAsync();
        Assert.True(response.StatusCode == HttpStatusCode.OK, json.ToString());
        return json;
    }

    private async Task<JsonElement> Rejected(HttpResponseMessage response, HttpStatusCode status, string code, string number,
        (int, int, DateOnly?, decimal) before)
    {
        var problem = await response.ReadJsonAsync();
        Assert.True(status == response.StatusCode, problem.ToString());
        Assert.Equal(code, problem.ErrorCode());
        Assert.Equal(before, _api.Snapshot(number));
        return problem;
    }

    [Fact]
    [Trait("Criterion", "R04-T1")]
    public async Task T1_immediate_cancellation_refunds_598_36_and_is_Cancelled()
    {
        var number = await Policy();

        var response = await _client.CancelAsync(number, "2026-10-07");
        var raw = await response.Content.ReadAsStringAsync();
        var body = JsonDocument.Parse(raw).RootElement;

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(number, body.Str("policyNumber"));
        Assert.Equal("Cancelled", body.Str("status"));
        Assert.Equal("2026-10-07", body.Str("cancellationEffectiveDate"));
        Assert.False(body.GetProperty("cancellationScheduled").GetBoolean());
        var movement = body.GetProperty("movement");
        Assert.Equal("Cancellation", movement.Str("type"));
        Assert.Equal("2026-10-07", movement.Str("effectiveDate"));
        Assert.Equal(-598.36m, movement.Dec("amount"));
        Assert.Equal("Business closed", movement.Str("reason"));
        Assert.Equal("agent-01", movement.Str("agentId"));
        Assert.Equal("2026-10-07T09:00:00Z", movement.Str("createdAtUtc"));
        Assert.Equal(response.Headers.GetValues("X-Correlation-Id").Single(), movement.Str("correlationId"));
        Assert.Equal(601.64m, body.Dec("premiumInForce"));
        Assert.Contains("\"amount\":-598.36", raw);
        Assert.Contains("\"premiumInForce\":601.64", raw);
        Assert.Equal(new DateOnly(2026, 10, 7), _api.Snapshot(number).Cancellation);
    }

    [Fact]
    [Trait("Criterion", "R04-T2")]
    public async Task T2_leap_term_half_way_refunds_600_00()
    {
        var number = await Policy(new DateOnly(2027, 4, 7), new DateOnly(2027, 10, 7));

        var body = await Ok(await _client.CancelAsync(number, "2027-10-07"));

        Assert.Equal(-600.00m, body.GetProperty("movement").Dec("amount"));
    }

    [Fact]
    [Trait("Criterion", "R04-T3")]
    public async Task T3_cancellation_on_term_start_refunds_everything()
    {
        var number = await Policy(new DateOnly(2027, 4, 7), new DateOnly(2027, 4, 7));

        var response = await _client.CancelAsync(number, "2027-04-07");
        var raw = await response.Content.ReadAsStringAsync();
        var body = JsonDocument.Parse(raw).RootElement;

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(-1200.00m, body.GetProperty("movement").Dec("amount"));
        Assert.Equal(0.00m, body.Dec("premiumInForce"));
        Assert.Contains("\"premiumInForce\":0.00", raw);
    }

    [Fact]
    [Trait("Criterion", "R04-T4")]
    public async Task T4_scheduled_cancellation_refunds_575_34_and_stays_Active()
    {
        var number = await Policy();

        var body = await Ok(await _client.CancelAsync(number, "2026-10-14", "Customer request"));

        Assert.Equal("Active", body.Str("status"));
        Assert.True(body.GetProperty("cancellationScheduled").GetBoolean());
        Assert.Equal("2026-10-14", body.Str("cancellationEffectiveDate"));
        Assert.Equal(-575.34m, body.GetProperty("movement").Dec("amount"));
        Assert.Equal("2026-10-14", body.GetProperty("movement").Str("effectiveDate"));
        Assert.Equal("2026-10-07T09:00:00Z", body.GetProperty("movement").Str("createdAtUtc"));
        Assert.Equal(624.66m, body.Dec("premiumInForce"));
    }

    [Fact]
    [Trait("Criterion", "R04-T5")]
    public async Task T5_scheduled_cancellation_takes_effect_without_any_write()
    {
        var number = await Policy();
        await Ok(await _client.CancelAsync(number, "2026-10-14"));

        _api.SetToday(new DateOnly(2026, 10, 13));
        var before = await _client.GetPolicyAsync(number);
        _api.SetToday(new DateOnly(2026, 10, 14));
        var after = await _client.GetPolicyAsync(number);

        Assert.Equal("Active", before.Str("status"));
        Assert.True(before.GetProperty("cancellationScheduled").GetBoolean());
        Assert.Equal("Cancelled", after.Str("status"));
        Assert.False(after.GetProperty("cancellationScheduled").GetBoolean());
        Assert.Equal(2, after.GetProperty("movements").GetArrayLength());
    }

    [Fact]
    [Trait("Criterion", "R04-T6")]
    public async Task T6_endorsement_while_scheduled_is_CANCELLATION_SCHEDULED()
    {
        var number = await Policy();
        await Ok(await _client.CancelAsync(number, "2026-10-14"));
        _api.SetToday(new DateOnly(2026, 10, 8));
        var before = _api.Snapshot(number);

        var response = await _client.EndorseAsync(number, 400_000.00m, "2026-10-08");

        await Rejected(response, HttpStatusCode.Conflict, "CANCELLATION_SCHEDULED", number, before);
    }

    [Fact]
    [Trait("Criterion", "R04-T7")]
    public async Task T7_second_cancellation_while_scheduled_is_CANCELLATION_SCHEDULED()
    {
        var number = await Policy();
        await Ok(await _client.CancelAsync(number, "2026-10-14"));
        _api.SetToday(new DateOnly(2026, 10, 8));
        var before = _api.Snapshot(number);

        var response = await _client.CancelAsync(number, "2026-10-08");

        await Rejected(response, HttpStatusCode.Conflict, "CANCELLATION_SCHEDULED", number, before);
        Assert.Equal(2, before.Item2);   // Issue + one Cancellation
    }

    [Fact]
    [Trait("Criterion", "R04-T8")]
    public async Task T8_second_cancellation_after_immediate_is_POLICY_NOT_ACTIVE()
    {
        var number = await Policy();
        await Ok(await _client.CancelAsync(number, "2026-10-07"));
        var before = _api.Snapshot(number);

        var response = await _client.CancelAsync(number, "2026-10-07");

        await Rejected(response, HttpStatusCode.Conflict, "POLICY_NOT_ACTIVE", number, before);
    }

    [Fact]
    [Trait("Criterion", "R04-T9")]
    public async Task T9_effective_date_in_the_past_is_rejected()
    {
        var number = await Policy();
        var before = _api.Snapshot(number);

        var response = await _client.CancelAsync(number, "2026-10-06");

        await Rejected(response, HttpStatusCode.UnprocessableEntity, "EFFECTIVE_DATE_IN_PAST", number, before);
    }

    [Fact]
    [Trait("Criterion", "R04-T10")]
    public async Task T10_effective_date_after_term_end_is_rejected()
    {
        var number = await Policy();
        var before = _api.Snapshot(number);

        var response = await _client.CancelAsync(number, "2027-04-07");

        await Rejected(response, HttpStatusCode.UnprocessableEntity, "EFFECTIVE_DATE_OUT_OF_TERM", number, before);
    }

    [Fact]
    [Trait("Criterion", "R04-T11")]
    public async Task T11_effective_date_before_latest_version_is_rejected()
    {
        var number = await Policy();
        Assert.Equal(HttpStatusCode.Created, (await _client.EndorseAsync(number, 300_000.00m, "2026-11-01")).StatusCode);
        var before = _api.Snapshot(number);

        var response = await _client.CancelAsync(number, "2026-10-20");

        await Rejected(response, HttpStatusCode.UnprocessableEntity, "EFFECTIVE_DATE_BEFORE_LATEST_VERSION", number, before);
    }

    [Fact]
    [Trait("Criterion", "R04-T12")]
    public async Task T12_blank_reason_is_VALIDATION_FAILED_on_reason()
    {
        var number = await Policy();
        var before = _api.Snapshot(number);

        var response = await _client.CancelAsync(number, "2026-10-07", "   ");

        var problem = await Rejected(response, HttpStatusCode.BadRequest, "VALIDATION_FAILED", number, before);
        Assert.True(problem.GetProperty("errors").TryGetProperty("reason", out _));
    }

    [Fact]
    [Trait("Criterion", "R04-T13")]
    public async Task T13_unknown_policy_is_POLICY_NOT_FOUND()
    {
        var response = await _client.CancelAsync("NGC-2026-999999", "2026-10-07");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal("POLICY_NOT_FOUND", (await response.ReadJsonAsync()).ErrorCode());
    }

    [Fact]
    [Trait("Criterion", "R04-T14")]
    public async Task T14_expired_policy_is_POLICY_NOT_ACTIVE()
    {
        var number = await Policy(today: new DateOnly(2027, 4, 7));
        var before = _api.Snapshot(number);

        var response = await _client.CancelAsync(number, "2027-04-07");

        await Rejected(response, HttpStatusCode.Conflict, "POLICY_NOT_ACTIVE", number, before);
    }

    [Fact]
    [Trait("Criterion", "R04-CANCEL-5")]
    public async Task R04_CANCEL_5_missing_effective_date_and_reason_are_reported_together()
    {
        var number = await Policy();
        var before = _api.Snapshot(number);

        var response = await _client.CancelAsync(number, null, null);

        var problem = await Rejected(response, HttpStatusCode.BadRequest, "VALIDATION_FAILED", number, before);
        Assert.True(problem.GetProperty("errors").TryGetProperty("effectiveDate", out _));
        Assert.True(problem.GetProperty("errors").TryGetProperty("reason", out _));
    }

    [Fact]
    [Trait("Criterion", "R04-CANCEL-5")]
    public async Task R04_CANCEL_5_malformed_effective_date_is_VALIDATION_FAILED()
    {
        var number = await Policy();

        var response = await _client.CancelAsync(number, "07/10/2026");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var problem = await response.ReadJsonAsync();
        Assert.Equal("VALIDATION_FAILED", problem.ErrorCode());
        Assert.True(problem.GetProperty("errors").TryGetProperty("effectiveDate", out _), problem.ToString());
    }
}
