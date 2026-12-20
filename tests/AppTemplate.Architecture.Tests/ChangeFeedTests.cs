using AppTemplate.Api.Actions;
using AppTemplate.Api.Data;
using Mono.Cecil;
using Shouldly;

namespace AppTemplate.Architecture.Tests;

/// <summary>
/// The change feed reads every row, whoever may see it. Only the live updates may use it, because they filter each row
/// per user; anything else reads history through <c>get_history</c>.
/// </summary>
public sealed class ChangeFeedTests
{
    [Fact]
    public void ChangeFeedStore_IsReadOnlyByLiveUpdates()
    {
        using var module = ModuleDefinition.ReadModule(typeof(ActionRegistryOptions).Assembly.Location);

        var callers = module.GetTypes()
            .SelectMany(type => type.Methods.Where(m => m.HasBody).Select(method => (Top: TopOf(type), method)))
            .Where(x => x.Top.Name != nameof(ChangeFeedStore))
            .Where(x => x.method.Body.Instructions.Any(i => i.Operand is MethodReference target && target.DeclaringType.Name == nameof(ChangeFeedStore)))
            .Select(x => x.Top.FullName)
            .Distinct()
            .ToList();

        callers.ShouldNotBeEmpty("The poller and the stream read the feed; the guard must see those calls.");
        callers.ShouldAllBe(name => name.StartsWith("AppTemplate.Api.Actions.LiveUpdates.", StringComparison.Ordinal));
    }

    private static TypeDefinition TopOf(TypeDefinition type) => type.DeclaringType is null ? type : TopOf(type.DeclaringType);
}
