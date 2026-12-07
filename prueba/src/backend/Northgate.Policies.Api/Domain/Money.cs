namespace Northgate.Policies.Api.Domain;

/// <summary>Money helpers. All amounts are euros with two decimals (Assumptions: Rounding).</summary>
public static class Money
{
    /// <summary>
    /// Rounds once to 2 decimals, half away from zero. Adding 0.00m forces scale 2,
    /// so the value always serialises with two decimals (CONTRACT-1).
    /// </summary>
    public static decimal Round(decimal amount) =>
        Math.Round(amount, 2, MidpointRounding.AwayFromZero) + 0.00m;

    public static long ToCents(decimal amount) => (long)(Round(amount) * 100m);

    public static decimal FromCents(long cents) => cents / 100m + 0.00m;

    public static bool HasAtMostTwoDecimals(decimal amount) => decimal.Round(amount, 2) == amount;
}
