using Northgate.Policies.Api.Domain;

namespace Northgate.Policies.Api.Features.Policies;

/// <summary>EP-04 body (R02-API-1).</summary>
public sealed record IssuePolicyRequest(string? QuoteId);

/// <summary>EP-05 body (R03-API-1). Nullable so that each missing field is reported by the validator.</summary>
public sealed record EndorsePolicyRequest(decimal? InsuredValue, DateOnly? EffectiveDate, string? Reason);

/// <summary>EP-06 body (R04-API-1).</summary>
public sealed record CancelPolicyRequest(DateOnly? EffectiveDate, string? Reason);

public sealed record MovementDto(
    MovementType Type,
    DateOnly EffectiveDate,
    decimal Amount,
    string Reason,
    string AgentId,
    DateTime CreatedAtUtc,
    string CorrelationId)
{
    public static MovementDto From(PremiumMovement m) =>
        new(m.Type, m.EffectiveDate, Money.Round(m.Amount), m.Reason, m.AgentId, m.CreatedAtUtc, m.CorrelationId);
}

public sealed record VersionDto(
    int VersionNumber,
    DateOnly EffectiveDate,
    decimal InsuredValue,
    decimal AnnualPremium,
    DateTime CreatedAtUtc,
    string AgentId,
    string CorrelationId)
{
    public static VersionDto From(PolicyVersion v) =>
        new(v.VersionNumber, v.EffectiveDate, Money.Round(v.InsuredValue), Money.Round(v.AnnualPremium), v.CreatedAtUtc, v.AgentId, v.CorrelationId);
}

/// <summary>EP-04 response (R02-API-2).</summary>
public sealed record IssuedPolicyDto(
    string PolicyNumber,
    Guid QuoteId,
    string BusinessName,
    string BusinessType,
    decimal InsuredValue,
    decimal AnnualPremium,
    DateOnly TermStart,
    DateOnly TermEnd,
    PolicyStatus Status,
    decimal PremiumInForce,
    MovementDto IssueMovement);

/// <summary>EP-05 response (R03-API-2).</summary>
public sealed record EndorsementResultDto(VersionDto Version, MovementDto Movement, decimal PremiumInForce);

/// <summary>EP-06 response (R04-API-2).</summary>
public sealed record CancellationResultDto(
    string PolicyNumber,
    PolicyStatus Status,
    DateOnly CancellationEffectiveDate,
    bool CancellationScheduled,
    MovementDto Movement,
    decimal PremiumInForce);

/// <summary>EP-07 response (R05-API-2).</summary>
public sealed record PolicyDto(
    string PolicyNumber,
    string BusinessName,
    string BusinessType,
    DateOnly TermStart,
    DateOnly TermEnd,
    PolicyStatus Status,
    bool CancellationScheduled,
    DateOnly? CancellationEffectiveDate,
    decimal InsuredValue,
    decimal AnnualPremium,
    decimal PremiumInForce,
    IReadOnlyList<VersionDto> Versions,
    IReadOnlyList<MovementDto> Movements);

/// <summary>One EP-08 result row (R06-API-2).</summary>
public sealed record PolicySummaryDto(
    string PolicyNumber,
    string BusinessName,
    string BusinessType,
    decimal InsuredValue,
    decimal AnnualPremium,
    PolicyStatus Status,
    DateOnly TermStart,
    DateOnly TermEnd);

/// <summary>EP-08 response (R06-API-2).</summary>
public sealed record PolicySearchResultDto(IReadOnlyList<PolicySummaryDto> Items, int Page, int PageSize, int TotalCount, int TotalPages);
