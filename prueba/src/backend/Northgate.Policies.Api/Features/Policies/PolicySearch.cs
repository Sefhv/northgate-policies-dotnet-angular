using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Northgate.Policies.Api.Domain;
using Northgate.Policies.Api.Http.Errors;
using Northgate.Policies.Api.Infrastructure;

namespace Northgate.Policies.Api.Features.Policies;

/// <summary>R06-SEARCH-1..12 (EP-08). Parameters arrive as raw strings so that every bad value is reported by name.</summary>
public sealed class PolicySearch(AppDbContext db, IBusinessCalendar calendar)
{
    public const int DefaultPage = 1;
    public const int DefaultPageSize = 20;
    public const int MaxPageSize = 100;
    public const int MaxQueryLength = 100;

    public async Task<PolicySearchResultDto> SearchAsync(string? query, string? status, string? page, string? pageSize, CancellationToken ct)
    {
        var errors = new List<FieldError>();

        var text = query?.Trim() ?? string.Empty;
        if (text.Length > MaxQueryLength)
            errors.Add(new FieldError("query", ErrorCode.VALIDATION_FAILED, $"query can have at most {MaxQueryLength} characters."));

        PolicyStatus? statusFilter = null;
        if (status is not null)
        {
            // Exact, case-sensitive names only (Enum.TryParse would also accept "active" or "1").
            if (Enum.GetNames<PolicyStatus>().Contains(status, StringComparer.Ordinal))
                statusFilter = Enum.Parse<PolicyStatus>(status);
            else
                errors.Add(new FieldError("status", ErrorCode.VALIDATION_FAILED, "status must be one of Active, Cancelled, Expired."));
        }

        var pageNumber = ParsePositive(page, "page", DefaultPage, errors);
        var size = ParsePositive(pageSize, "pageSize", DefaultPageSize, errors);
        DomainException.ThrowIfAny(errors);

        size = Math.Min(size, MaxPageSize);   // R06-SEARCH-8

        var today = calendar.Today;
        var policies = db.Policies.AsNoTracking();
        if (text.Length > 0)
        {
            var term = text.ToLowerInvariant();
            policies = policies.Where(p => p.PolicyNumber.ToLower().Contains(term) || p.BusinessName.ToLower().Contains(term));
        }
        if (statusFilter is { } s)
            policies = policies.Where(PolicyStatusRules.Is(s, today));

        var totalCount = await policies.CountAsync(ct);
        var totalPages = (int)Math.Ceiling(totalCount / (double)size);
        var skip = (pageNumber - 1L) * size;

        var items = new List<PolicySummaryDto>();
        if (skip < totalCount)
        {
            var rows = await policies
                .OrderByDescending(p => p.IssuedAtUtc).ThenBy(p => p.PolicyNumber)
                .Skip((int)skip).Take(size)
                .ToListAsync(ct);
            items = rows.Select(p => new PolicySummaryDto(
                p.PolicyNumber, p.BusinessName, p.BusinessTypeCode,
                Money.Round(p.CurrentInsuredValue), Money.Round(p.CurrentAnnualPremium),
                PolicyStatusRules.Derive(p.CancellationEffectiveDate, p.TermEnd, today),
                p.TermStart, p.TermEnd)).ToList();
        }

        return new PolicySearchResultDto(items, pageNumber, size, totalCount, totalPages);
    }

    private static int ParsePositive(string? raw, string name, int fallback, List<FieldError> errors)
    {
        if (raw is null) return fallback;
        if (long.TryParse(raw.Trim(), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var value) && value >= 1)
            return (int)Math.Min(value, int.MaxValue);
        errors.Add(new FieldError(name, ErrorCode.VALIDATION_FAILED, $"{name} must be an integer of at least 1."));
        return fallback;
    }
}
