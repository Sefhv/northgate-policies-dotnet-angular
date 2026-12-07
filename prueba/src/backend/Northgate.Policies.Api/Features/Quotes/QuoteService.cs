using Microsoft.EntityFrameworkCore;
using Northgate.Policies.Api.Domain;
using Northgate.Policies.Api.Http.Context;
using Northgate.Policies.Api.Http.Errors;
using Northgate.Policies.Api.Infrastructure;

namespace Northgate.Policies.Api.Features.Quotes;

/// <summary>R01 (create and read quotes) and R07 (approve).</summary>
public sealed class QuoteService(AppDbContext db, IBusinessCalendar calendar, IRequestContext context, ReviewRuleOptions rule)
{
    public const int MaxBusinessNameLength = 200;
    public const int MaxStartDaysAhead = 60;
    public const int MaxNoteLength = 500;

    /// <summary>R01-QUOTE-1..11. All field checks are reported together (NFR2-3).</summary>
    public async Task<QuoteDto> CreateAsync(CreateQuoteRequest request, CancellationToken ct)
    {
        var today = calendar.Today;
        var errors = new List<FieldError>();

        var name = request.BusinessName?.Trim() ?? string.Empty;
        if (name.Length == 0)
            errors.Add(new FieldError("businessName", ErrorCode.BUSINESS_NAME_REQUIRED, "The business name is required."));
        else if (name.Length > MaxBusinessNameLength)
            errors.Add(new FieldError("businessName", ErrorCode.VALIDATION_FAILED,
                $"The business name can have at most {MaxBusinessNameLength} characters."));

        var type = string.IsNullOrWhiteSpace(request.BusinessType)
            ? null
            : await db.BusinessTypes.AsNoTracking().SingleOrDefaultAsync(b => b.Code == request.BusinessType, ct);
        if (type is null)
            errors.Add(new FieldError("businessType", ErrorCode.BUSINESS_TYPE_INVALID,
                $"The business type must be one of: {string.Join(", ", BusinessTypeSeed.Codes)}."));

        if (Rating.ValidateInsuredValue(request.InsuredValue) is { } insuredValueError)
            errors.Add(insuredValueError);

        if (request.StartDate is not { } startDate)
            errors.Add(new FieldError("startDate", ErrorCode.VALIDATION_FAILED, "The start date is required (yyyy-MM-dd)."));
        else if (startDate < today || startDate > today.AddDays(MaxStartDaysAhead))
            errors.Add(new FieldError("startDate", ErrorCode.START_DATE_OUT_OF_RANGE,
                $"The start date must be between {today:yyyy-MM-dd} and {today.AddDays(MaxStartDaysAhead):yyyy-MM-dd}."));

        DomainException.ThrowIfAny(errors);

        var insuredValue = request.InsuredValue!.Value;
        var reasons = ReviewRule.Evaluate(rule, type!.Code, insuredValue);
        var quote = new Quote
        {
            Id = Guid.NewGuid(),
            BusinessName = name,
            BusinessTypeCode = type.Code,
            InsuredValue = insuredValue,
            AnnualPremium = Rating.AnnualPremium(insuredValue, type.RatePerThousand),
            StartDate = request.StartDate!.Value,
            TermEnd = Term.EndFor(request.StartDate.Value),
            CreatedOn = today,
            ExpiresOn = QuoteStatusRules.ExpiresOn(today),
            CreatedAtUtc = calendar.UtcNow,
            CreatedBy = context.AgentId,
            CreatedCorrelationId = context.CorrelationId,
            Status = reasons.Count > 0 ? QuoteStatus.PendingReview : QuoteStatus.Approved,
            RequiresReview = reasons.Count > 0,
            ReviewReasons = reasons.ToList(),
            ReviewGeneralThreshold = rule.GeneralThreshold,
            ReviewHighRiskThreshold = rule.HighRiskThreshold,
            ReviewHighRiskBusinessTypes = rule.HighRiskBusinessTypes.ToArray(),
        };

        db.Quotes.Add(quote);
        await db.SaveChangesAsync(ct);
        return QuoteDto.From(quote, today, policyNumber: null);
    }

    /// <summary>R01-API-4, R01-API-5. An id that is not a GUID is simply not found.</summary>
    public async Task<QuoteDto> GetAsync(string id, CancellationToken ct)
    {
        var quote = await FindAsync(id, ct);
        var policyNumber = await db.Policies.Where(p => p.QuoteId == quote.Id).Select(p => p.PolicyNumber).SingleOrDefaultAsync(ct);
        return QuoteDto.From(quote, calendar.Today, policyNumber);
    }

    /// <summary>R07-APPROVE-1..7, checks in order: (agent id by filter), not found, note, expired, not pending.</summary>
    public async Task<QuoteDto> ApproveAsync(string id, ApproveQuoteRequest? request, CancellationToken ct)
    {
        var quote = await FindAsync(id, ct);
        var today = calendar.Today;

        var note = request?.Note?.Trim();
        if (note is { Length: > MaxNoteLength })
            throw DomainException.FromFields([new FieldError("note", ErrorCode.VALIDATION_FAILED,
                $"The note can have at most {MaxNoteLength} characters.")]);

        if (quote.Status == QuoteStatus.PendingReview && today > quote.ExpiresOn)
            throw DomainException.For(ErrorCode.QUOTE_EXPIRED, $"Quote {quote.Id} expired on {quote.ExpiresOn:yyyy-MM-dd}.");
        if (quote.Status != QuoteStatus.PendingReview)
            throw DomainException.For(ErrorCode.QUOTE_NOT_PENDING_REVIEW,
                $"Quote {quote.Id} is {QuoteStatusRules.Derive(quote.Status, quote.ExpiresOn, today)}, not PendingReview.");

        quote.Status = QuoteStatus.Approved;
        quote.ApprovedBy = context.AgentId;
        quote.ApprovedAtUtc = calendar.UtcNow;
        quote.ApprovalNote = string.IsNullOrEmpty(note) ? null : note;
        quote.ApprovalCorrelationId = context.CorrelationId;
        await db.SaveChangesAsync(ct);
        return QuoteDto.From(quote, today, policyNumber: null);
    }

    private async Task<Quote> FindAsync(string id, CancellationToken ct)
    {
        var quote = Guid.TryParse(id, out var guid) ? await db.Quotes.SingleOrDefaultAsync(q => q.Id == guid, ct) : null;
        return quote ?? throw DomainException.For(ErrorCode.QUOTE_NOT_FOUND, $"No quote has the id '{id}'.");
    }
}
