using System.Net;
using System.Text;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Northgate.Policies.Api.Domain;
using Northgate.Policies.Api.Http.Errors;
using Northgate.Policies.Api.Infrastructure;
using Northgate.Policies.Tests.Support;

namespace Northgate.Policies.Tests.Api;

public class FoundationApiTests(ApiFactory api) : IClassFixture<ApiFactory>
{
    private static StringContent Json(string json) => new(json, Encoding.UTF8, "application/json");

    [Fact]
    [Trait("Criterion", "R01-API-6")]
    public async Task EP09_returns_seeded_business_types_with_two_decimal_rates()
    {
        var response = await api.CreateClient().GetAsync("/api/reference/business-types");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var raw = await response.Content.ReadAsStringAsync();
        Assert.Contains("\"code\":\"Office\",\"name\":\"Office\",\"ratePerThousand\":1.20", raw);
        Assert.Contains("\"code\":\"Workshop\",\"name\":\"Workshop\",\"ratePerThousand\":4.50", raw);
        Assert.Equal(4, (await response.ReadJsonAsync()).GetArrayLength());
    }

    [Fact]
    [Trait("Criterion", "NFR1-8")]
    public async Task NFR1_8_valid_correlation_id_is_echoed_and_invalid_one_is_replaced()
    {
        var client = api.CreateClient();

        var valid = new HttpRequestMessage(HttpMethod.Get, "/api/reference/business-types");
        valid.Headers.Add("X-Correlation-Id", "abc-123.x_y");
        Assert.Equal("abc-123.x_y", (await client.SendAsync(valid)).Headers.GetValues("X-Correlation-Id").Single());

        var invalid = new HttpRequestMessage(HttpMethod.Get, "/api/reference/business-types");
        invalid.Headers.Add("X-Correlation-Id", "not valid!");
        var generated = (await client.SendAsync(invalid)).Headers.GetValues("X-Correlation-Id").Single();
        Assert.True(Guid.TryParse(generated, out _));

        var missing = (await client.GetAsync("/api/reference/business-types")).Headers.GetValues("X-Correlation-Id").Single();
        Assert.True(Guid.TryParse(missing, out _));
    }

    [Fact]
    [Trait("Criterion", "NFR1-11")]
    public async Task NFR1_11_post_without_agent_id_is_rejected_with_problem_details()
    {
        var response = await api.CreateClient().PostAsync("/api/_probe/echo", Json("""{"name":"x"}"""));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        var problem = await response.ReadJsonAsync();
        Assert.Equal("AGENT_ID_REQUIRED", problem.ErrorCode());
        Assert.Equal("https://northgate.example/errors/agent-id-required", problem.GetProperty("type").GetString());
        Assert.Equal(400, problem.GetProperty("status").GetInt32());
        Assert.Equal(response.Headers.GetValues("X-Correlation-Id").Single(), problem.GetProperty("traceId").GetString());
    }

    [Fact]
    [Trait("Criterion", "NFR1-11")]
    public async Task NFR1_11_agent_check_comes_before_body_validation()
    {
        var response = await api.CreateClient().PostAsync("/api/_probe/echo", Json("""{"insuredValue":"abc"}"""));
        Assert.Equal("AGENT_ID_REQUIRED", (await response.ReadJsonAsync()).ErrorCode());
    }

    [Fact]
    [Trait("Criterion", "NFR1-9")]
    public async Task NFR1_9_request_context_exposes_agent_and_correlation_ids()
    {
        var request = new HttpRequestMessage(HttpMethod.Post, "/api/_probe/echo") { Content = Json("""{"name":"x"}""") };
        request.Headers.Add("X-Agent-Id", "  agent-007  ");
        request.Headers.Add("X-Correlation-Id", "corr-1");

        var body = await (await api.CreateClient().SendAsync(request)).ReadJsonAsync();

        Assert.Equal("agent-007", body.GetProperty("agentId").GetString());
        Assert.Equal("corr-1", body.GetProperty("correlationId").GetString());
    }

    [Fact]
    [Trait("Criterion", "CONTRACT-4")]
    public async Task CONTRACT_4_wrong_json_type_is_validation_failed_keyed_by_field()
    {
        var response = await api.CreateAgentClient().PostAsync("/api/_probe/echo", Json("""{"insuredValue":"abc"}"""));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var problem = await response.ReadJsonAsync();
        Assert.Equal("VALIDATION_FAILED", problem.ErrorCode());
        Assert.True(problem.GetProperty("errors").TryGetProperty("insuredValue", out _));
    }

    [Fact]
    [Trait("Criterion", "CONTRACT-4")]
    public async Task CONTRACT_4_unparseable_body_is_validation_failed()
    {
        var response = await api.CreateAgentClient().PostAsync("/api/_probe/echo", Json("{ not json"));

        var problem = await response.ReadJsonAsync();
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("VALIDATION_FAILED", problem.ErrorCode());
    }

    [Theory]
    [Trait("Criterion", "NFR2-1")]
    [InlineData(ErrorCode.QUOTE_EXPIRED, 409, "Quote expired")]
    [InlineData(ErrorCode.POLICY_NOT_FOUND, 404, "Policy not found")]
    [InlineData(ErrorCode.EFFECTIVE_DATE_IN_PAST, 422, "Effective date is in the past")]
    public async Task NFR2_1_domain_exception_becomes_problem_details(ErrorCode code, int status, string title)
    {
        var response = await api.CreateAgentClient().PostAsync($"/api/_probe/fail/{code}", null);

        Assert.Equal(status, (int)response.StatusCode);
        var problem = await response.ReadJsonAsync();
        Assert.Equal(code.ToString(), problem.ErrorCode());
        Assert.Equal(title, problem.GetProperty("title").GetString());
        Assert.False(string.IsNullOrEmpty(problem.GetProperty("detail").GetString()));
    }

