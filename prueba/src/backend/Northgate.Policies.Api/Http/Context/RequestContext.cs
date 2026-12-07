using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Mvc.Filters;
using Northgate.Policies.Api.Http.Errors;

namespace Northgate.Policies.Api.Http.Context;

public static class Headers
{
    public const string AgentId = "X-Agent-Id";
    public const string CorrelationId = "X-Correlation-Id";
}

/// <summary>Who is acting and which request this is (NFR1-1, NFR1-9).</summary>
public interface IRequestContext
{
    string AgentId { get; }
    string CorrelationId { get; }
}

public sealed class RequestContext(IHttpContextAccessor accessor) : IRequestContext
{
    public string AgentId => accessor.HttpContext?.Request.Headers[Headers.AgentId].ToString().Trim() ?? string.Empty;
    public string CorrelationId => accessor.HttpContext?.TraceIdentifier ?? string.Empty;
}

/// <summary>
/// Accepts a valid X-Correlation-Id or generates a UUID, echoes it, and uses it as traceId and log scope
/// (NFR1-8, NFR1-9). It never rejects or deduplicates a request (NFR1-10).
/// </summary>
public sealed class CorrelationIdMiddleware(RequestDelegate next, ILogger<CorrelationIdMiddleware> logger)
{
    private static readonly Regex ValidId = new("^[A-Za-z0-9._-]{1,64}$", RegexOptions.Compiled);

    public async Task InvokeAsync(HttpContext http)
    {
        var supplied = http.Request.Headers[Headers.CorrelationId].ToString();
        var id = ValidId.IsMatch(supplied) ? supplied : Guid.NewGuid().ToString();

        http.TraceIdentifier = id;
        http.Response.OnStarting(() =>
        {
            http.Response.Headers[Headers.CorrelationId] = id;
            return Task.CompletedTask;
        });

        using (logger.BeginScope(new Dictionary<string, object> { ["CorrelationId"] = id }))
        {
            await next(http);
        }
    }
}

/// <summary>
/// Requires X-Agent-Id (1 to 100 characters) on every POST (NFR1-11). Its order runs it before the
/// [ApiController] model-state filter (order -2000), so the agent check always comes first.
/// </summary>
public sealed class AgentIdFilter : IAsyncActionFilter, IOrderedFilter
{
    public const int MaxLength = 100;

    public int Order => -3000;

    public Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        if (HttpMethods.IsPost(context.HttpContext.Request.Method))
        {
            var agentId = context.HttpContext.Request.Headers[Headers.AgentId].ToString().Trim();
            if (agentId.Length is < 1 or > MaxLength)
                throw DomainException.For(ErrorCode.AGENT_ID_REQUIRED,
                    $"The {Headers.AgentId} header is required and must be 1 to {MaxLength} characters.");
        }
        return next();
    }
}
