using System.Net;
using System.Net.Http.Json;
using Northgate.Policies.Tests.Support;

namespace Northgate.Policies.Tests.Api;

/// <summary>sbp-r01-quote test cases T1–T19. Fixed clock: today = 2026-04-07.</summary>
public class QuotesApiTests : IClassFixture<ApiFactory>
{
    private readonly ApiFactory _api;
    private readonly HttpClient _client;

    public QuotesApiTests(ApiFactory api)
    {
        _api = api;
        _api.SetToday(new DateOnly(2026, 4, 7));
        _client = api.CreateAgentClient();
    }

    private Task<HttpResponseMessage> Post(object body) => _client.PostAsJsonAsync("/api/quotes", body);

    private static object Body(string businessType = "Office", decimal insuredValue = 100_000m,
        string? startDate = "2026-04-07", string? businessName = "Casa Lola") =>
        new { businessName, businessType, insuredValue, startDate };

    [Theory]
    [Trait("Criterion", "R01-QUOTE-1")]
    [InlineData("T1", "Restaurant", 600_000, 2244.00)]
    [InlineData("T2", "Workshop", 500_000, 2250.00)]
    [InlineData("T3", "Office", 100_000, 150.00)]
    [InlineData("T4", "Office", 10_000, 150.00)]
    [InlineData("T5", "Workshop", 2_000_000, 9900.00)]
    public async Task T1_T5_premium_is_rated(string _, string type, decimal value, decimal premium)
    {
        var quote = await _client.CreateQuoteAsync(type, value);
        Assert.Equal(premium, quote.Dec("annualPremium"));
    }

    [Fact]
    [Trait("Criterion", "R01-API-2")]
    public async Task T1_response_is_201_with_location_and_two_decimal_amounts()
    {
        var response = await Post(Body("Restaurant", 600_000m));

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var quote = await response.ReadJsonAsync();
        Assert.Equal($"/api/quotes/{quote.Str("id")}", response.Headers.Location?.ToString());
        var raw = await response.Content.ReadAsStringAsync();
        Assert.Contains("\"annualPremium\":2244.00", raw);
        Assert.Contains("\"insuredValue\":600000.00", raw);
        Assert.Equal("Casa Lola", quote.Str("businessName"));
        Assert.Equal("Restaurant", quote.Str("businessType"));
        Assert.Equal(System.Text.Json.JsonValueKind.Null, quote.GetProperty("policyNumber").ValueKind);
    }

    [Theory]
    [Trait("Criterion", "R01-QUOTE-6")]
    [InlineData("T6", 9_999.99)]
    [InlineData("T7", 2_000_000.01)]
    public async Task T6_T7_insured_value_out_of_range_persists_nothing(string _, decimal value)
    {
        var before = _api.WithDb(db => db.Quotes.Count());

        var response = await Post(Body(insuredValue: value));

        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
        Assert.Equal("INSURED_VALUE_OUT_OF_RANGE", (await response.ReadJsonAsync()).ErrorCode());
        Assert.Equal(before, _api.WithDb(db => db.Quotes.Count()));
    }

    [Fact]
    [Trait("Criterion", "R01-QUOTE-7")]
    public async Task T8_dates_for_start_today()
    {
        var quote = await _client.CreateQuoteAsync("Office", 100_000m, "2026-04-07");

        Assert.Equal("2026-04-07", quote.Str("createdOn"));
        Assert.Equal("2026-05-07", quote.Str("expiresOn"));
        Assert.Equal("2026-04-07", quote.Str("issueBy"));
        Assert.Equal("2027-04-06", quote.Str("termEndDate"));
        Assert.Equal("Approved", quote.Str("status"));
    }

    [Fact]
    [Trait("Criterion", "R01-QUOTE-5")]
    public async Task T9_start_today_plus_60_is_accepted_and_issue_by_is_the_expiry_date()
    {
        var quote = await _client.CreateQuoteAsync("Office", 100_000m, "2026-06-06");
        Assert.Equal("2026-05-07", quote.Str("issueBy"));
    }

    [Theory]
    [Trait("Criterion", "R01-QUOTE-5")]
    [InlineData("T10", "2026-04-06")]
    [InlineData("T11", "2026-06-07")]
    public async Task T10_T11_start_date_out_of_range(string _, string startDate)
    {
        var response = await Post(Body(startDate: startDate));

        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
        Assert.Equal("START_DATE_OUT_OF_RANGE", (await response.ReadJsonAsync()).ErrorCode());
    }

    [Fact]
    [Trait("Criterion", "R01-QUOTE-2")]
    public async Task T12_blank_business_name()
    {
        var response = await Post(Body(businessName: "   "));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("BUSINESS_NAME_REQUIRED", (await response.ReadJsonAsync()).ErrorCode());
    }

