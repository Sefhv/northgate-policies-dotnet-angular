using System.Net;
using System.Net.Http.Json;
using System.Text;
using Microsoft.Extensions.Configuration;
using Northgate.Policies.Api.Domain;
using Northgate.Policies.Api.Features.Quotes;
using Northgate.Policies.Tests.Support;

namespace Northgate.Policies.Tests.Api;

/// <summary>sbp-r07-quote-review test cases TC-R07-01..13. Quotes created 2026-04-07 (expire 2026-05-07).</summary>
public class QuoteReviewApiTests : IClassFixture<ApiFactory>
{
    private readonly ApiFactory _api;
    private readonly HttpClient _client;

    public QuoteReviewApiTests(ApiFactory api)
    {
        _api = api;
        _api.SetToday(new DateOnly(2026, 4, 7));
        _client = api.CreateAgentClient("agent-017");
    }

    private Task<HttpResponseMessage> Approve(string id, object? body = null) =>
        body is null ? _client.PostAsync($"/api/quotes/{id}/approve", null) : _client.PostAsJsonAsync($"/api/quotes/{id}/approve", body);

    [Theory]
    [Trait("Criterion", "R07-RULE-3")]
    [InlineData("TC-R07-01", "Office", 1_000_000)]
    [InlineData("TC-R07-03", "Restaurant", 250_000)]
    public async Task Equal_to_threshold_is_not_reviewed(string _, string type, decimal value)
    {
        var quote = await _client.CreateQuoteAsync(type, value);

        Assert.Equal("Approved", quote.Str("status"));
        Assert.False(quote.GetProperty("requiresReview").GetBoolean());
        Assert.Equal(0, quote.GetProperty("reviewReasons").GetArrayLength());
    }

    [Theory]
    [Trait("Criterion", "R07-RULE-2")]
    [InlineData("TC-R07-02", "Office", 1_000_000.01, "GENERAL_THRESHOLD_EXCEEDED", 1000000.00)]
    [InlineData("TC-R07-04", "Restaurant", 250_000.01, "HIGH_RISK_THRESHOLD_EXCEEDED", 250000.00)]
    public async Task One_condition_gives_one_reason(string _, string type, decimal value, string code, decimal threshold)
    {
        var quote = await _client.CreateQuoteAsync(type, value);

        Assert.Equal("PendingReview", quote.Str("status"));
        Assert.True(quote.GetProperty("requiresReview").GetBoolean());
        var reason = Assert.Single(quote.GetProperty("reviewReasons").EnumerateArray());
        Assert.Equal(code, reason.Str("code"));
        Assert.Equal(threshold, reason.Dec("threshold"));
        Assert.False(string.IsNullOrWhiteSpace(reason.Str("text")));
    }

    [Fact]
    [Trait("Criterion", "R07-RULE-4")]
    public async Task TC_R07_05_both_conditions_in_order_with_texts_and_snapshot()
    {
        var quote = await _client.CreateQuoteAsync("Workshop", 1_200_000m);

        var reasons = quote.GetProperty("reviewReasons").EnumerateArray().ToList();
        Assert.Equal(["GENERAL_THRESHOLD_EXCEEDED", "HIGH_RISK_THRESHOLD_EXCEEDED"], reasons.Select(r => r.Str("code")));
        Assert.Equal("Insured value 1,200,000.00 is above the general review threshold of 1,000,000.00.", reasons[0].Str("text"));
        Assert.Equal("Workshop is a high-risk business type and insured value 1,200,000.00 is above 250,000.00.", reasons[1].Str("text"));
        Assert.Equal(5940.00m, quote.Dec("annualPremium"));

        var snapshot = quote.GetProperty("reviewRuleSnapshot");
        Assert.Equal(1_000_000.00m, snapshot.Dec("generalThreshold"));
        Assert.Equal(250_000.00m, snapshot.Dec("highRiskThreshold"));
        Assert.Equal(["Restaurant", "Workshop"], snapshot.GetProperty("highRiskBusinessTypes").EnumerateArray().Select(e => e.GetString()));
    }

