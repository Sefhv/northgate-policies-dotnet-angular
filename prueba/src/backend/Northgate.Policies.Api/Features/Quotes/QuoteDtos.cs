using Northgate.Policies.Api.Domain;

namespace Northgate.Policies.Api.Features.Quotes;

/// <summary>EP-01 body (R01-API-1). Nullable so that each missing field gets its own code.</summary>
public sealed record CreateQuoteRequest(string? BusinessName, string? BusinessType, decimal? InsuredValue, DateOnly? StartDate);

/// <summary>EP-03 body (R07-API-1). Optional.</summary>
public sealed record ApproveQuoteRequest(string? Note);

public sealed record ReviewReasonDto(string Code, decimal Threshold, string Text);

public sealed record ReviewRuleDto(decimal GeneralThreshold, decimal HighRiskThreshold, IReadOnlyList<string> HighRiskBusinessTypes)
{
    public static ReviewRuleDto From(ReviewRuleOptions rule) =>
        new(Money.Round(rule.GeneralThreshold), Money.Round(rule.HighRiskThreshold), rule.HighRiskBusinessTypes);
}

/// <summary>Quote representation for EP-01, EP-02 and EP-03 (R01-API-3, R07-API-2).</summary>
public sealed record QuoteDto(
    Guid Id,
    string BusinessName,
    string BusinessType,
    decimal InsuredValue,
    decimal AnnualPremium,
    DateOnly StartDate,
    DateOnly TermEndDate,
    DateOnly CreatedOn,
    DateOnly ExpiresOn,
    DateOnly IssueBy,
    QuoteStatus Status,
    bool RequiresReview,
    IReadOnlyList<ReviewReasonDto> ReviewReasons,
    ReviewRuleDto ReviewRuleSnapshot,
    string? ApprovedBy,
    DateTime? ApprovedAtUtc,
    string? ApprovalNote,
    string? PolicyNumber)
{
    public static QuoteDto From(Quote q, DateOnly today, string? policyNumber) => new(
        q.Id,
        q.BusinessName,
        q.BusinessTypeCode,
        Money.Round(q.InsuredValue),
        Money.Round(q.AnnualPremium),
        q.StartDate,
        q.TermEnd,
        q.CreatedOn,
        q.ExpiresOn,
        QuoteStatusRules.IssueBy(q.ExpiresOn, q.StartDate),
        QuoteStatusRules.Derive(q.Status, q.ExpiresOn, today),
        q.RequiresReview,
        q.ReviewReasons.Select(r => new ReviewReasonDto(r.Code, Money.Round(r.Threshold), r.Text)).ToList(),
        new ReviewRuleDto(Money.Round(q.ReviewGeneralThreshold), Money.Round(q.ReviewHighRiskThreshold), q.ReviewHighRiskBusinessTypes),
        q.ApprovedBy,
        q.ApprovedAtUtc,
        q.ApprovalNote,
        policyNumber);
}
