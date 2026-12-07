using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.EntityFrameworkCore;

namespace Northgate.Policies.Tests.Support;

/// <summary>Shortcuts for the policy endpoints (EP-04 … EP-07).</summary>
public static class PolicyHelpers
{
    public static string Iso(this DateOnly date) => date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    public static Task<HttpResponseMessage> IssueAsync(this HttpClient client, string quoteId) =>
        client.PostAsJsonAsync("/api/policies", new { quoteId });

    /// <summary>Issues a quote and returns the EP-04 body; fails the test when it is rejected.</summary>
    public static async Task<JsonElement> IssueOkAsync(this HttpClient client, string quoteId)
    {
        var response = await client.IssueAsync(quoteId);
        var json = await response.ReadJsonAsync();
        Assert.True(response.StatusCode == HttpStatusCode.Created, json.ToString());
        return json;
    }

    /// <summary>Approves the quote when it is PendingReview (R07), so any insured value can be issued.</summary>
    public static async Task ApproveIfPendingAsync(this HttpClient client, JsonElement quote)
    {
        if (quote.Str("status") != "PendingReview") return;
        var response = await client.PostAsync($"/api/quotes/{quote.Str("id")}/approve", null);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    /// <summary>
    /// Creates (and approves if needed) a quote with today = start, issues it, and returns the policy number.
    /// The clock is left on <paramref name="start"/>; callers then move it to the test's "today".
    /// </summary>
    public static async Task<string> IssuePolicyAsync(this ApiFactory api, HttpClient client, string businessType,
        decimal insuredValue, DateOnly start, string businessName = "Casa Lola")
    {
        api.SetToday(start);
        var quote = await client.CreateQuoteAsync(businessType, insuredValue, start.Iso(), businessName);
        await client.ApproveIfPendingAsync(quote);
        var policy = await client.IssueOkAsync(quote.Str("id"));
        return policy.Str("policyNumber");
    }

    public static Task<HttpResponseMessage> EndorseAsync(this HttpClient client, string policyNumber, decimal? insuredValue,
        string? effectiveDate, string? reason = "Customer added new equipment") =>
        client.PostAsJsonAsync($"/api/policies/{policyNumber}/endorsements", new { insuredValue, effectiveDate, reason });

    public static Task<HttpResponseMessage> CancelAsync(this HttpClient client, string policyNumber, string? effectiveDate,
        string? reason = "Business closed") =>
        client.PostAsJsonAsync($"/api/policies/{policyNumber}/cancellation", new { effectiveDate, reason });

    public static async Task<JsonElement> GetPolicyAsync(this HttpClient client, string policyNumber)
    {
        var response = await client.GetAsync($"/api/policies/{policyNumber}");
        var json = await response.ReadJsonAsync();
        Assert.True(response.StatusCode == HttpStatusCode.OK, json.ToString());
        return json;
    }

    /// <summary>Policy state as stored: (versions, movements, cancellation date, current premium).</summary>
    public static (int Versions, int Movements, DateOnly? Cancellation, decimal Premium) Snapshot(this ApiFactory api, string policyNumber) =>
        api.WithDb(db =>
        {
            var p = db.Policies.AsNoTracking().Include(x => x.Versions).Include(x => x.Movements).Single(x => x.PolicyNumber == policyNumber);
            return (p.Versions.Count, p.Movements.Count, p.CancellationEffectiveDate, p.CurrentAnnualPremium);
        });

    /// <summary>JSON with object keys sorted, numbers kept as written; used to compare whole bodies.</summary>
    public static string Canonical(JsonNode? node) => node switch
    {
        JsonObject o => "{" + string.Join(",", o.OrderBy(p => p.Key, StringComparer.Ordinal)
            .Select(p => JsonSerializer.Serialize(p.Key) + ":" + Canonical(p.Value))) + "}",
        JsonArray a => "[" + string.Join(",", a.Select(Canonical)) + "]",
        null => "null",
        _ => node.ToJsonString(),
    };
}
