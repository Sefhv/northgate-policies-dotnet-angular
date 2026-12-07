using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Northgate.Policies.Api.Domain;
using Northgate.Policies.Api.Http.Context;
using Northgate.Policies.Api.Http.Errors;
using Northgate.Policies.Api.Infrastructure;

namespace Northgate.Policies.Api.Features.Policies;

/// <summary>R02 (issue), R03 (endorse), R04 (cancel) and R05 (history). Search (R06) is in <see cref="PolicySearch"/>.</summary>
public sealed class PolicyService(AppDbContext db, IBusinessCalendar calendar, IRequestContext context)
{
    public const int MaxReasonLength = 500;

    // ---------------------------------------------------------------- EP-04 (R02)

    /// <summary>
    /// R02-ISSUE-1..14. Checks in order: (agent id by filter), quoteId, not found, already issued, pending review,
    /// expired, start date passed. One SaveChanges, so policy, version 1, movement and quote status commit together.
    /// </summary>
    public async Task<IssuedPolicyDto> IssueAsync(IssuePolicyRequest request, CancellationToken ct)
    {
        var quoteId = request.QuoteId?.Trim();
        if (string.IsNullOrEmpty(quoteId))
            throw DomainException.FromFields([new FieldError("quoteId", ErrorCode.VALIDATION_FAILED, "The quote id is required.")]);

        try
        {
            return await TryIssueAsync(quoteId, ct);
        }
        catch (DbUpdateException)
        {
            // A concurrent issue won the race (unique QuoteId, or the policy-number counter changed underneath us).
            // Retry once from a clean state: the checks then see the fresh quote status.
            db.ChangeTracker.Clear();
        }

        try
        {
            return await TryIssueAsync(quoteId, ct);
        }
        catch (DbUpdateException ex) when (IsUniqueViolationOn(ex, "Policies.QuoteId"))
        {
            db.ChangeTracker.Clear();
            throw DomainException.For(ErrorCode.QUOTE_ALREADY_ISSUED, $"Quote {quoteId} has already been issued.");
        }
    }

    private async Task<IssuedPolicyDto> TryIssueAsync(string id, CancellationToken ct)
    {
        var today = calendar.Today;
        var quote = Guid.TryParse(id, out var guid) ? await db.Quotes.SingleOrDefaultAsync(q => q.Id == guid, ct) : null;
        if (quote is null)
            throw DomainException.For(ErrorCode.QUOTE_NOT_FOUND, $"No quote has the id '{id}'.");
        if (quote.Status == QuoteStatus.Issued)
            throw DomainException.For(ErrorCode.QUOTE_ALREADY_ISSUED, $"Quote {quote.Id} has already been issued.");
        if (quote.Status == QuoteStatus.PendingReview)
            throw DomainException.For(ErrorCode.QUOTE_PENDING_REVIEW, $"Quote {quote.Id} is pending review and cannot be issued.");
        if (today > quote.ExpiresOn)
            throw DomainException.For(ErrorCode.QUOTE_EXPIRED, $"Quote {quote.Id} expired on {quote.ExpiresOn:yyyy-MM-dd}.");
        if (today > quote.StartDate)
            throw DomainException.For(ErrorCode.QUOTE_START_DATE_PASSED,
                $"The start date {quote.StartDate:yyyy-MM-dd} of quote {quote.Id} has passed.");

        var now = calendar.UtcNow;
        var policy = new Policy
        {
            PolicyNumber = await PolicyNumberGenerator.NextAsync(db, today.Year, ct),
            QuoteId = quote.Id,
            BusinessName = quote.BusinessName,
            BusinessTypeCode = quote.BusinessTypeCode,
            TermStart = quote.StartDate,
            TermEnd = quote.TermEnd,
            IssuedAtUtc = now,
            CurrentInsuredValue = quote.InsuredValue,
            CurrentAnnualPremium = quote.AnnualPremium,   // R02-ISSUE-2: never re-rated
        };
        policy.Versions.Add(new PolicyVersion
        {
            VersionNumber = 1,
            EffectiveDate = quote.StartDate,
            InsuredValue = quote.InsuredValue,
            AnnualPremium = quote.AnnualPremium,
            CreatedAtUtc = now,
            AgentId = context.AgentId,
            CorrelationId = context.CorrelationId,
        });
        var movement = new PremiumMovement
        {
            Type = MovementType.Issue,
            EffectiveDate = quote.StartDate,
            Amount = quote.AnnualPremium,
            Reason = $"Policy issued from quote {quote.Id}",
            CreatedAtUtc = now,
            AgentId = context.AgentId,
            CorrelationId = context.CorrelationId,
        };
        policy.Movements.Add(movement);
        quote.Status = QuoteStatus.Issued;

        db.Policies.Add(policy);
        await db.SaveChangesAsync(ct);

        return new IssuedPolicyDto(
            policy.PolicyNumber, quote.Id, policy.BusinessName, policy.BusinessTypeCode,
            Money.Round(policy.CurrentInsuredValue), Money.Round(policy.CurrentAnnualPremium),
            policy.TermStart, policy.TermEnd,
            PolicyStatusRules.Derive(policy.CancellationEffectiveDate, policy.TermEnd, today),
            PremiumInForce(policy), MovementDto.From(movement));
    }

