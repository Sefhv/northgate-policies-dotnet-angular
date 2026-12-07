using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Northgate.Policies.Api.Domain;
using Northgate.Policies.Tests.Support;

namespace Northgate.Policies.Tests.Api;

/// <summary>sbp-r02-issue test cases TC-R02-01..09 plus the input checks of R02-ISSUE-9. Quotes created 2026-04-01.</summary>
public class PoliciesIssueApiTests : IClassFixture<ApiFactory>
{
    private static readonly DateOnly CreatedOn = new(2026, 4, 1);
    private readonly ApiFactory _api;
    private readonly HttpClient _client;

    public PoliciesIssueApiTests(ApiFactory api)
    {
        _api = api;
        _api.SetToday(CreatedOn);
        _client = api.CreateAgentClient("agent-017");
    }

    private async Task<JsonElement> ApprovedQuote(string start, string type = "Office", decimal value = 100_000m, string name = "Casa Lola")
    {
        _api.SetToday(CreatedOn);
        var quote = await _client.CreateQuoteAsync(type, value, start, name);
        await _client.ApproveIfPendingAsync(quote);
        return quote;
    }

    private (int Policies, int Movements, QuoteStatus Status) Stored(string quoteId) => _api.WithDb(db =>
    {
        var id = Guid.Parse(quoteId);
        var policyIds = db.Policies.Where(p => p.QuoteId == id).Select(p => p.Id).ToList();
        return (policyIds.Count, db.PremiumMovements.Count(m => policyIds.Contains(m.PolicyId)),
            db.Quotes.AsNoTracking().Single(q => q.Id == id).Status);
    });

    [Fact]
    [Trait("Criterion", "TC-R02-01")]
    public async Task TC_R02_01_issue_copies_the_quote_and_records_version_1_and_issue_movement()
    {
        var quote = await ApprovedQuote("2026-05-01", "Restaurant", 600_000m, "La Taberna SL");
        Assert.Equal(2244.00m, quote.Dec("annualPremium"));
        _api.SetToday(new DateOnly(2026, 4, 10));
        var id = quote.Str("id");

        var response = await _client.IssueAsync(id);
        var raw = await response.Content.ReadAsStringAsync();
        var policy = JsonDocument.Parse(raw).RootElement;

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var number = policy.Str("policyNumber");
        Assert.Matches(@"^NGC-2026-\d{6}$", number);
        Assert.Equal($"/api/policies/{number}", response.Headers.Location!.OriginalString);
        Assert.Equal(id, policy.Str("quoteId"));
        Assert.Equal("La Taberna SL", policy.Str("businessName"));
        Assert.Equal("Restaurant", policy.Str("businessType"));
        Assert.Equal(600_000.00m, policy.Dec("insuredValue"));
        Assert.Equal(2244.00m, policy.Dec("annualPremium"));
        Assert.Equal("2026-05-01", policy.Str("termStart"));
        Assert.Equal("2027-04-30", policy.Str("termEnd"));
        Assert.Equal("Active", policy.Str("status"));
        Assert.Equal(2244.00m, policy.Dec("premiumInForce"));
        Assert.Contains("\"annualPremium\":2244.00", raw);
        Assert.Contains("\"amount\":2244.00", raw);

        var movement = policy.GetProperty("issueMovement");
        Assert.Equal("Issue", movement.Str("type"));
        Assert.Equal("2026-05-01", movement.Str("effectiveDate"));
        Assert.Equal(2244.00m, movement.Dec("amount"));
        Assert.Equal("agent-017", movement.Str("agentId"));
        Assert.Equal("2026-04-10T09:00:00Z", movement.Str("createdAtUtc"));
        Assert.Equal(response.Headers.GetValues("X-Correlation-Id").Single(), movement.Str("correlationId"));
        Assert.Equal($"Policy issued from quote {id}", movement.Str("reason"));

        var history = await _client.GetPolicyAsync(number);
        var version = Assert.Single(history.GetProperty("versions").EnumerateArray());
        Assert.Equal(1, version.GetProperty("versionNumber").GetInt32());
        Assert.Equal("2026-05-01", version.Str("effectiveDate"));
        Assert.Equal(2244.00m, version.Dec("annualPremium"));
        Assert.Single(history.GetProperty("movements").EnumerateArray());

        var stored = await (await _client.GetAsync($"/api/quotes/{id}")).ReadJsonAsync();
        Assert.Equal("Issued", stored.Str("status"));
        Assert.Equal(number, stored.Str("policyNumber"));
    }

