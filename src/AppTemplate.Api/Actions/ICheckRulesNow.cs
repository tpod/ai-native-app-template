using AppTemplate.Domain.Common;
using AppTemplate.Domain.Common.Rules;

namespace AppTemplate.Api.Actions;

/// <summary>
/// Implemented by a guarded action whose rules can be evaluated before anyone tries it, so <c>check_rules</c> can show
/// what applies now.
/// </summary>
/// <typeparam name="TSubject">
/// The aggregate the question is asked about. Usually the one the action changes, but not always: the rules for logging
/// a call are asked about the person being called.
/// </typeparam>
public interface ICheckRulesNow<TSubject> : IGuardedByRules where TSubject : IAggregateRoot
{
    /// <summary>
    /// Loads the facts and calls the same aggregate check the action enforces. Leave out a rule that needs the action's
    /// input; it is reported as depending on input.
    /// </summary>
    /// <returns>The check, or null when the subject does not exist.</returns>
    Task<RuleCheck?> CheckNow(Guid subjectId, ActionContext ctx);
}
