using System.Globalization;
using Northgate.Policies.Api.Domain;

namespace Northgate.Policies.Api.Features.Quotes;

/// <summary>
/// Review_Rule configuration (sbp-r07-quote-review). Read once at startup; invalid values stop the API (R07-RULE-6).
/// </summary>
public sealed class ReviewRuleOptions
{
    public const string Section = "ReviewRule";
    public const decimal DefaultGeneralThreshold = 1_000_000m;
    public const decimal DefaultHighRiskThreshold = 250_000m;
    public static readonly IReadOnlyList<string> DefaultHighRiskBusinessTypes = ["Restaurant", "Workshop"];

    public decimal GeneralThreshold { get; init; } = DefaultGeneralThreshold;
    public decimal HighRiskThreshold { get; init; } = DefaultHighRiskThreshold;
    public IReadOnlyList<string> HighRiskBusinessTypes { get; init; } = DefaultHighRiskBusinessTypes;

    /// <summary>
    /// Missing keys take their defaults (R07-RULE-7). HighRiskBusinessTypes is empty when it is set to an
    /// empty array in JSON or to an empty string (e.g. an override); then only the general condition applies.
    /// </summary>
    public static ReviewRuleOptions Load(IConfiguration configuration, IReadOnlyCollection<string> knownBusinessTypes)
    {
        var section = configuration.GetSection(Section);
        return new ReviewRuleOptions
        {
            GeneralThreshold = ReadThreshold(section, nameof(GeneralThreshold), DefaultGeneralThreshold),
            HighRiskThreshold = ReadThreshold(section, nameof(HighRiskThreshold), DefaultHighRiskThreshold),
            HighRiskBusinessTypes = ReadTypes(configuration, section, knownBusinessTypes),
        };
    }

    private static decimal ReadThreshold(IConfigurationSection section, string key, decimal fallback)
    {
        var raw = section[key];
        if (raw is null) return fallback;
        if (!decimal.TryParse(raw, NumberStyles.Number, CultureInfo.InvariantCulture, out var value) || value < 0)
            throw Invalid($"{Section}:{key}", raw, "must be a non-negative number");
        return value;
    }

    private static IReadOnlyList<string> ReadTypes(IConfiguration root, IConfigurationSection section, IReadOnlyCollection<string> known)
    {
        var key = $"{Section}:{nameof(HighRiskBusinessTypes)}";
        var typesSection = section.GetSection(nameof(HighRiskBusinessTypes));
        var children = typesSection.GetChildren().ToList();

        if (typesSection.Value == string.Empty) return [];
        if (children.Count == 0)
            return root.AsEnumerable().Any(kv => string.Equals(kv.Key, key, StringComparison.OrdinalIgnoreCase))
                ? []
                : DefaultHighRiskBusinessTypes;

        foreach (var child in children.Where(c => !known.Contains(c.Value ?? string.Empty)))
            throw Invalid(child.Path, child.Value ?? string.Empty, $"must be one of: {string.Join(", ", known)}");
        return children.Select(c => c.Value!).Distinct().ToList();
    }

    private static InvalidOperationException Invalid(string key, string value, string rule) =>
        new($"Invalid configuration {key} = '{value}': {rule}.");
}

/// <summary>Evaluates the Review_Rule for a new quote (R07-RULE-1..4). Comparisons are strictly greater.</summary>
public static class ReviewRule
{
    public const string GeneralThresholdExceeded = "GENERAL_THRESHOLD_EXCEEDED";
    public const string HighRiskThresholdExceeded = "HIGH_RISK_THRESHOLD_EXCEEDED";

    public static IReadOnlyList<ReviewReason> Evaluate(ReviewRuleOptions rule, string businessType, decimal insuredValue)
    {
        var reasons = new List<ReviewReason>();
        if (insuredValue > rule.GeneralThreshold)
        {
            reasons.Add(new ReviewReason
            {
                Code = GeneralThresholdExceeded,
                Threshold = Money.Round(rule.GeneralThreshold),
                Text = $"Insured value {Format(insuredValue)} is above the general review threshold of {Format(rule.GeneralThreshold)}.",
            });
        }
        if (rule.HighRiskBusinessTypes.Contains(businessType) && insuredValue > rule.HighRiskThreshold)
        {
            reasons.Add(new ReviewReason
            {
                Code = HighRiskThresholdExceeded,
                Threshold = Money.Round(rule.HighRiskThreshold),
                Text = $"{businessType} is a high-risk business type and insured value {Format(insuredValue)} is above {Format(rule.HighRiskThreshold)}.",
            });
        }
        return reasons;
    }

    private static string Format(decimal amount) => amount.ToString("N2", CultureInfo.InvariantCulture);
}