    [Fact]
    [Trait("Criterion", "TC-R02-02")]
    public async Task TC_R02_02_issue_on_the_expiry_date_is_accepted()
    {
        var quote = await ApprovedQuote("2026-05-20");
        _api.SetToday(new DateOnly(2026, 5, 1));

        var response = await _client.IssueAsync(quote.Str("id"));

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
    }

    [Fact]
    [Trait("Criterion", "TC-R02-03")]
    public async Task TC_R02_03_issue_after_expiry_is_QUOTE_EXPIRED_and_persists_nothing()
    {
        var quote = await ApprovedQuote("2026-05-20");
        _api.SetToday(new DateOnly(2026, 5, 2));

        var response = await _client.IssueAsync(quote.Str("id"));

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        var problem = await response.ReadJsonAsync();
        Assert.Equal("QUOTE_EXPIRED", problem.ErrorCode());
        Assert.Equal($"Quote {quote.Str("id")} expired on 2026-05-01.", problem.Str("detail"));
        Assert.Equal((0, 0, QuoteStatus.Approved), Stored(quote.Str("id")));
    }

    [Fact]
    [Trait("Criterion", "TC-R02-04")]
    public async Task TC_R02_04_issue_on_the_start_date_is_accepted()
    {
        var quote = await ApprovedQuote("2026-04-15");
        _api.SetToday(new DateOnly(2026, 4, 15));

        var response = await _client.IssueAsync(quote.Str("id"));

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
    }

    [Fact]
    [Trait("Criterion", "TC-R02-05")]
    public async Task TC_R02_05_issue_after_the_start_date_is_QUOTE_START_DATE_PASSED_and_persists_nothing()
    {
        var quote = await ApprovedQuote("2026-04-15");
        _api.SetToday(new DateOnly(2026, 4, 16));

        var response = await _client.IssueAsync(quote.Str("id"));

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal("QUOTE_START_DATE_PASSED", (await response.ReadJsonAsync()).ErrorCode());
        Assert.Equal((0, 0, QuoteStatus.Approved), Stored(quote.Str("id")));
    }

    [Fact]
    [Trait("Criterion", "TC-R02-06")]
    public async Task TC_R02_06_pending_review_quote_is_QUOTE_PENDING_REVIEW()
    {
        _api.SetToday(CreatedOn);
        var quote = await _client.CreateQuoteAsync("Workshop", 300_000m, "2026-04-10");
        Assert.Equal("PendingReview", quote.Str("status"));

        var response = await _client.IssueAsync(quote.Str("id"));

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal("QUOTE_PENDING_REVIEW", (await response.ReadJsonAsync()).ErrorCode());
        Assert.Equal((0, 0, QuoteStatus.PendingReview), Stored(quote.Str("id")));
    }

    [Fact]
    [Trait("Criterion", "TC-R02-07")]
    public async Task TC_R02_07_issuing_again_is_QUOTE_ALREADY_ISSUED_and_keeps_one_policy()
    {
        var quote = await ApprovedQuote("2026-04-20");
        await _client.IssueOkAsync(quote.Str("id"));

        var response = await _client.IssueAsync(quote.Str("id"));

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal("QUOTE_ALREADY_ISSUED", (await response.ReadJsonAsync()).ErrorCode());
        Assert.Equal((1, 1, QuoteStatus.Issued), Stored(quote.Str("id")));
    }

