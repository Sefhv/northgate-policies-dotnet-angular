using Northgate.Policies.Api.Http.Errors;

namespace Northgate.Policies.Api.Domain;

/// <summary>Term dates (Glossary: Term).</summary>
public static class Term
{
    /// <summary>Starts on the start date and ends the day before the same calendar date one year later.</summary>
    public static DateOnly EndFor(DateOnly start) => start.AddYears(1).AddDays(-1);
}

/// <summary>Pro-rata calculation on an actual/actual basis (requirement PRORATA).</summary>
public static class ProRata
{
    /// <summary>Actual days in the term, both ends included: 365, or 366 when it contains 29 February (PRORATA-3).</summary>
    public static int TermDays(DateOnly termStart, DateOnly termEnd) => termEnd.DayNumber - termStart.DayNumber + 1;

    /// <summary>Whole days from the effective date to the term end, both included (PRORATA-2).</summary>
    public static int DaysRemaining(DateOnly effective, DateOnly termEnd) => termEnd.DayNumber - effective.DayNumber + 1;

    /// <summary>base × days remaining ÷ term days, rounded once at the end (PRORATA-1, -4, -5).</summary>
    public static decimal Amount(decimal baseAmount, DateOnly effective, DateOnly termStart, DateOnly termEnd)
    {
        var termDays = TermDays(termStart, termEnd);
        var remaining = Math.Clamp(DaysRemaining(effective, termEnd), 0, termDays);
        return Money.Round(baseAmount * remaining / termDays);
    }

    /// <summary>Refund on cancellation, never greater than the annual premium in force (PRORATA-7).</summary>
    public static decimal Refund(decimal annualPremiumInForce, DateOnly effective, DateOnly termStart, DateOnly termEnd) =>
        Math.Min(Amount(annualPremiumInForce, effective, termStart, termEnd), annualPremiumInForce);

    /// <summary>
    /// Shared effective-date checks, in order PRORATA-8, -9, -10. Returns the first failure, or null.
    /// </summary>
    public static FieldError? ValidateEffectiveDate(DateOnly effective, DateOnly today, DateOnly termStart,
        DateOnly termEnd, DateOnly latestVersionEffective, string field = "effectiveDate")
    {
        if (effective < today)
            return new FieldError(field, ErrorCode.EFFECTIVE_DATE_IN_PAST,
                $"The effective date {effective:yyyy-MM-dd} is earlier than today {today:yyyy-MM-dd}.");
        if (effective < termStart || effective > termEnd)
            return new FieldError(field, ErrorCode.EFFECTIVE_DATE_OUT_OF_TERM,
                $"The effective date {effective:yyyy-MM-dd} is outside the term {termStart:yyyy-MM-dd} to {termEnd:yyyy-MM-dd}.");
        if (effective < latestVersionEffective)
            return new FieldError(field, ErrorCode.EFFECTIVE_DATE_BEFORE_LATEST_VERSION,
                $"The effective date {effective:yyyy-MM-dd} is earlier than the latest version's effective date {latestVersionEffective:yyyy-MM-dd}.");
        return null;
    }
}
