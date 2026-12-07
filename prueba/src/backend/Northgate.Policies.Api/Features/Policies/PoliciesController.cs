using Microsoft.AspNetCore.Mvc;

namespace Northgate.Policies.Api.Features.Policies;

[ApiController]
[Route("api")]
public sealed class PoliciesController(PolicyService policies, PolicySearch search) : ControllerBase
{
    /// <summary>EP-04: issue a policy from a quote (R02).</summary>
    [HttpPost("policies")]
    public async Task<IActionResult> Issue([FromBody] IssuePolicyRequest body, CancellationToken ct)
    {
        var policy = await policies.IssueAsync(body, ct);
        return Created($"/api/policies/{policy.PolicyNumber}", policy);
    }

    /// <summary>EP-05: endorse the insured value (R03).</summary>
    [HttpPost("policies/{policyNumber}/endorsements")]
    public async Task<IActionResult> Endorse(string policyNumber, [FromBody] EndorsePolicyRequest body, CancellationToken ct)
    {
        var result = await policies.EndorseAsync(policyNumber, body, ct);
        return Created($"/api/policies/{policyNumber}", result);
    }

    /// <summary>EP-06: cancel immediately or on a future date (R04).</summary>
    [HttpPost("policies/{policyNumber}/cancellation")]
    public Task<CancellationResultDto> Cancel(string policyNumber, [FromBody] CancelPolicyRequest body, CancellationToken ct) =>
        policies.CancelAsync(policyNumber, body, ct);

    /// <summary>EP-07: policy with versions, movements and premium in force (R05).</summary>
    [HttpGet("policies/{policyNumber}")]
    public Task<PolicyDto> Get(string policyNumber, CancellationToken ct) => policies.GetAsync(policyNumber, ct);

    /// <summary>EP-08: search and paginate (R06). Parameters are strings so the service reports bad values by name.</summary>
    [HttpGet("policies")]
    public Task<PolicySearchResultDto> Search(
        [FromQuery] string? query, [FromQuery] string? status, [FromQuery] string? page, [FromQuery] string? pageSize,
        CancellationToken ct) =>
        search.SearchAsync(query, status, page, pageSize, ct);
}