    [Fact]
    [Trait("Criterion", "NFR2-3")]
    public async Task NFR2_3_single_and_multiple_field_errors()
    {
        var client = api.CreateAgentClient();

        var one = await client.PostAsync("/api/_probe/fields/1", null);
        Assert.Equal(422, (int)one.StatusCode);
        var oneProblem = await one.ReadJsonAsync();
        Assert.Equal("INSURED_VALUE_OUT_OF_RANGE", oneProblem.ErrorCode());
        Assert.Equal("INSURED_VALUE_OUT_OF_RANGE",
            oneProblem.GetProperty("errors").GetProperty("insuredValue")[0].GetProperty("errorCode").GetString());

        var two = await client.PostAsync("/api/_probe/fields/2", null);
        Assert.Equal(400, (int)two.StatusCode);
        var twoProblem = await two.ReadJsonAsync();
        Assert.Equal("VALIDATION_FAILED", twoProblem.ErrorCode());
        Assert.True(twoProblem.GetProperty("errors").TryGetProperty("businessName", out _));
    }

    [Fact]
    [Trait("Criterion", "NFR2-4")]
    public async Task NFR2_4_unhandled_exception_is_internal_error_without_leaks()
    {
        var response = await api.CreateClient().GetAsync("/api/_probe/crash");

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        var raw = await response.Content.ReadAsStringAsync();
        Assert.Contains("\"errorCode\":\"INTERNAL_ERROR\"", raw);
        Assert.DoesNotContain("secret", raw);
        Assert.DoesNotContain("InvalidOperationException", raw);
        Assert.DoesNotContain(@"C:\\data", raw);
    }

    [Fact]
    [Trait("Criterion", "NFR1-3")]
    public void NFR1_3_movement_update_is_rejected_by_interceptor_and_by_trigger()
    {
        var movementId = api.WithDb(db => SeedPolicyWithMovement(db));

        var interceptor = Assert.Throws<DomainException>(() => api.WithDb(db =>
        {
            var movement = db.PremiumMovements.Single(m => m.Id == movementId);
            db.Entry(movement).Property(m => m.Amount).CurrentValue = 1m;
            return db.SaveChanges();
        }));
        Assert.Equal(ErrorCode.MOVEMENT_IMMUTABLE, interceptor.Code);

        Assert.Throws<DomainException>(() => api.WithDb(db =>
        {
            db.PremiumMovements.Remove(db.PremiumMovements.Single(m => m.Id == movementId));
            return db.SaveChanges();
        }));

        var update = Assert.Throws<SqliteException>(() => api.WithDb(db =>
            db.Database.ExecuteSqlRaw("UPDATE PremiumMovements SET Amount = 0 WHERE Id = {0}", movementId)));
        Assert.Contains("MOVEMENT_IMMUTABLE", update.Message);

        var delete = Assert.Throws<SqliteException>(() => api.WithDb(db =>
            db.Database.ExecuteSqlRaw("DELETE FROM PolicyVersions")));
        Assert.Contains("MOVEMENT_IMMUTABLE", delete.Message);

        Assert.Equal(1200.00m, api.WithDb(db => db.PremiumMovements.Single(m => m.Id == movementId).Amount));
    }

    [Fact]
    [Trait("Criterion", "R02-ISSUE-5")]
    public async Task Policy_numbers_are_sequential_per_year()
    {
        var numbers = await api.WithDb(async db =>
        {
            var a = await PolicyNumberGenerator.NextAsync(db, 2031);
            var b = await PolicyNumberGenerator.NextAsync(db, 2031);
            var c = await PolicyNumberGenerator.NextAsync(db, 2032);
            await db.SaveChangesAsync();
            return new[] { a, b, c };
        });

        Assert.Equal(["NGC-2031-000001", "NGC-2031-000002", "NGC-2032-000001"], numbers);
    }

    private static int SeedPolicyWithMovement(AppDbContext db)
    {
        var quote = new Quote
        {
            Id = Guid.NewGuid(), BusinessName = "Seed", BusinessTypeCode = "Office", InsuredValue = 100_000m,
            AnnualPremium = 150m, StartDate = new DateOnly(2026, 4, 7), TermEnd = new DateOnly(2027, 4, 6),
            CreatedOn = new DateOnly(2026, 4, 7), ExpiresOn = new DateOnly(2026, 5, 7), CreatedAtUtc = DateTime.UtcNow,
            CreatedBy = "agent", CreatedCorrelationId = "c", Status = QuoteStatus.Issued,
        };
        var policy = new Policy
        {
            PolicyNumber = $"NGC-SEED-{Guid.NewGuid():N}", QuoteId = quote.Id, BusinessName = "Seed", BusinessTypeCode = "Office",
            TermStart = quote.StartDate, TermEnd = quote.TermEnd, IssuedAtUtc = DateTime.UtcNow,
            CurrentInsuredValue = 100_000m, CurrentAnnualPremium = 1200m,
        };
        policy.Versions.Add(new PolicyVersion
        {
            VersionNumber = 1, EffectiveDate = quote.StartDate, InsuredValue = 100_000m, AnnualPremium = 1200m,
            CreatedAtUtc = DateTime.UtcNow, AgentId = "agent", CorrelationId = "c",
        });
        var movement = new PremiumMovement
        {
            Type = MovementType.Issue, EffectiveDate = quote.StartDate, Amount = 1200m, Reason = "seed",
            CreatedAtUtc = DateTime.UtcNow, AgentId = "agent", CorrelationId = "c",
        };
        policy.Movements.Add(movement);
        db.Quotes.Add(quote);
        db.Policies.Add(policy);
        db.SaveChanges();
        return movement.Id;
    }
}
