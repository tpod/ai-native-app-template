using AppTemplate.Api.Actions.Lists;
using AppTemplate.Api.Actions.Validation;
using AppTemplate.Domain.Agents;
using FluentValidation;

namespace AppTemplate.Api.Features.Agents;

public sealed class CreateAgentConnectionInputValidator : AbstractValidator<CreateAgentConnectionInput>
{
    public CreateAgentConnectionInputValidator()
    {
        RuleFor(x => x.Name).MustBeValid(AgentName.Create);
        RuleFor(x => x.Permissions).MustBeValid(AgentPermissions.Create);
    }
}

public sealed class UpdateAgentConnectionInputValidator : AbstractValidator<UpdateAgentConnectionInput>
{
    public UpdateAgentConnectionInputValidator()
    {
        RuleFor(x => x.ConnectionId).NotEmpty().WithSuggestion(AgentSuggestions.Id);
        RuleFor(x => x.Name).MustBeValid(AgentName.Create);
        RuleFor(x => x.Permissions).MustBeValid(AgentPermissions.Create);
    }
}

public sealed class DisconnectAgentConnectionInputValidator : AbstractValidator<DisconnectAgentConnectionInput>
{
    public DisconnectAgentConnectionInputValidator() => RuleFor(x => x.ConnectionId).NotEmpty().WithSuggestion(AgentSuggestions.Id);
}

public sealed class ListAgentConnectionsInputValidator : ListInputValidator<ListAgentConnectionsInput, AgentConnectionSort>;

public sealed class ListAllAgentConnectionsInputValidator : ListInputValidator<ListAllAgentConnectionsInput, AgentConnectionSort>;

internal static class AgentSuggestions
{
    public const string Id = "Use an id returned by list_agent_connections.";
}