    private static bool IsUniqueViolationOn(DbUpdateException ex, string column) =>
        ex.InnerException is SqliteException { SqliteErrorCode: 19 } sqlite && sqlite.Message.Contains(column, StringComparison.Ordinal);

    // ---------------------------------------------------------------- EP-05 (R03)

    /// <summary>R03-ENDORSE-1..9, checks in the order of R03-ENDORSE-8.</summary>
    public async Task<EndorsementResultDto> EndorseAsync(string policyNumber, EndorsePolicyRequest request, CancellationToken ct)
    {
        var today = calendar.Today;
        var policy = await FindAsync(policyNumber, ct);

        // (b) field validation, reported together (NFR2-3).
        var errors = new List<FieldError>();
        if (request.InsuredValue is not { } insuredValue)
            errors.Add(new FieldError("insuredValue", ErrorCode.VALIDATION_FAILED, "The insured value is required."));
        else if (!Money.HasAtMostTwoDecimals(insuredValue))
            errors.Add(new FieldError("insuredValue", ErrorCode.VALIDATION_FAILED, "The insured value can have at most 2 decimals."));
        if (request.EffectiveDate is null)
            errors.Add(new FieldError("effectiveDate", ErrorCode.VALIDATION_FAILED, "The effective date is required (yyyy-MM-dd)."));
        var reason = ValidateReason(request.Reason, errors);
        DomainException.ThrowIfAny(errors);

        // (c), (d) policy state.
        EnsureChangeable(policy, today);

        // (e) insured value range (RATE-6).
        if (Rating.ValidateInsuredValue(request.InsuredValue) is { } rangeError)
            throw DomainException.FromFields([rangeError]);

        // (f), (g), (h) effective date (PRORATA-8..10).
        var effective = request.EffectiveDate!.Value;
        var latest = Latest(policy);
        ThrowIfInvalidEffectiveDate(effective, today, policy, latest);

        var rate = await db.BusinessTypes.AsNoTracking()
            .Where(b => b.Code == policy.BusinessTypeCode).Select(b => b.RatePerThousand).SingleAsync(ct);
        var newPremium = Rating.AnnualPremium(request.InsuredValue!.Value, rate);
        var adjustment = ProRata.Amount(newPremium - latest.AnnualPremium, effective, policy.TermStart, policy.TermEnd);

        var now = calendar.UtcNow;
        var version = new PolicyVersion
        {
            VersionNumber = latest.VersionNumber + 1,
            EffectiveDate = effective,
            InsuredValue = request.InsuredValue.Value,
            AnnualPremium = newPremium,
            CreatedAtUtc = now,
            AgentId = context.AgentId,
            CorrelationId = context.CorrelationId,
        };
        var movement = new PremiumMovement
        {
            Type = MovementType.Endorsement,
            EffectiveDate = effective,
            Amount = adjustment,
            Reason = reason,
            CreatedAtUtc = now,
            AgentId = context.AgentId,
            CorrelationId = context.CorrelationId,
        };
        policy.Versions.Add(version);
        policy.Movements.Add(movement);
        policy.CurrentInsuredValue = version.InsuredValue;
        policy.CurrentAnnualPremium = version.AnnualPremium;
        await db.SaveChangesAsync(ct);

        return new EndorsementResultDto(VersionDto.From(version), MovementDto.From(movement), PremiumInForce(policy));
    }

    // ---------------------------------------------------------------- EP-06 (R04)