    [Fact]
    [Trait("Criterion", "R07-RULE-1")]
    public async Task TC_R07_06_empty_high_risk_set_applies_only_the_general_condition()
    {
        using var api = ApiFactory.With(new Dictionary<string, string> { ["ReviewRule:HighRiskBusinessTypes"] = "" });
        var client = api.CreateAgentClient();

        Assert.Equal("Approved", (await client.CreateQuoteAsync("Workshop", 900_000m)).Str("status"));
        Assert.Equal("PendingReview", (await client.CreateQuoteAsync("Office", 1_000_000.01m)).Str("status"));
        Assert.Equal(0, (await (await client.GetAsync("/api/review-rule")).ReadJsonAsync())
            .GetProperty("highRiskBusinessTypes").GetArrayLength());
    }

    [Fact]
    [Trait("Criterion", "R07-RULE-5")]
    public async Task TC_R07_07_config_change_after_restart_does_not_change_existing_quotes()
    {
        string id;
        string db;
        using (var before = ApiFactory.With(null))
        {
            db = before.DatabaseName;
            id = (await before.CreateAgentClient().CreateQuoteAsync("Office", 1_000_000.01m)).Str("id");

            using var after = ApiFactory.With(new Dictionary<string, string> { ["ReviewRule:GeneralThreshold"] = "2000000" }, db);
            var client = after.CreateAgentClient();
            var quote = await (await client.GetAsync($"/api/quotes/{id}")).ReadJsonAsync();

            Assert.Equal("PendingReview", quote.Str("status"));
            Assert.Equal(1_000_000.00m, quote.GetProperty("reviewRuleSnapshot").Dec("generalThreshold"));
            Assert.Equal(2_000_000.00m, (await (await client.GetAsync("/api/review-rule")).ReadJsonAsync()).Dec("generalThreshold"));
            Assert.Equal("Approved", (await client.CreateQuoteAsync("Office", 1_000_000.01m)).Str("status"));
        }
    }

    [Theory]
    [Trait("Criterion", "R07-RULE-6")]
    [InlineData("ReviewRule:HighRiskThreshold", "-1")]
    [InlineData("ReviewRule:GeneralThreshold", "a lot")]
    [InlineData("ReviewRule:HighRiskBusinessTypes:0", "Bakery")]
    public void TC_R07_08_invalid_configuration_fails_with_key_and_value(string key, string value)
    {
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { [key] = value }).Build();

