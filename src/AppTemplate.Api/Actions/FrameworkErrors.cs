using AppTemplate.Domain.Common;
using AppTemplate.Domain.Common.Rules;

namespace AppTemplate.Api.Actions;

[Error("preview.token_invalid", ErrorKind.BadRequest, "Preview token invalid")]
public sealed record PreviewTokenInvalid : AppError
{
    public override string Message => "The preview token is malformed or its signature does not verify.";
    public override string Suggestion => "Pass the previewToken exactly as returned by the preview call.";
}

[Error("preview.token_mismatch", ErrorKind.Precondition, "Preview token does not match request")]
public sealed record PreviewTokenMismatch(string? Expected, string? Actual) : AppError
{
    /// <summary>Someone else made the preview. It names neither user.</summary>
    public static PreviewTokenMismatch OtherUser() => new(null, null);

    public override string Message => Expected is null
        ? "The preview was made by a different user."
        : $"The preview token was issued for '{Expected}' but the request is for '{Actual}'.";

    public override string Suggestion => Expected is null
        ? "Request a new preview and execute that one."
        : "Execute with the same action and input that were previewed.";

    public override object? Details => Expected is null ? null : new { expected = Expected, actual = Actual };
}

[Error("preview.expired", ErrorKind.Precondition, "Preview expired")]
public sealed record PreviewExpired(DateTimeOffset ExpiredAt) : AppError
{
    public override string Message => $"The preview expired at {ExpiredAt:O}.";
    public override string Suggestion => "Request a new preview and execute it before it expires.";
    public override object? Details => new { expiredAt = ExpiredAt };
}

[Error("preview.stale", ErrorKind.Precondition, "Preview is stale")]
public sealed record PreviewStale(string Action, string Reason, object? Cause) : AppError
{
    public override string Message => $"The preview for '{Action}' is stale: {Reason}.";
    public override string Suggestion => $"Call preview_{Action} again and review the new preview.";
    public override object? Details => new { action = Action, reason = Reason, cause = Cause };
}

[Error("preview.already_executed", ErrorKind.Conflict, "Preview already executed")]
public sealed record PreviewAlreadyExecuted(string Action) : AppError
{
    public override string Message => $"The preview for '{Action}' was already executed.";
    public override string Suggestion => "Do not retry; query the resource to confirm the earlier result.";
    public override object? Details => new { action = Action };
}

/// <summary>
/// The execute breaks soft rules and does not acknowledge them all with a reason. Nothing was saved, so the same token
/// still works. Returned to in-process code whatever it acknowledges: overriding a rule is not its decision.
/// </summary>
[Error("rule.acknowledgement_required", ErrorKind.Precondition, "A business rule needs an acknowledgement")]
public sealed record RuleAcknowledgementRequired(IReadOnlyList<RuleFinding> Findings, bool InProcess) : AppError
{
    public override string Message => string.Join(" ", Findings.Select(f => f.Message));

    public override string Suggestion => InProcess
        ? "In-process code cannot override a business rule. Try again after retryAfter, or leave the decision to a person."
        : "If the user accepts breaking the rule, execute again with the same previewToken, "
            + $"acknowledgedRules: [{string.Join(", ", Findings.Select(f => $"\"{f.Rule.Id}\"").Distinct(StringComparer.Ordinal))}] and a reason.";

    public override object? Details => new { rules = Findings.Select(BrokenRule.From).ToList(), retryAfter = RetryAfter };

    /// <summary>When no broken rule needs an acknowledgement any more, or null when that is not known.</summary>
    public DateTimeOffset? RetryAfter => BrokenRule.RetryAfterAll(Findings);
}

[Error("request.malformed",ErrorKind.BadRequest, "Request malformed")]
public sealed record RequestMalformed(string Detail, string? Path) : AppError
{
    public override string Message => Detail;
    public override string Suggestion => "Fix the request body or parameters and send it again.";
    public override object? Details => new { path = Path };
}

[Error("request.not_found", ErrorKind.NotFound, "Resource not found")]
public sealed record RequestNotFound(string Path) : AppError
{
    public override string Message => $"No endpoint exists at '{Path}'.";
    public override string Suggestion => "Check the path and HTTP method against the API description.";
    public override object? Details => new { path = Path };
}

[Error("request.forbidden_origin", ErrorKind.Forbidden, "Origin not allowed")]
public sealed record RequestForbiddenOrigin(string Origin) : AppError
{
    public override string Message => $"Browser requests from origin '{Origin}' are not allowed.";
    public override string Suggestion =>
        "If this origin is trusted, the server operator must add it to the Security:AllowedOrigins configuration. "
        + "Agents and command-line clients send no Origin header and are not affected.";
    public override object? Details => new { origin = Origin };
}

[Error("internal.unexpected", ErrorKind.Unexpected, "Unexpected error")]
public sealed record InternalUnexpected : AppError
{
    public override string Message => "An unexpected error occurred.";
    public override string Suggestion => "This is not caused by your input. Report the traceId; retrying may not help.";
}
