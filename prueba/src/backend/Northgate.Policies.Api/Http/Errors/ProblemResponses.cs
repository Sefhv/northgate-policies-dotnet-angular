using System.Text.Json;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace Northgate.Policies.Api.Http.Errors;

/// <summary>Builds and writes the one Problem Details shape of the Policy_API (NFR2-1).</summary>
public static class ProblemResponses
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public static ProblemDetails Build(HttpContext http, ErrorCode code, string detail, IReadOnlyList<FieldError>? fields = null)
    {
        var info = ErrorCatalog.Get(code);
        var problem = new ProblemDetails { Type = info.Type, Title = info.Title, Status = info.Status, Detail = detail };
        problem.Extensions["errorCode"] = code.ToString();
        problem.Extensions["traceId"] = http.TraceIdentifier;
        if (fields is { Count: > 0 })
        {
            problem.Extensions["errors"] = fields
                .GroupBy(f => f.Field)
                .ToDictionary(g => g.Key, g => g.Select(f => new { errorCode = f.Code.ToString(), message = f.Message }).ToArray());
        }
        return problem;
    }

    public static Task WriteAsync(HttpContext http, ProblemDetails problem)
    {
        http.Response.StatusCode = problem.Status ?? 500;
        return http.Response.WriteAsJsonAsync(problem, Json, "application/problem+json");
    }
}

/// <summary>Action result used by the model-state factory, so binding errors use the same writer.</summary>
public sealed class ProblemResult(ProblemDetails problem) : IActionResult
{
    public Task ExecuteResultAsync(ActionContext context) => ProblemResponses.WriteAsync(context.HttpContext, problem);
}

/// <summary>Turns every exception into Problem Details; unknown exceptions never leak details (NFR2-4).</summary>
public sealed class ProblemDetailsExceptionHandler(ILogger<ProblemDetailsExceptionHandler> logger) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext http, Exception exception, CancellationToken cancellationToken)
    {
        ProblemDetails problem;
        switch (exception)
        {
            case DomainException domain:
                problem = ProblemResponses.Build(http, domain.Code, domain.Detail, domain.FieldErrors);
                break;
            case DbUpdateException { InnerException: SqliteException sqlite } when sqlite.Message.Contains(nameof(ErrorCode.MOVEMENT_IMMUTABLE)):
                problem = ProblemResponses.Build(http, ErrorCode.MOVEMENT_IMMUTABLE, "Recorded premium movements and versions cannot be changed.");
                break;
            default:
                logger.LogError(exception, "Unhandled exception for correlation id {CorrelationId}", http.TraceIdentifier);
                problem = ProblemResponses.Build(http, ErrorCode.INTERNAL_ERROR,
                    "An unexpected error occurred. Quote the trace id to support.");
                break;
        }

        await ProblemResponses.WriteAsync(http, problem);
        return true;
    }
}

/// <summary>Binding and JSON errors become VALIDATION_FAILED with errors keyed by request field (NFR2-3, CONTRACT-4).</summary>
public static class InvalidModelStateResponse
{
    /// <summary>Name used by every action for its [FromBody] parameter.</summary>
    public const string BodyParameter = "body";

    public static IActionResult Create(ActionContext context)
    {
        var fields = context.ModelState
            .Where(e => e.Value is { Errors.Count: > 0 })
            .Select(e => Normalise(e.Key))
            .Distinct()
            .ToList();

        // A body-level entry only matters when no specific field was reported.
        if (fields.Count > 1) fields.Remove(BodyParameter);
        if (fields.Count == 0) fields.Add(BodyParameter);

        var errors = fields
            .Select(f => new FieldError(f, ErrorCode.VALIDATION_FAILED,
                f == BodyParameter ? "The request body is missing or is not valid JSON." : $"The value of '{f}' is not valid."))
            .ToList();

        var problem = ProblemResponses.Build(context.HttpContext, ErrorCode.VALIDATION_FAILED, "One or more fields are invalid.", errors);
        return new ProblemResult(problem);
    }

    private static string Normalise(string key)
    {
        if (string.IsNullOrEmpty(key) || key == BodyParameter || key == "$") return BodyParameter;
        if (key.StartsWith("$.", StringComparison.Ordinal)) key = key[2..];
        if (key.StartsWith(BodyParameter + ".", StringComparison.OrdinalIgnoreCase)) key = key[(BodyParameter.Length + 1)..];
        return char.ToLowerInvariant(key[0]) + key[1..];
    }
}
