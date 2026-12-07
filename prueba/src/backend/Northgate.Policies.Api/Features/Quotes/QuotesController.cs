using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace Northgate.Policies.Api.Features.Quotes;

[ApiController]
[Route("api")]
public sealed class QuotesController(QuoteService quotes, ReviewRuleOptions rule) : ControllerBase
{
    /// <summary>EP-01: create a quote (R01).</summary>
    [HttpPost("quotes")]
    public async Task<IActionResult> Create([FromBody] CreateQuoteRequest body, CancellationToken ct)
    {
        var quote = await quotes.CreateAsync(body, ct);
        return Created($"/api/quotes/{quote.Id}", quote);
    }

    /// <summary>EP-02: read a quote with its status evaluated against today (R01).</summary>
    [HttpGet("quotes/{id}")]
    public Task<QuoteDto> Get(string id, CancellationToken ct) => quotes.GetAsync(id, ct);

    /// <summary>EP-03: approve a quote pending review (R07). The body is optional.</summary>
    [HttpPost("quotes/{id}/approve")]
    public Task<QuoteDto> Approve(string id,
        [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] ApproveQuoteRequest? body, CancellationToken ct) =>
        quotes.ApproveAsync(id, body, ct);

    /// <summary>EP-10: the Review_Rule currently loaded (R07-API-3).</summary>
    [HttpGet("review-rule")]
    public ReviewRuleDto GetReviewRule() => ReviewRuleDto.From(rule);
}
