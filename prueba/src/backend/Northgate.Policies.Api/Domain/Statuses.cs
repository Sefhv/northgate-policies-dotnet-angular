using System.Linq.Expressions;

namespace Northgate.Policies.Api.Domain;

public enum QuoteStatus { PendingReview, Approved, Expired, Issued }

public enum PolicyStatus { Active, Cancelled, Expired }

public enum MovementType { Issue, Endorsement, Cancellation }

/// <summary>Quote dates and derived status (STATUS-1..3).</summary>
public static class QuoteStatusRules
{
    public const int ValidityDays = 30;

    public static DateOnly ExpiresOn(DateOnly createdOn) => createdOn.AddDays(ValidityDays);

    /// <summary>The earlier of the expiry date and the start date (STATUS-3).</summary>
    public static DateOnly IssueBy(DateOnly expiresOn, DateOnly startDate) => expiresOn < startDate ? expiresOn : startDate;

    /// <summary>Issued stays Issued; otherwise Expired once today is after the expiry date (STATUS-2).</summary>
    public static QuoteStatus Derive(QuoteStatus stored, DateOnly expiresOn, DateOnly today) =>
        stored == QuoteStatus.Issued ? QuoteStatus.Issued
        : today > expiresOn ? QuoteStatus.Expired
        : stored;
}

/// <summary>Policy status derived from dates, never stored (STATUS-4..7).</summary>
public static class PolicyStatusRules
{
    public static PolicyStatus Derive(DateOnly? cancellationEffective, DateOnly termEnd, DateOnly today) =>
        cancellationEffective is { } c && c <= today ? PolicyStatus.Cancelled
        : termEnd < today ? PolicyStatus.Expired
        : PolicyStatus.Active;

    public static bool IsCancellationScheduled(DateOnly? cancellationEffective, DateOnly today) =>
        cancellationEffective is { } c && c > today;

    /// <summary>EF-translatable equivalent of <see cref="Derive"/>, used by search (R06).</summary>
    public static Expression<Func<Policy, bool>> Is(PolicyStatus status, DateOnly today) => status switch
    {
        PolicyStatus.Cancelled => p => p.CancellationEffectiveDate != null && p.CancellationEffectiveDate <= today,
        PolicyStatus.Expired => p => (p.CancellationEffectiveDate == null || p.CancellationEffectiveDate > today) && p.TermEnd < today,
        _ => p => (p.CancellationEffectiveDate == null || p.CancellationEffectiveDate > today) && p.TermEnd >= today,
    };
}
