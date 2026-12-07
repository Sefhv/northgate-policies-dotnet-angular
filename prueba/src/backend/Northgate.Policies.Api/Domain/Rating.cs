using System.Globalization;
using Northgate.Policies.Api.Http.Errors;

namespace Northgate.Policies.Api.Domain;

/// <summary>Premium rating rules (requirement RATE).</summary>
public static class Rating
{
    public const decimal MinInsuredValue = 10_000m;
    public const decimal MaxInsuredValue = 2_000_000m;
    public const decimal LoadingThreshold = 500_000m;
    public const decimal LoadingFactor = 1.10m;
    public const decimal MinimumPremium = 150m;

    /// <summary>
    /// Validates an insured value (RATE-6, RATE-8). Returns null when it is valid.
    /// </summary>
    public static FieldError? ValidateInsuredValue(decimal? insuredValue, string field = "insuredValue")
    {
        if (insuredValue is not { } value)
            return new FieldError(field, ErrorCode.VALIDATION_FAILED, "The insured value is required.");
        if (!Money.HasAtMostTwoDecimals(value))
            return new FieldError(field, ErrorCode.VALIDATION_FAILED, "The insured value can have at most 2 decimals.");
        if (value < MinInsuredValue || value > MaxInsuredValue)
            return new FieldError(field, ErrorCode.INSURED_VALUE_OUT_OF_RANGE, string.Create(CultureInfo.InvariantCulture,
                $"The insured value must be between {MinInsuredValue:N2} and {MaxInsuredValue:N2}."));
        return null;
    }

    /// <summary>
    /// Annual premium = insured value / 1,000 × rate; +10% above 500,000; minimum 150.00;
    /// rounded once at the end (RATE-1..4). The insured value must already be valid.
    /// </summary>
    public static decimal AnnualPremium(decimal insuredValue, decimal ratePerThousand)
    {
        if (ValidateInsuredValue(insuredValue) is not null)
            throw new ArgumentOutOfRangeException(nameof(insuredValue), insuredValue, "Validate the insured value first.");

        var amount = insuredValue / 1000m * ratePerThousand;            // RATE-1
        if (insuredValue > LoadingThreshold) amount *= LoadingFactor;   // RATE-2, strictly greater
        if (amount < MinimumPremium) amount = MinimumPremium;           // RATE-3
        return Money.Round(amount);                                     // RATE-4
    }
}
