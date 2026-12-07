namespace Northgate.Policies.Api.Domain;

public sealed class BusinessType
{
    public required string Code { get; init; }
    public required string Name { get; init; }
    public decimal RatePerThousand { get; init; }
}

/// <summary>Seeded reference data (RATE-5). Code is the wire value of businessType.</summary>
public static class BusinessTypeSeed
{
    public static readonly BusinessType[] All =
    [
        new() { Code = "Office", Name = "Office", RatePerThousand = 1.20m },
        new() { Code = "Retail shop", Name = "Retail shop", RatePerThousand = 2.10m },
        new() { Code = "Restaurant", Name = "Restaurant", RatePerThousand = 3.40m },
        new() { Code = "Workshop", Name = "Workshop", RatePerThousand = 4.50m },
    ];

    public static IReadOnlyCollection<string> Codes { get; } = All.Select(b => b.Code).ToArray();
}

/// <summary>One entry of a quote's review outcome (owned by sbp-r07-quote-review).</summary>
public sealed class ReviewReason
{
    public required string Code { get; init; }
    public decimal Threshold { get; init; }
    public required string Text { get; init; }
}

public sealed class Quote
{
    public Guid Id { get; init; }
    public required string BusinessName { get; init; }
    public required string BusinessTypeCode { get; init; }
    public decimal InsuredValue { get; init; }
    public decimal AnnualPremium { get; init; }
    public DateOnly StartDate { get; init; }
    public DateOnly TermEnd { get; init; }
    public DateOnly CreatedOn { get; init; }
    public DateOnly ExpiresOn { get; init; }
    public DateTime CreatedAtUtc { get; init; }
    public required string CreatedBy { get; init; }
    public required string CreatedCorrelationId { get; init; }

    /// <summary>Stored status: PendingReview, Approved or Issued. Expired is derived.</summary>
    public QuoteStatus Status { get; set; }

    public bool RequiresReview { get; init; }
    public List<ReviewReason> ReviewReasons { get; init; } = [];
    public decimal ReviewGeneralThreshold { get; init; }
    public decimal ReviewHighRiskThreshold { get; init; }
    public string[] ReviewHighRiskBusinessTypes { get; init; } = [];

    public string? ApprovedBy { get; set; }
    public DateTime? ApprovedAtUtc { get; set; }
    public string? ApprovalNote { get; set; }
    public string? ApprovalCorrelationId { get; set; }
}

public sealed class Policy
{
    public int Id { get; init; }
    public required string PolicyNumber { get; init; }
    public Guid QuoteId { get; init; }
    public required string BusinessName { get; init; }
    public required string BusinessTypeCode { get; init; }
    public DateOnly TermStart { get; init; }
    public DateOnly TermEnd { get; init; }
    public DateTime IssuedAtUtc { get; init; }

    /// <summary>Mirror of the latest version, updated in the same transaction as each new version.</summary>
    public decimal CurrentInsuredValue { get; set; }
    public decimal CurrentAnnualPremium { get; set; }

    public DateOnly? CancellationEffectiveDate { get; set; }

    public List<PolicyVersion> Versions { get; init; } = [];
    public List<PremiumMovement> Movements { get; init; } = [];
}

/// <summary>Immutable snapshot of insured value and annual premium (NFR1-3).</summary>
public sealed class PolicyVersion
{
    public int Id { get; init; }
    public int PolicyId { get; init; }
    public int VersionNumber { get; init; }
    public DateOnly EffectiveDate { get; init; }
    public decimal InsuredValue { get; init; }
    public decimal AnnualPremium { get; init; }
    public DateTime CreatedAtUtc { get; init; }
    public required string AgentId { get; init; }
    public required string CorrelationId { get; init; }
}

/// <summary>Immutable premium movement: who, when and why (NFR1).</summary>
public sealed class PremiumMovement
{
    public int Id { get; init; }
    public int PolicyId { get; init; }
    public MovementType Type { get; init; }
    public DateOnly EffectiveDate { get; init; }
    public decimal Amount { get; init; }
    public required string Reason { get; init; }
    public DateTime CreatedAtUtc { get; init; }
    public required string AgentId { get; init; }
    public required string CorrelationId { get; init; }
}

/// <summary>Last policy number used per issue year (NGC-YYYY-NNNNNN).</summary>
public sealed class PolicyNumberCounter
{
    public int Year { get; init; }
    public int LastValue { get; set; }
}