    /// <summary>R04-CANCEL-1..8, checks in the order of R04-CANCEL-6.</summary>
    public async Task<CancellationResultDto> CancelAsync(string policyNumber, CancelPolicyRequest request, CancellationToken ct)
    {
        var today = calendar.Today;
        var policy = await FindAsync(policyNumber, ct);

        var errors = new List<FieldError>();
        if (request.EffectiveDate is null)
            errors.Add(new FieldError("effectiveDate", ErrorCode.VALIDATION_FAILED, "The effective date is required (yyyy-MM-dd)."));
        var reason = ValidateReason(request.Reason, errors);
        DomainException.ThrowIfAny(errors);

        EnsureChangeable(policy, today);

        var effective = request.EffectiveDate!.Value;
        var latest = Latest(policy);
        ThrowIfInvalidEffectiveDate(effective, today, policy, latest);

        var refund = ProRata.Refund(latest.AnnualPremium, effective, policy.TermStart, policy.TermEnd);
        var movement = new PremiumMovement
        {
            Type = MovementType.Cancellation,
            EffectiveDate = effective,
            Amount = Money.Round(-refund),
            Reason = reason,
            CreatedAtUtc = calendar.UtcNow,
            AgentId = context.AgentId,
            CorrelationId = context.CorrelationId,
        };
        policy.Movements.Add(movement);
        policy.CancellationEffectiveDate = effective;
        await db.SaveChangesAsync(ct);

        return new CancellationResultDto(
            policy.PolicyNumber,
            PolicyStatusRules.Derive(policy.CancellationEffectiveDate, policy.TermEnd, today),
            effective,
            PolicyStatusRules.IsCancellationScheduled(policy.CancellationEffectiveDate, today),
            MovementDto.From(movement),
            PremiumInForce(policy));
    }

    // ---------------------------------------------------------------- EP-07 (R05)

    /// <summary>R05-HISTORY-1..9. Read-only.</summary>
    public async Task<PolicyDto> GetAsync(string policyNumber, CancellationToken ct)
    {
        var today = calendar.Today;
        var policy = await FindAsync(policyNumber, ct, tracking: false);
        var versions = policy.Versions.OrderBy(v => v.VersionNumber).ToList();
        var latest = versions[^1];

        return new PolicyDto(
            policy.PolicyNumber,
            policy.BusinessName,
            policy.BusinessTypeCode,
            policy.TermStart,
            policy.TermEnd,
            PolicyStatusRules.Derive(policy.CancellationEffectiveDate, policy.TermEnd, today),
            PolicyStatusRules.IsCancellationScheduled(policy.CancellationEffectiveDate, today),
            policy.CancellationEffectiveDate,
            Money.Round(latest.InsuredValue),
            Money.Round(latest.AnnualPremium),
            PremiumInForce(policy),
            versions.Select(VersionDto.From).ToList(),
            policy.Movements.OrderBy(m => m.CreatedAtUtc).ThenBy(m => m.Id).Select(MovementDto.From).ToList());
    }

    // ---------------------------------------------------------------- shared

    private async Task<Policy> FindAsync(string policyNumber, CancellationToken ct, bool tracking = true)
    {
        var query = db.Policies.Include(p => p.Versions).Include(p => p.Movements).AsQueryable();
        if (!tracking) query = query.AsNoTracking();
        var policy = await query.SingleOrDefaultAsync(p => p.PolicyNumber == policyNumber, ct);
        return policy ?? throw DomainException.For(ErrorCode.POLICY_NOT_FOUND, $"No policy has the number '{policyNumber}'.");
    }

    /// <summary>NFR1-6: 1 to 500 characters after trimming. Returns the trimmed reason.</summary>
    private static string ValidateReason(string? raw, List<FieldError> errors)
    {
        var reason = raw?.Trim() ?? string.Empty;
        if (reason.Length == 0)
            errors.Add(new FieldError("reason", ErrorCode.VALIDATION_FAILED, "The reason is required."));
        else if (reason.Length > MaxReasonLength)
            errors.Add(new FieldError("reason", ErrorCode.VALIDATION_FAILED, $"The reason can have at most {MaxReasonLength} characters."));
        return reason;
    }

    /// <summary>POLICY_NOT_ACTIVE (STATUS-4), then CANCELLATION_SCHEDULED (STATUS-5..6).</summary>
    private static void EnsureChangeable(Policy policy, DateOnly today)
    {
        var status = PolicyStatusRules.Derive(policy.CancellationEffectiveDate, policy.TermEnd, today);
        if (status != PolicyStatus.Active)
            throw DomainException.For(ErrorCode.POLICY_NOT_ACTIVE, $"Policy {policy.PolicyNumber} is {status}.");
        if (PolicyStatusRules.IsCancellationScheduled(policy.CancellationEffectiveDate, today))
            throw DomainException.For(ErrorCode.CANCELLATION_SCHEDULED,
                $"Policy {policy.PolicyNumber} has a cancellation scheduled for {policy.CancellationEffectiveDate:yyyy-MM-dd}.");
    }

    private static void ThrowIfInvalidEffectiveDate(DateOnly effective, DateOnly today, Policy policy, PolicyVersion latest)
    {
        if (ProRata.ValidateEffectiveDate(effective, today, policy.TermStart, policy.TermEnd, latest.EffectiveDate) is { } error)
            throw DomainException.For(error.Code, error.Message);
    }

    private static PolicyVersion Latest(Policy policy) => policy.Versions.MaxBy(v => v.VersionNumber)!;

    private static decimal PremiumInForce(Policy policy) => Money.Round(policy.Movements.Sum(m => m.Amount));
}