    [Fact]
    [Trait("Criterion", "TC-R02-08")]
    public async Task TC_R02_08_concurrent_issues_give_one_201_and_one_QUOTE_ALREADY_ISSUED()
    {
        var quote = await ApprovedQuote("2026-04-20");
        var id = quote.Str("id");
        using var other = _api.CreateAgentClient("agent-021");

        var responses = await Task.WhenAll(_client.IssueAsync(id), other.IssueAsync(id));

        var statuses = responses.Select(r => r.StatusCode).OrderBy(s => s).ToList();
        Assert.Equal([HttpStatusCode.Created, HttpStatusCode.Conflict], statuses);
        var conflict = responses.Single(r => r.StatusCode == HttpStatusCode.Conflict);
        Assert.Equal("QUOTE_ALREADY_ISSUED", (await conflict.ReadJsonAsync()).ErrorCode());
        Assert.Equal((1, 1, QuoteStatus.Issued), Stored(id));
    }

    [Fact]
    [Trait("Criterion", "TC-R02-09")]
    public async Task TC_R02_09_already_issued_wins_over_expiry_and_start_date()
    {
        var quote = await ApprovedQuote("2026-04-20");
        await _client.IssueOkAsync(quote.Str("id"));
        _api.SetToday(new DateOnly(2026, 6, 1));

        var response = await _client.IssueAsync(quote.Str("id"));

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal("QUOTE_ALREADY_ISSUED", (await response.ReadJsonAsync()).ErrorCode());
    }

    [Theory]
    [Trait("Criterion", "R02-ISSUE-9")]
    [InlineData("{}")]
    [InlineData("{\"quoteId\":\"  \"}")]
    [InlineData("{\"quoteId\":42}")]
    public async Task R02_ISSUE_9_missing_or_non_string_quoteId_is_VALIDATION_FAILED(string body)
    {
        var response = await _client.PostAsync("/api/policies",
            new StringContent(body, System.Text.Encoding.UTF8, "application/json"));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var problem = await response.ReadJsonAsync();
        Assert.Equal("VALIDATION_FAILED", problem.ErrorCode());
        Assert.True(problem.GetProperty("errors").TryGetProperty("quoteId", out _), problem.ToString());
    }

    [Theory]
    [Trait("Criterion", "R02-ISSUE-9")]
    [InlineData("3f2b8c1e-5d4a-4e7b-9a10-2c6d8e9f0a11")]
    [InlineData("not-a-uuid")]
    public async Task R02_ISSUE_9_unknown_quote_is_QUOTE_NOT_FOUND(string quoteId)
    {
        var response = await _client.IssueAsync(quoteId);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal("QUOTE_NOT_FOUND", (await response.ReadJsonAsync()).ErrorCode());
    }

    [Fact]
    [Trait("Criterion", "R02-ISSUE-8")]
    public async Task R02_ISSUE_8_agent_id_is_checked_first()
    {
        using var anonymous = _api.CreateClient();

        var response = await anonymous.PostAsJsonAsync("/api/policies", new { });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("AGENT_ID_REQUIRED", (await response.ReadJsonAsync()).ErrorCode());
    }

    [Fact]
    [Trait("Criterion", "R02-ISSUE-5")]
    public async Task R02_ISSUE_5_policy_numbers_are_unique_and_use_the_issue_year()
    {
        var first = await _client.IssueOkAsync((await ApprovedQuote("2026-04-20")).Str("id"));
        var second = await _client.IssueOkAsync((await ApprovedQuote("2026-04-20")).Str("id"));

        Assert.NotEqual(first.Str("policyNumber"), second.Str("policyNumber"));
        Assert.StartsWith("NGC-2026-", second.Str("policyNumber"));
        Assert.Equal(_api.WithDb(db => db.Policies.Count()), _api.WithDb(db => db.Policies.Select(p => p.PolicyNumber).Distinct().Count()));
    }
}