    [Fact]
    [Trait("Criterion", "R01-QUOTE-2")]
    public async Task T13_business_name_over_200_characters_but_trimmed_name_is_stored()
    {
        var tooLong = await Post(Body(businessName: new string('a', 201)));
        Assert.Equal(HttpStatusCode.BadRequest, tooLong.StatusCode);
        Assert.Equal("VALIDATION_FAILED", (await tooLong.ReadJsonAsync()).ErrorCode());

        var trimmed = await _client.CreateQuoteAsync("Office", 100_000m, businessName: "  Casa Lola  ");
        Assert.Equal("Casa Lola", trimmed.Str("businessName"));
    }

    [Theory]
    [Trait("Criterion", "R01-QUOTE-3")]
    [InlineData("Garage")]
    [InlineData("office")]
    [InlineData("")]
    public async Task T14_unknown_business_type(string type)
    {
        var response = await Post(Body(businessType: type));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("BUSINESS_TYPE_INVALID", (await response.ReadJsonAsync()).ErrorCode());
    }

    [Fact]
    [Trait("Criterion", "R01-QUOTE-6")]
    public async Task T15_several_invalid_fields_are_reported_together()
    {
        var response = await Post(Body(businessName: "", insuredValue: 5_000m));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var problem = await response.ReadJsonAsync();
        Assert.Equal("VALIDATION_FAILED", problem.ErrorCode());
        var errors = problem.GetProperty("errors");
        Assert.Equal("BUSINESS_NAME_REQUIRED", errors.GetProperty("businessName")[0].Str("errorCode"));
        Assert.Equal("INSURED_VALUE_OUT_OF_RANGE", errors.GetProperty("insuredValue")[0].Str("errorCode"));
    }

    [Theory]
    [Trait("Criterion", "R01-QUOTE-4")]
    [InlineData("""{"businessName":"A","businessType":"Office","insuredValue":100000}""")]
    [InlineData("""{"businessName":"A","businessType":"Office","insuredValue":100000,"startDate":"2026-13-01"}""")]
    public async Task Missing_or_invalid_start_date_is_validation_failed(string json)
    {
        var response = await _client.PostAsync("/api/quotes", new StringContent(json, System.Text.Encoding.UTF8, "application/json"));

        var problem = await response.ReadJsonAsync();
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("VALIDATION_FAILED", problem.ErrorCode());
        Assert.True(problem.GetProperty("errors").TryGetProperty("startDate", out _));
    }

    [Fact]
    [Trait("Criterion", "R01-QUOTE-11")]
    public async Task T16_missing_agent_id_persists_nothing()
    {
        var before = _api.WithDb(db => db.Quotes.Count());

        var response = await _api.CreateClient().PostAsJsonAsync("/api/quotes", Body());

        Assert.Equal("AGENT_ID_REQUIRED", (await response.ReadJsonAsync()).ErrorCode());
        Assert.Equal(before, _api.WithDb(db => db.Quotes.Count()));
    }

    [Fact]
    [Trait("Criterion", "R01-QUOTE-11")]
    public async Task Creating_agent_and_correlation_id_are_recorded()
    {
        var request = new HttpRequestMessage(HttpMethod.Post, "/api/quotes") { Content = JsonContent.Create(Body()) };
        request.Headers.Add("X-Agent-Id", "agent-042");
        request.Headers.Add("X-Correlation-Id", "corr-quote-1");
        var quote = await (await _api.CreateClient().SendAsync(request)).ReadJsonAsync();

        var stored = _api.WithDb(db => db.Quotes.Single(q => q.Id == Guid.Parse(quote.Str("id"))));
        Assert.Equal("agent-042", stored.CreatedBy);
        Assert.Equal("corr-quote-1", stored.CreatedCorrelationId);
    }

    [Fact]
    [Trait("Criterion", "R01-API-4")]
    public async Task T17_quote_reads_as_expired_after_its_expiry_date()
    {
        var quote = await _client.CreateQuoteAsync("Office", 100_000m);

        _api.SetToday(new DateOnly(2026, 5, 7));
        Assert.Equal("Approved", (await (await _client.GetAsync($"/api/quotes/{quote.Str("id")}")).ReadJsonAsync()).Str("status"));

        _api.SetToday(new DateOnly(2026, 5, 8));
        var response = await _client.GetAsync($"/api/quotes/{quote.Str("id")}");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("Expired", (await response.ReadJsonAsync()).Str("status"));
    }

    [Theory]
    [Trait("Criterion", "R01-API-5")]
    [InlineData("3f2b8c1e-5d4a-4e7b-9a10-2c6d8e9f0a11")]
    [InlineData("not-a-guid")]
    public async Task T18_unknown_quote_is_not_found(string id)
    {
        var response = await _client.GetAsync($"/api/quotes/{id}");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal("QUOTE_NOT_FOUND", (await response.ReadJsonAsync()).ErrorCode());
    }
}
