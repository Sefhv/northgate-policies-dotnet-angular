using Northgate.Policies.Api.Domain;
using Northgate.Policies.Api.Http.Errors;

namespace Northgate.Policies.Tests.Domain;

public class RatingTests
{
    public static readonly TheoryData<string, decimal> Rates = new()
    {
        { "Office", 1.20m }, { "Retail shop", 2.10m }, { "Restaurant", 3.40m }, { "Workshop", 4.50m },
    };

    [Theory]
    [Trait("Criterion", "RATE-2")]
    [InlineData(600_000, 3.40, 2244.00)]   // Restaurant, loading applies
    [InlineData(500_000, 4.50, 2250.00)]   // Workshop, exactly 500,000: no loading
    [InlineData(2_000_000, 4.50, 9900.00)] // Workshop, maximum value
    [InlineData(266_666.67, 4.50, 1200.00)]
    [InlineData(400_000, 4.50, 1800.00)]
    public void RATE_1_2_annual_premium_examples(decimal insuredValue, decimal rate, decimal expected) =>
        Assert.Equal(expected, Rating.AnnualPremium(insuredValue, rate));

    [Theory]
    [Trait("Criterion", "RATE-3")]
    [InlineData(100_000, 1.20)]
    [InlineData(10_000, 1.20)]
    [InlineData(110_000, 1.20)]
    public void RATE_3_minimum_premium_is_150(decimal insuredValue, decimal rate) =>
        Assert.Equal(150.00m, Rating.AnnualPremium(insuredValue, rate));

    [Fact]
    [Trait("Criterion", "RATE-4")]
    public void RATE_4_rounds_half_away_from_zero_once()
    {
        // 123,456.78 / 1000 × 2.10 = 259.259238 → 259.26
        Assert.Equal(259.26m, Rating.AnnualPremium(123_456.78m, 2.10m));
        Assert.Equal("2244.00", Rating.AnnualPremium(600_000m, 3.40m).ToString(System.Globalization.CultureInfo.InvariantCulture));
    }

    [Theory]
    [Trait("Criterion", "RATE-6")]
    [InlineData(9_999.99)]
    [InlineData(2_000_000.01)]
    public void RATE_6_out_of_range_is_rejected(decimal insuredValue)
    {
        var previous = System.Globalization.CultureInfo.CurrentCulture;
        System.Globalization.CultureInfo.CurrentCulture = new System.Globalization.CultureInfo("es-ES");
        try
        {
            var error = Rating.ValidateInsuredValue(insuredValue);
            Assert.Equal(ErrorCode.INSURED_VALUE_OUT_OF_RANGE, error?.Code);
            Assert.Equal("insuredValue", error?.Field);
            // The message must not depend on the server's culture.
            Assert.Equal("The insured value must be between 10,000.00 and 2,000,000.00.", error?.Message);
        }
        finally
        {
            System.Globalization.CultureInfo.CurrentCulture = previous;
        }
    }

    [Theory]
    [Trait("Criterion", "RATE-6")]
    [InlineData(10_000)]
    [InlineData(2_000_000)]
    public void RATE_6_boundaries_are_accepted(decimal insuredValue) =>
        Assert.Null(Rating.ValidateInsuredValue(insuredValue));

    [Fact]
    [Trait("Criterion", "RATE-8")]
    public void RATE_8_missing_or_more_than_two_decimals_is_validation_failed()
    {
        Assert.Equal(ErrorCode.VALIDATION_FAILED, Rating.ValidateInsuredValue(null)?.Code);
        Assert.Equal(ErrorCode.VALIDATION_FAILED, Rating.ValidateInsuredValue(100_000.001m)?.Code);
    }

    [Theory]
    [Trait("Criterion", "Property-1-2")]
    [MemberData(nameof(Rates))]
    public void Property_premium_is_at_least_150_has_two_decimals_and_never_decreases(string _, decimal rate)
    {
        var previous = 0m;
        for (var value = 10_000m; value <= 2_000_000m; value += 7_919.37m)
        {
            var premium = Rating.AnnualPremium(Math.Round(value, 2), rate);
            Assert.True(premium >= 150m);
            Assert.True(Money.HasAtMostTwoDecimals(premium));
            Assert.True(premium >= previous, $"premium decreased at {value}");
            previous = premium;
        }
    }

    [Theory]
    [Trait("Criterion", "Property-3")]
    [MemberData(nameof(Rates))]
    public void Property_loading_starts_strictly_above_500000(string _, decimal rate)
    {
        Assert.Equal(Money.Round(500m * rate), Rating.AnnualPremium(500_000m, rate));
        Assert.Equal(Money.Round(500.00001m * rate * 1.10m), Rating.AnnualPremium(500_000.01m, rate));
    }
}