        var error = Assert.Throws<InvalidOperationException>(() => ReviewRuleOptions.Load(config, BusinessTypeSeed.Codes));
        Assert.Contains(key, error.Message);
        Assert.Contains(value, error.Message);
    }

    [Fact]
    [Trait("Criterion", "R07-RULE-6")]
    public void TC_R07_08_invalid_configuration_stops_the_api_at_startup()
    {
        using var api = ApiFactory.With(new Dictionary<string, string> { ["ReviewRule:HighRiskThreshold"] = "-1" });
        Assert.Throws<InvalidOperationException>(() => api.CreateClient());
    }

    [Fact]
    [Trait("Criterion", "R07-RULE-7")]
    public void Missing_keys_take_defaults_and_json_empty_array_empties_the_set()
    {
        var defaults = ReviewRuleOptions.Load(new ConfigurationBuilder().Build(), BusinessTypeSeed.Codes);
        Assert.Equal(1_000_000m, defaults.GeneralThreshold);
        Assert.Equal(250_000m, defaults.HighRiskThreshold);
        Assert.Equal(["Restaurant", "Workshop"], defaults.HighRiskBusinessTypes);

        var json = """{ "ReviewRule": { "HighRiskBusinessTypes": [] } }""";
        var emptied = ReviewRuleOptions.Load(
            new ConfigurationBuilder().AddJsonStream(new MemoryStream(Encoding.UTF8.GetBytes(json))).Build(), BusinessTypeSeed.Codes);
        Assert.Empty(emptied.HighRiskBusinessTypes);
    }

    [Fact]
    [Trait("Criterion", "R07-APPROVE-1")]
    public async Task TC_R07_09_approve_on_the_expiry_date_records_who_when_and_note()
    {
        var id = (await _client.CreateQuoteAsync("Office", 1_000_000.01m)).Str("id");
        _api.SetToday(new DateOnly(2026, 5, 7));

        var request = new HttpRequestMessage(HttpMethod.Post, $"/api/quotes/{id}/approve") { Content = JsonContent.Create(new { note = " ok " }) };
        request.Headers.Add("X-Agent-Id", "agent-021");
        request.Headers.Add("X-Correlation-Id", "corr-approve-1");
        var response = await _api.CreateClient().SendAsync(request);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var quote = await response.ReadJsonAsync();
        Assert.Equal("Approved", quote.Str("status"));
        Assert.Equal("agent-021", quote.Str("approvedBy"));
        Assert.Equal("ok", quote.Str("approvalNote"));
        Assert.Equal(new DateTime(2026, 5, 7, 9, 0, 0, DateTimeKind.Utc), quote.GetProperty("approvedAtUtc").GetDateTime().ToUniversalTime());
        Assert.Equal("corr-approve-1", _api.WithDb(db => db.Quotes.Single(q => q.Id == Guid.Parse(id)).ApprovalCorrelationId));
        Assert.True(quote.GetProperty("requiresReview").GetBoolean());
    }

    [Fact]
    [Trait("Criterion", "R07-APPROVE-1")]
    public async Task Approve_with_empty_body_is_accepted()
    {
        var id = (await _client.CreateQuoteAsync("Restaurant", 300_000m)).Str("id");

        var response = await Approve(id);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(System.Text.Json.JsonValueKind.Null, (await response.ReadJsonAsync()).GetProperty("approvalNote").ValueKind);
    }

    [Fact]
    [Trait("Criterion", "R07-APPROVE-4")]
    public async Task TC_R07_10_approve_after_expiry_is_rejected_and_quote_unchanged()
    {
        var id = (await _client.CreateQuoteAsync("Office", 1_000_000.01m)).Str("id");
        _api.SetToday(new DateOnly(2026, 5, 8));

        var response = await Approve(id, new { note = "late" });

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal("QUOTE_EXPIRED", (await response.ReadJsonAsync()).ErrorCode());
        var stored = _api.WithDb(db => db.Quotes.Single(q => q.Id == Guid.Parse(id)));
        Assert.Equal(QuoteStatus.PendingReview, stored.Status);
        Assert.Null(stored.ApprovedBy);
    }

    [Fact]
    [Trait("Criterion", "R07-APPROVE-5")]
    public async Task TC_R07_11_approving_an_approved_quote_is_rejected()
    {
        var id = (await _client.CreateQuoteAsync("Office", 100_000m)).Str("id");

        var response = await Approve(id);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal("QUOTE_NOT_PENDING_REVIEW", (await response.ReadJsonAsync()).ErrorCode());
    }

    [Fact]
    [Trait("Criterion", "R07-APPROVE-2")]
    public async Task TC_R07_12_agent_id_unknown_id_and_long_note()
    {
        var id = (await _client.CreateQuoteAsync("Office", 1_000_000.01m)).Str("id");

        var noAgent = await _api.CreateClient().PostAsync($"/api/quotes/{id}/approve", null);
        Assert.Equal("AGENT_ID_REQUIRED", (await noAgent.ReadJsonAsync()).ErrorCode());

        var unknown = await Approve(Guid.NewGuid().ToString());
        Assert.Equal(HttpStatusCode.NotFound, unknown.StatusCode);
        Assert.Equal("QUOTE_NOT_FOUND", (await unknown.ReadJsonAsync()).ErrorCode());

        var longNote = await Approve(id, new { note = new string('n', 501) });
        Assert.Equal(HttpStatusCode.BadRequest, longNote.StatusCode);
        var problem = await longNote.ReadJsonAsync();
        Assert.Equal("VALIDATION_FAILED", problem.ErrorCode());
        Assert.True(problem.GetProperty("errors").TryGetProperty("note", out _));

        Assert.Equal(QuoteStatus.PendingReview, _api.WithDb(db => db.Quotes.Single(q => q.Id == Guid.Parse(id)).Status));
    }

    [Fact]
    [Trait("Criterion", "R07-API-3")]
    public async Task TC_R07_13_review_rule_endpoint_returns_current_configuration()
    {
        var response = await _client.GetAsync("/api/review-rule");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var raw = await response.Content.ReadAsStringAsync();
        Assert.Equal("""{"generalThreshold":1000000.00,"highRiskThreshold":250000.00,"highRiskBusinessTypes":["Restaurant","Workshop"]}""", raw);
    }
}
