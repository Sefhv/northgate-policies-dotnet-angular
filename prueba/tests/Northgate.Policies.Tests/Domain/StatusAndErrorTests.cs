using Northgate.Policies.Api.Domain;
using Northgate.Policies.Api.Http.Errors;

namespace Northgate.Policies.Tests.Domain;

public class StatusTests
{
    private static DateOnly D(string s) => DateOnly.Parse(s);

    [Theory]
    [Trait("Criterion", "STATUS-4")]
    [InlineData(null, "2027-04-06", "2027-04-06", PolicyStatus.Active)]
    [InlineData(null, "2027-04-06", "2027-04-07", PolicyStatus.Expired)]
    [InlineData("2026-10-07", "2027-04-06", "2026-10-07", PolicyStatus.Cancelled)]
    [InlineData("2026-10-14", "2027-04-06", "2026-10-13", PolicyStatus.Active)]
    [InlineData("2026-10-14", "2027-04-06", "2027-05-01", PolicyStatus.Cancelled)] // cancelled wins over expired
    public void STATUS_4_policy_status_is_derived_in_order(string? cancellation, string termEnd, string today, PolicyStatus expected) =>
        Assert.Equal(expected, PolicyStatusRules.Derive(cancellation is null ? null : D(cancellation), D(termEnd), D(today)));

    [Fact]
    [Trait("Criterion", "STATUS-5")]
    public void STATUS_5_future_cancellation_is_scheduled()
    {
        Assert.True(PolicyStatusRules.IsCancellationScheduled(D("2026-10-14"), D("2026-10-13")));
        Assert.False(PolicyStatusRules.IsCancellationScheduled(D("2026-10-14"), D("2026-10-14")));
        Assert.False(PolicyStatusRules.IsCancellationScheduled(null, D("2026-10-14")));
    }

    [Fact]
    [Trait("Criterion", "Property-7")]
    public void Property_search_predicate_matches_derive_for_every_day()
    {
        var policies = new[]
        {
            NewPolicy("2026-04-07", null),
            NewPolicy("2026-04-07", "2026-10-07"),
            NewPolicy("2026-04-07", "2027-04-06"),
            NewPolicy("2025-09-01", null),
        };

        for (var today = D("2026-04-01"); today <= D("2027-05-01"); today = today.AddDays(3))
        {
            foreach (var status in Enum.GetValues<PolicyStatus>())
            {
                var predicate = PolicyStatusRules.Is(status, today).Compile();
                foreach (var p in policies)
                {
                    var expected = PolicyStatusRules.Derive(p.CancellationEffectiveDate, p.TermEnd, today) == status;
                    Assert.Equal(expected, predicate(p));
                }
            }
        }
    }

    [Theory]
    [Trait("Criterion", "STATUS-1-3")]
    [InlineData("2026-04-07", "2026-04-07", "2026-05-07", "2026-04-07")]
    [InlineData("2026-04-07", "2026-06-06", "2026-05-07", "2026-05-07")]
    public void STATUS_1_3_quote_expiry_and_issue_by(string createdOn, string start, string expires, string issueBy)
    {
        var expiresOn = QuoteStatusRules.ExpiresOn(D(createdOn));
        Assert.Equal(D(expires), expiresOn);
        Assert.Equal(D(issueBy), QuoteStatusRules.IssueBy(expiresOn, D(start)));
    }

    [Fact]
    [Trait("Criterion", "STATUS-2")]
    public void STATUS_2_quote_expires_after_expiry_date_unless_issued()
    {
        Assert.Equal(QuoteStatus.Approved, QuoteStatusRules.Derive(QuoteStatus.Approved, D("2026-05-07"), D("2026-05-07")));
        Assert.Equal(QuoteStatus.Expired, QuoteStatusRules.Derive(QuoteStatus.Approved, D("2026-05-07"), D("2026-05-08")));
        Assert.Equal(QuoteStatus.Expired, QuoteStatusRules.Derive(QuoteStatus.PendingReview, D("2026-05-07"), D("2026-05-08")));
        Assert.Equal(QuoteStatus.Issued, QuoteStatusRules.Derive(QuoteStatus.Issued, D("2026-05-07"), D("2027-01-01")));
    }

    private static Policy NewPolicy(string start, string? cancellation) => new()
    {
        PolicyNumber = "NGC-TEST",
        BusinessName = "Test",
        BusinessTypeCode = "Office",
        TermStart = D(start),
        TermEnd = Term.EndFor(D(start)),
        CancellationEffectiveDate = cancellation is null ? null : D(cancellation),
    };
}

public class ErrorCatalogTests
{
    [Fact]
    [Trait("Criterion", "NFR2-2")]
    public void NFR2_2_every_code_has_the_mapped_status_and_a_distinct_type()
    {
        var expected = new Dictionary<ErrorCode, int>
        {
            [ErrorCode.VALIDATION_FAILED] = 400, [ErrorCode.BUSINESS_NAME_REQUIRED] = 400,
            [ErrorCode.BUSINESS_TYPE_INVALID] = 400, [ErrorCode.AGENT_ID_REQUIRED] = 400,
            [ErrorCode.INSURED_VALUE_OUT_OF_RANGE] = 422, [ErrorCode.START_DATE_OUT_OF_RANGE] = 422,
            [ErrorCode.EFFECTIVE_DATE_IN_PAST] = 422, [ErrorCode.EFFECTIVE_DATE_OUT_OF_TERM] = 422,
            [ErrorCode.EFFECTIVE_DATE_BEFORE_LATEST_VERSION] = 422,
            [ErrorCode.POLICY_NOT_FOUND] = 404, [ErrorCode.QUOTE_NOT_FOUND] = 404,
            [ErrorCode.QUOTE_EXPIRED] = 409, [ErrorCode.QUOTE_START_DATE_PASSED] = 409,
            [ErrorCode.QUOTE_ALREADY_ISSUED] = 409, [ErrorCode.QUOTE_PENDING_REVIEW] = 409,
            [ErrorCode.QUOTE_NOT_PENDING_REVIEW] = 409, [ErrorCode.CANCELLATION_SCHEDULED] = 409,
            [ErrorCode.POLICY_NOT_ACTIVE] = 409, [ErrorCode.MOVEMENT_IMMUTABLE] = 409,
            [ErrorCode.INTERNAL_ERROR] = 500,
        };

        Assert.Equal(expected.Keys.OrderBy(k => k), Enum.GetValues<ErrorCode>().OrderBy(k => k));
        foreach (var (code, status) in expected) Assert.Equal(status, ErrorCatalog.Get(code).Status);
        Assert.Equal(expected.Count, Enum.GetValues<ErrorCode>().Select(c => ErrorCatalog.Get(c).Type).Distinct().Count());
    }

    [Fact]
    [Trait("Criterion", "NFR2-3")]
    public void NFR2_3_one_field_keeps_its_code_two_fields_become_validation_failed()
    {
        var one = DomainException.FromFields([new FieldError("insuredValue", ErrorCode.INSURED_VALUE_OUT_OF_RANGE, "x")]);
        Assert.Equal(ErrorCode.INSURED_VALUE_OUT_OF_RANGE, one.Code);

        var two = DomainException.FromFields([
            new FieldError("insuredValue", ErrorCode.INSURED_VALUE_OUT_OF_RANGE, "x"),
            new FieldError("businessName", ErrorCode.BUSINESS_NAME_REQUIRED, "y")]);
        Assert.Equal(ErrorCode.VALIDATION_FAILED, two.Code);
        Assert.Equal(2, two.FieldErrors.Count);
    }
}
