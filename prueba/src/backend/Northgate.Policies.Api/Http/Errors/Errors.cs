namespace Northgate.Policies.Api.Http.Errors;

/// <summary>Closed list of Error_Codes (NFR2-2). Names are the wire values.</summary>
public enum ErrorCode
{
    VALIDATION_FAILED,
    BUSINESS_NAME_REQUIRED,
    BUSINESS_TYPE_INVALID,
    AGENT_ID_REQUIRED,
    INSURED_VALUE_OUT_OF_RANGE,
    START_DATE_OUT_OF_RANGE,
    EFFECTIVE_DATE_IN_PAST,
    EFFECTIVE_DATE_OUT_OF_TERM,
    EFFECTIVE_DATE_BEFORE_LATEST_VERSION,
    POLICY_NOT_FOUND,
    QUOTE_NOT_FOUND,
    QUOTE_EXPIRED,
    QUOTE_START_DATE_PASSED,
    QUOTE_ALREADY_ISSUED,
    QUOTE_PENDING_REVIEW,
    QUOTE_NOT_PENDING_REVIEW,
    CANCELLATION_SCHEDULED,
    POLICY_NOT_ACTIVE,
    MOVEMENT_IMMUTABLE,
    INTERNAL_ERROR,
}

public sealed record ErrorInfo(int Status, string Title, string Type);

/// <summary>Single source of truth: Error_Code → HTTP status, title and type URI (NFR2-1, NFR2-2).</summary>
public static class ErrorCatalog
{
    private const string TypeBase = "https://northgate.example/errors/";

    private static readonly Dictionary<ErrorCode, (int Status, string Title)> Entries = new()
    {
        [ErrorCode.VALIDATION_FAILED] = (400, "Validation failed"),
        [ErrorCode.BUSINESS_NAME_REQUIRED] = (400, "Business name is required"),
        [ErrorCode.BUSINESS_TYPE_INVALID] = (400, "Business type is not valid"),
        [ErrorCode.AGENT_ID_REQUIRED] = (400, "Agent id is required"),
        [ErrorCode.INSURED_VALUE_OUT_OF_RANGE] = (422, "Insured value is out of range"),
        [ErrorCode.START_DATE_OUT_OF_RANGE] = (422, "Start date is out of range"),
        [ErrorCode.EFFECTIVE_DATE_IN_PAST] = (422, "Effective date is in the past"),
        [ErrorCode.EFFECTIVE_DATE_OUT_OF_TERM] = (422, "Effective date is outside the term"),
        [ErrorCode.EFFECTIVE_DATE_BEFORE_LATEST_VERSION] = (422, "Effective date is before the latest version"),
        [ErrorCode.POLICY_NOT_FOUND] = (404, "Policy not found"),
        [ErrorCode.QUOTE_NOT_FOUND] = (404, "Quote not found"),
        [ErrorCode.QUOTE_EXPIRED] = (409, "Quote expired"),
        [ErrorCode.QUOTE_START_DATE_PASSED] = (409, "Quote start date has passed"),
        [ErrorCode.QUOTE_ALREADY_ISSUED] = (409, "Quote already issued"),
        [ErrorCode.QUOTE_PENDING_REVIEW] = (409, "Quote is pending review"),
        [ErrorCode.QUOTE_NOT_PENDING_REVIEW] = (409, "Quote is not pending review"),
        [ErrorCode.CANCELLATION_SCHEDULED] = (409, "Cancellation is scheduled"),
        [ErrorCode.POLICY_NOT_ACTIVE] = (409, "Policy is not active"),
        [ErrorCode.MOVEMENT_IMMUTABLE] = (409, "Premium movements cannot be changed"),
        [ErrorCode.INTERNAL_ERROR] = (500, "Unexpected error"),
    };

    public static ErrorInfo Get(ErrorCode code)
    {
        var (status, title) = Entries[code];
        return new ErrorInfo(status, title, TypeBase + code.ToString().ToLowerInvariant().Replace('_', '-'));
    }

    public static IEnumerable<ErrorCode> Codes => Entries.Keys;
}

/// <summary>A failure attached to one request field (NFR2-3).</summary>
public sealed record FieldError(string Field, ErrorCode Code, string Message);

/// <summary>The only way the Policy_API reports a rejected request.</summary>
public sealed class DomainException : Exception
{
    private DomainException(ErrorCode code, string detail, IReadOnlyList<FieldError> fieldErrors)
        : base($"{code}: {detail}")
    {
        Code = code;
        Detail = detail;
        FieldErrors = fieldErrors;
    }

    public ErrorCode Code { get; }
    public string Detail { get; }
    public IReadOnlyList<FieldError> FieldErrors { get; }

    public static DomainException For(ErrorCode code, string? detail = null) =>
        new(code, detail ?? ErrorCatalog.Get(code).Title + ".", []);

    /// <summary>
    /// One failing field: that field's own code and status. Two or more fields: VALIDATION_FAILED (NFR2-3).
    /// </summary>
    public static DomainException FromFields(IReadOnlyList<FieldError> errors)
    {
        if (errors.Count == 0) throw new ArgumentException("At least one field error is required.", nameof(errors));
        var distinctFields = errors.Select(e => e.Field).Distinct().Count();
        return distinctFields == 1
            ? new DomainException(errors[0].Code, errors[0].Message, errors)
            : new DomainException(ErrorCode.VALIDATION_FAILED, "One or more fields are invalid.", errors);
    }

    /// <summary>Throws when there is at least one field error.</summary>
    public static void ThrowIfAny(IReadOnlyList<FieldError> errors)
    {
        if (errors.Count > 0) throw FromFields(errors);
    }
}
