using Northgate.Policies.Api.Domain;
using Northgate.Policies.Api.Http.Errors;

namespace Northgate.Policies.Tests.Domain;

public class ProRataTests
{
    private static DateOnly D(string s) => DateOnly.Parse(s);

    [Theory]
    [Trait("Criterion", "Term")]
    [InlineData("2025-03-01", "2026-02-28")]
    [InlineData("2026-04-07", "2027-04-06")]
    [InlineData("2027-04-07", "2028-04-06")]
    public void Term_ends_the_day_before_the_same_date_next_year(string start, string end) =>
        Assert.Equal(D(end), Term.EndFor(D(start)));

    [Theory]
    [Trait("Criterion", "PRORATA-3")]
    [InlineData("2026-04-07", "2027-04-06", 365)]
    [InlineData("2027-04-07", "2028-04-06", 366)]
    public void PRORATA_3_term_days_are_actual_days(string start, string end, int days) =>
        Assert.Equal(days, ProRata.TermDays(D(start), D(end)));

    [Theory]
    [Trait("Criterion", "PRORATA-6")]
    [InlineData("a", 1200.00, "2026-10-07", "2026-04-07", "2027-04-06", 182, 598.36)]
    [InlineData("b", 1200.00, "2027-10-07", "2027-04-07", "2028-04-06", 183, 600.00)]
    [InlineData("c", 1200.00, "2027-04-07", "2027-04-07", "2028-04-06", 366, 1200.00)]
    [InlineData("d", 600.00, "2026-12-28", "2026-04-07", "2027-04-06", 100, 164.38)]
    [InlineData("scheduled", 1200.00, "2026-10-14", "2026-04-07", "2027-04-06", 175, 575.34)]
    [InlineData("term end", 600.00, "2027-04-06", "2026-04-07", "2027-04-06", 1, 1.64)]
    public void PRORATA_6_worked_examples(string _, decimal baseAmount, string effective, string start, string end,
        int expectedDays, decimal expected)
    {
        Assert.Equal(expectedDays, ProRata.DaysRemaining(D(effective), D(end)));
        Assert.Equal(expected, ProRata.Amount(baseAmount, D(effective), D(start), D(end)));
    }

    [Fact]
    [Trait("Criterion", "PRORATA-6")]
    public void PRORATA_6d_decrease_gives_negative_return_premium() =>
        Assert.Equal(-164.38m, ProRata.Amount(1200m - 1800m, D("2026-12-28"), D("2026-04-07"), D("2027-04-06")));

    [Theory]
    [Trait("Criterion", "Property-4-5")]
    [InlineData("2026-04-07", 1200.00)]
    [InlineData("2027-04-07", 1200.00)]
    [InlineData("2026-01-31", 987.65)]
    public void Property_full_refund_at_start_and_refund_never_exceeds_premium(string start, decimal premium)
    {
        var termStart = D(start);
        var termEnd = Term.EndFor(termStart);
        Assert.Equal(premium, ProRata.Refund(premium, termStart, termStart, termEnd));

        for (var day = termStart; day <= termEnd; day = day.AddDays(1))
        {
            var refund = ProRata.Refund(premium, day, termStart, termEnd);
            Assert.InRange(refund, 0.01m, premium);
        }
    }

    [Fact]
    [Trait("Criterion", "PRORATA-8")]
    public void PRORATA_8_9_10_effective_date_checks_in_order()
    {
        var start = D("2026-04-07"); var end = D("2027-04-06"); var latest = D("2027-01-10");

        Assert.Equal(ErrorCode.EFFECTIVE_DATE_IN_PAST,
            ProRata.ValidateEffectiveDate(D("2026-12-27"), D("2026-12-28"), start, end, start)?.Code);
        Assert.Equal(ErrorCode.EFFECTIVE_DATE_OUT_OF_TERM,
            ProRata.ValidateEffectiveDate(D("2027-04-07"), D("2026-12-28"), start, end, start)?.Code);
        Assert.Equal(ErrorCode.EFFECTIVE_DATE_BEFORE_LATEST_VERSION,
            ProRata.ValidateEffectiveDate(D("2027-01-05"), D("2026-12-28"), start, end, latest)?.Code);
        Assert.Null(ProRata.ValidateEffectiveDate(D("2026-12-28"), D("2026-12-28"), start, end, start));
        Assert.Null(ProRata.ValidateEffectiveDate(end, D("2026-12-28"), start, end, start));
    }
}
