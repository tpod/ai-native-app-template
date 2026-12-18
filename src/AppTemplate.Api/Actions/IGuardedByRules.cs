using AppTemplate.Domain.Common.Rules;

namespace AppTemplate.Api.Actions;

/// <summary>
/// Implemented by an action that business rules guard. Lists every rule the action can meet, so the catalogue, the tool
/// description and the coverage tests know them. The rules themselves are evaluated and enforced by the aggregate.
/// </summary>
/// <remarks>
/// Enforcing a rule that is missing here fails the call as <c>internal.unexpected</c>. With a hard rule, <c>Load</c> or
/// <c>Apply</c> must declare <see cref="RuleBlocked"/> among its errors.
/// </remarks>
public interface IGuardedByRules
{
    static abstract IReadOnlyList<BusinessRule> Rules { get; }
}
