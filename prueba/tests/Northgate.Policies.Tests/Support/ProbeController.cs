using Microsoft.AspNetCore.Mvc;
using Northgate.Policies.Api.Http.Context;
using Northgate.Policies.Api.Http.Errors;

namespace Northgate.Policies.Tests.Support;

public sealed record ProbeBody(string? Name, decimal? InsuredValue);

/// <summary>
/// Test-only endpoints (loaded only by <see cref="ApiFactory"/>) that exercise the shared pipeline
/// before any user-story endpoint exists.
/// </summary>
[ApiController]
[Route("api/_probe")]
public sealed class ProbeController(IRequestContext context) : ControllerBase
{
    [HttpPost("echo")]
    public object Echo([FromBody] ProbeBody body) =>
        new { agentId = context.AgentId, correlationId = context.CorrelationId, body.Name, body.InsuredValue };

    [HttpPost("fail/{code}")]
    public IActionResult Fail(ErrorCode code) => throw DomainException.For(code);

    [HttpPost("fields/{count:int}")]
    public IActionResult Fields(int count)
    {
        var errors = new List<FieldError>
        {
            new("insuredValue", ErrorCode.INSURED_VALUE_OUT_OF_RANGE, "out of range"),
            new("businessName", ErrorCode.BUSINESS_NAME_REQUIRED, "required"),
        };
        throw DomainException.FromFields(errors.Take(count).ToList());
    }

    [HttpGet("crash")]
    public IActionResult Crash() =>
        throw new InvalidOperationException(@"secret connection string at C:\data\policies.db");
}
