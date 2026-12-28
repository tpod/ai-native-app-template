using System.Text.Json.Serialization;
using System.Text.Json.Nodes;
using AppTemplate.Api.Actions;
using AppTemplate.Api.Actions.Scheduling;
using AppTemplate.Api.Tests.Infrastructure;
using AppTemplate.Domain.Common;
using AppTemplate.Domain.Common.Rules;
using OneOf;
using OneOf.Types;
using Shouldly;

namespace AppTemplate.Api.Tests.Actions;

public sealed class ActionRegistryTests
{
    // ---- Sample domain ----

    public readonly record struct SampleId(Guid Value);

    public sealed class SampleAgg : AggregateRoot<SampleId>
    {
        public SampleAgg(SampleId id, string name)
        {
            Id = id;
            Name = name;
        }

        public string Name { get; set; }

        public bool Locked { get; init; }
    }

    [Error("sample.not_found", ErrorKind.NotFound, "Sample not found")]
    public sealed record SampleNotFound : AppError
    {
        public override string Message => "Sample does not exist.";
        public override string Suggestion => "Use another id.";
    }

    [Error("sample.locked", ErrorKind.Conflict, "Sample locked")]
    public sealed record SampleLocked : AppError
    {
        public override string Message => "Sample is locked.";
        public override string Suggestion => "Unlock it first.";
    }

    public sealed record Undeclared : AppError
    {
        public override string Message => "";
        public override string Suggestion => "";
    }

    public sealed record SampleInput(string Name);

    public readonly record struct SampleStructInput(string Name);

    public sealed class SampleClassInput
    {
        public string Name { get; init; } = "";
    }

    public sealed record SampleOutput(int Count);

    private static Task<OneOf<SampleAgg, SampleNotFound>> LoadOk(string name, ActionContext ctx)
        => Task.FromResult<OneOf<SampleAgg, SampleNotFound>>(new SampleAgg(new SampleId(ctx.NewId()), name));

    private static Task<OneOf<Success, SampleLocked>> ApplyOk() => Task.FromResult<OneOf<Success, SampleLocked>>(new Success());

    private static Task<OneOf<SampleOutput, SampleNotFound>> RunOk() => Task.FromResult<OneOf<SampleOutput, SampleNotFound>>(new SampleOutput(1));

    public abstract class SampleMutationBase : IMutation<SampleInput, SampleAgg>
    {
        public string Summarize(SampleAgg target, SampleInput input) => $"{target.Name} -> {input.Name}";

        public object ToResult(SampleAgg target) => target.Name;
    }

    // ---- Valid handlers ----

    [Action("sample_do", "Does it.", Permission = "sample.write")]
    public sealed class ValidMutation : IMutation<SampleInput, SampleAgg>
    {
        public Task<OneOf<SampleAgg, SampleNotFound>> Load(SampleInput input, ActionContext ctx)
            => input.Name == "missing"
                ? Task.FromResult<OneOf<SampleAgg, SampleNotFound>>(new SampleNotFound())
                : Task.FromResult<OneOf<SampleAgg, SampleNotFound>>(new SampleAgg(new SampleId(ctx.NewId()), "before") { Locked = input.Name == "locked" });

        public Task<OneOf<Success, SampleLocked>> Apply(SampleAgg target, SampleInput input, ActionContext ctx)
        {
            if (target.Locked)
            {
                return Task.FromResult<OneOf<Success, SampleLocked>>(new SampleLocked());
            }

            target.Name = input.Name;
            return Task.FromResult<OneOf<Success, SampleLocked>>(new Success());
        }

        public string Summarize(SampleAgg target, SampleInput input) => $"Rename '{target.Name}' to '{input.Name}'";

        public object ToResult(SampleAgg target) => new SampleOutput(target.Name.Length);
    }

    [Query("sample_list", "Lists samples.", Permission = "sample.write")]
    public sealed class ValidQuery : IQuery<SampleInput, SampleOutput>
    {
        public Task<OneOf<SampleOutput, SampleNotFound>> Run(SampleInput input, ActionContext ctx)
            => input.Name == "missing"
                ? Task.FromResult<OneOf<SampleOutput, SampleNotFound>>(new SampleNotFound())
                : Task.FromResult<OneOf<SampleOutput, SampleNotFound>>(new SampleOutput(input.Name.Length));
    }

    [Action("sample_destroy", "Destroys it.", Destructive = true, PreviewLifetimeSeconds = 60, Permission = "sample.write")]
    public sealed class DestructiveStructInputMutation : IMutation<SampleStructInput, SampleAgg>
    {
        public Task<OneOf<SampleAgg, SampleNotFound>> Load(SampleStructInput input, ActionContext ctx) => LoadOk(input.Name, ctx);

        public Task<OneOf<Success, SampleLocked, SampleNotFound>> Apply(SampleAgg target, SampleStructInput input, ActionContext ctx)
            => Task.FromResult<OneOf<Success, SampleLocked, SampleNotFound>>(new Success());

        public string Summarize(SampleAgg target, SampleStructInput input) => "destroy";

        public object ToResult(SampleAgg target) => target.Name;
    }

    public sealed class NotAnAction : SampleMutationBase
    {
        public Task<OneOf<SampleAgg, SampleNotFound>> Load(SampleInput input, ActionContext ctx) => LoadOk(input.Name, ctx);

        public Task<OneOf<Success, SampleLocked>> Apply(SampleAgg target, SampleInput input, ActionContext ctx) => ApplyOk();
    }

    // ---- Invalid handlers: one rule each ----

    [Action("non_error_arg", "Bad error arg.", Permission = "sample.write")]
    public sealed class NonErrorArg : SampleMutationBase
    {
        public Task<OneOf<SampleAgg, string>> Load(SampleInput input, ActionContext ctx)
            => Task.FromResult<OneOf<SampleAgg, string>>("nope");

        public Task<OneOf<Success, SampleLocked>> Apply(SampleAgg target, SampleInput input, ActionContext ctx) => ApplyOk();
    }

    [Action("Bad-Name", "Bad name.", Permission = "sample.write")]
    public sealed class BadName : SampleMutationBase
    {
        public Task<OneOf<SampleAgg, SampleNotFound>> Load(SampleInput input, ActionContext ctx) => LoadOk(input.Name, ctx);

        public Task<OneOf<Success, SampleLocked>> Apply(SampleAgg target, SampleInput input, ActionContext ctx) => ApplyOk();
    }

    [Action("empty_description", "  ", Permission = "sample.write")]
    public sealed class EmptyDescription : SampleMutationBase
    {
        public Task<OneOf<SampleAgg, SampleNotFound>> Load(SampleInput input, ActionContext ctx) => LoadOk(input.Name, ctx);

        public Task<OneOf<Success, SampleLocked>> Apply(SampleAgg target, SampleInput input, ActionContext ctx) => ApplyOk();
    }

    [Action("missing_permission", "No permission.")]
    public sealed class MissingPermission : SampleMutationBase
    {
        public Task<OneOf<SampleAgg, SampleNotFound>> Load(SampleInput input, ActionContext ctx) => LoadOk(input.Name, ctx);

        public Task<OneOf<Success, SampleLocked>> Apply(SampleAgg target, SampleInput input, ActionContext ctx) => ApplyOk();
    }

    [Action("malformed_permission", "Bad permission.", Permission = "Sample.Write")]
    public sealed class MalformedPermission : SampleMutationBase
    {
        public Task<OneOf<SampleAgg, SampleNotFound>> Load(SampleInput input, ActionContext ctx) => LoadOk(input.Name, ctx);

        public Task<OneOf<Success, SampleLocked>> Apply(SampleAgg target, SampleInput input, ActionContext ctx) => ApplyOk();
    }

    [Action("newline_permission", "Permission ends with a newline.", Permission = "sample.write\n")]
    public sealed class NewlinePermission : SampleMutationBase
    {
        public Task<OneOf<SampleAgg, SampleNotFound>> Load(SampleInput input, ActionContext ctx) => LoadOk(input.Name, ctx);

        public Task<OneOf<Success, SampleLocked>> Apply(SampleAgg target, SampleInput input, ActionContext ctx) => ApplyOk();
    }

    [Query("query_missing_permission", "No permission.")]
    public sealed class QueryMissingPermission : IQuery<SampleInput, SampleOutput>
    {
        public Task<OneOf<SampleOutput, SampleNotFound>> Run(SampleInput input, ActionContext ctx) => RunOk();
    }

    [Query("query_newline_permission", "Permission ends with a newline.", Permission = "sample.read\n")]
    public sealed class QueryNewlinePermission : IQuery<SampleInput, SampleOutput>
    {
        public Task<OneOf<SampleOutput, SampleNotFound>> Run(SampleInput input, ActionContext ctx) => RunOk();
    }

    [Action("class_input", "Class input.", Permission = "sample.write")]
    public sealed class ClassInput : IMutation<SampleClassInput, SampleAgg>
    {
        public Task<OneOf<SampleAgg, SampleNotFound>> Load(SampleClassInput input, ActionContext ctx) => LoadOk(input.Name, ctx);

        public Task<OneOf<Success, SampleLocked>> Apply(SampleAgg target, SampleClassInput input, ActionContext ctx) => ApplyOk();

        public string Summarize(SampleAgg target, SampleClassInput input) => "";

        public object ToResult(SampleAgg target) => "";
    }

    [Action("missing_apply", "No Apply.", Permission = "sample.write")]
    public sealed class MissingApply : SampleMutationBase
    {
        public Task<OneOf<SampleAgg, SampleNotFound>> Load(SampleInput input, ActionContext ctx) => LoadOk(input.Name, ctx);
    }

    [Query("preview_sample", "Shadows the preview tool of a mutation named sample.", Permission = "sample.write")]
    public sealed class PreviewPrefixedQuery : IQuery<SampleInput, SampleOutput>
    {
        public Task<OneOf<SampleOutput, SampleNotFound>> Run(SampleInput input, ActionContext ctx) => RunOk();
    }

    [Action("preview_sample_do", "Mutation whose name collides with generated preview tools.", Permission = "sample.write")]
    public sealed class PreviewPrefixedMutation : SampleMutationBase
    {
        public Task<OneOf<SampleAgg, SampleNotFound>> Load(SampleInput input, ActionContext ctx) => LoadOk(input.Name, ctx);

        public Task<OneOf<Success, SampleLocked>> Apply(SampleAgg target, SampleInput input, ActionContext ctx) => ApplyOk();
    }

    public sealed record AcknowledgedInput(string Name, string[] AcknowledgedRules);

    [Action("acknowledged_input", "Mutation whose input shadows the reserved acknowledgedRules envelope field.", Permission = "sample.write")]
    public sealed class AcknowledgedInputMutation : IMutation<AcknowledgedInput, SampleAgg>
    {
        public Task<OneOf<SampleAgg, SampleNotFound>> Load(AcknowledgedInput input, ActionContext ctx) => LoadOk(input.Name, ctx);

        public Task<OneOf<Success, SampleLocked>> Apply(SampleAgg target, AcknowledgedInput input, ActionContext ctx) => ApplyOk();

        public string Summarize(SampleAgg target, AcknowledgedInput input) => "";

        public object ToResult(SampleAgg target) => "";
    }

    public sealed record RenamedAcknowledgedInput(string Name, [property: JsonPropertyName("acknowledgedRules")] string Label);

    [Action("renamed_acknowledged_input", "Mutation whose input is serialized under the reserved acknowledgedRules name.", Permission = "sample.write")]
    public sealed class RenamedAcknowledgedInputMutation : IMutation<RenamedAcknowledgedInput, SampleAgg>
    {
        public Task<OneOf<SampleAgg, SampleNotFound>> Load(RenamedAcknowledgedInput input, ActionContext ctx) => LoadOk(input.Name, ctx);

        public Task<OneOf<Success, SampleLocked>> Apply(SampleAgg target, RenamedAcknowledgedInput input, ActionContext ctx) => ApplyOk();

        public string Summarize(SampleAgg target, RenamedAcknowledgedInput input) => "";

        public object ToResult(SampleAgg target) => "";
    }

    public sealed record ReasonInput(string Name, string Reason);

    [Action("reason_input", "Mutation whose input shadows the reserved reason envelope field.", Permission = "sample.write")]
    public sealed class ReasonInputMutation : IMutation<ReasonInput, SampleAgg>
    {
        public Task<OneOf<SampleAgg, SampleNotFound>> Load(ReasonInput input, ActionContext ctx) => LoadOk(input.Name, ctx);

        public Task<OneOf<Success, SampleLocked>> Apply(SampleAgg target, ReasonInput input, ActionContext ctx) => ApplyOk();

        public string Summarize(SampleAgg target, ReasonInput input) => "";

        public object ToResult(SampleAgg target) => "";
    }

    [Query("duplicate", "First.", Permission = "sample.write")]
    public sealed class DuplicateA : IQuery<SampleInput, SampleOutput>
    {
        public Task<OneOf<SampleOutput, SampleNotFound>> Run(SampleInput input, ActionContext ctx) => RunOk();
    }

    [Query("duplicate", "Second.", Permission = "sample.write")]
    public sealed class DuplicateB : IQuery<SampleInput, SampleOutput>
    {
        public Task<OneOf<SampleOutput, SampleNotFound>> Run(SampleInput input, ActionContext ctx) => RunOk();
    }

    [Action("both_attributes", "Both.", Permission = "sample.write")]
    [Query("both_attributes_query", "Both.", Permission = "sample.write")]
    public sealed class BothAttributes : SampleMutationBase
    {
        public Task<OneOf<SampleAgg, SampleNotFound>> Load(SampleInput input, ActionContext ctx) => LoadOk(input.Name, ctx);

        public Task<OneOf<Success, SampleLocked>> Apply(SampleAgg target, SampleInput input, ActionContext ctx) => ApplyOk();
    }

    [Action("action_without_mutation", "No IMutation.", Permission = "sample.write")]
    public sealed class ActionWithoutMutation : IQuery<SampleInput, SampleOutput>
    {
        public Task<OneOf<SampleOutput, SampleNotFound>> Run(SampleInput input, ActionContext ctx) => RunOk();
    }

    [Query("query_without_query", "No IQuery.", Permission = "sample.write")]
    public sealed class QueryWithoutQuery : SampleMutationBase
    {
        public Task<OneOf<SampleAgg, SampleNotFound>> Load(SampleInput input, ActionContext ctx) => LoadOk(input.Name, ctx);

        public Task<OneOf<Success, SampleLocked>> Apply(SampleAgg target, SampleInput input, ActionContext ctx) => ApplyOk();
    }

    [Action("load_wrong_t0", "Load T0 is not the aggregate.", Permission = "sample.write")]
    public sealed class LoadWrongT0 : SampleMutationBase
    {
        public Task<OneOf<SampleId, SampleNotFound>> Load(SampleInput input, ActionContext ctx)
            => Task.FromResult<OneOf<SampleId, SampleNotFound>>(new SampleId(ctx.NewId()));

        public Task<OneOf<Success, SampleLocked>> Apply(SampleAgg target, SampleInput input, ActionContext ctx) => ApplyOk();
    }

    [Action("apply_wrong_t0", "Apply T0 is not Success.", Permission = "sample.write")]
    public sealed class ApplyWrongT0 : SampleMutationBase
    {
        public Task<OneOf<SampleAgg, SampleNotFound>> Load(SampleInput input, ActionContext ctx) => LoadOk(input.Name, ctx);

        public Task<OneOf<SampleAgg, SampleLocked>> Apply(SampleAgg target, SampleInput input, ActionContext ctx)
            => Task.FromResult<OneOf<SampleAgg, SampleLocked>>(target);
    }

    [Action("load_not_task", "Load is synchronous.", Permission = "sample.write")]
    public sealed class LoadNotTask : SampleMutationBase
    {
        public OneOf<SampleAgg, SampleNotFound> Load(SampleInput input, ActionContext ctx) => new SampleAgg(new SampleId(ctx.NewId()), input.Name);

        public Task<OneOf<Success, SampleLocked>> Apply(SampleAgg target, SampleInput input, ActionContext ctx) => ApplyOk();
    }

    [Query("run_wrong_t0", "Run T0 is not the output.", Permission = "sample.write")]
    public sealed class RunWrongT0 : IQuery<SampleInput, SampleOutput>
    {
        public Task<OneOf<string, SampleNotFound>> Run(SampleInput input, ActionContext ctx)
            => Task.FromResult<OneOf<string, SampleNotFound>>("x");
    }

    [Query("missing_run", "No Run.", Permission = "sample.write")]
    public sealed class MissingRun : IQuery<SampleInput, SampleOutput>;

    [Action("undeclared_error", "Error without [Error].", Permission = "sample.write")]
    public sealed class UndeclaredError : SampleMutationBase
    {
        public Task<OneOf<SampleAgg, SampleNotFound>> Load(SampleInput input, ActionContext ctx) => LoadOk(input.Name, ctx);

        public Task<OneOf<Success, Undeclared>> Apply(SampleAgg target, SampleInput input, ActionContext ctx)
            => Task.FromResult<OneOf<Success, Undeclared>>(new Success());
    }

    [Action("abstract_handler", "Abstract.", Permission = "sample.write")]
    public abstract class AbstractHandler : SampleMutationBase
    {
        public Task<OneOf<SampleAgg, SampleNotFound>> Load(SampleInput input, ActionContext ctx) => LoadOk(input.Name, ctx);

        public Task<OneOf<Success, SampleLocked>> Apply(SampleAgg target, SampleInput input, ActionContext ctx) => ApplyOk();
    }

    [Action("open_generic_handler", "Open generic.", Permission = "sample.write")]
    public sealed class OpenGenericHandler<T> : SampleMutationBase
    {
        public Task<OneOf<SampleAgg, SampleNotFound>> Load(SampleInput input, ActionContext ctx) => LoadOk(input.Name, ctx);

        public Task<OneOf<Success, SampleLocked>> Apply(SampleAgg target, SampleInput input, ActionContext ctx) => ApplyOk();
    }

    [Query("open_generic_input", "Open generic input.", Permission = "sample.write")]
    public sealed class OpenGenericInput<TInput> : IQuery<TInput, SampleOutput>
    {
        public Task<OneOf<SampleOutput, SampleNotFound>> Run(TInput input, ActionContext ctx) => RunOk();
    }

    [Action("generic_load", "Generic Load.", Permission = "sample.write")]
    public sealed class GenericLoad : SampleMutationBase
    {
        public Task<OneOf<SampleAgg, SampleNotFound>> Load<TExtra>(SampleInput input, ActionContext ctx) => LoadOk(input.Name, ctx);

        public Task<OneOf<Success, SampleLocked>> Apply(SampleAgg target, SampleInput input, ActionContext ctx) => ApplyOk();
    }

    [Query("schedulable_query", "A query that claims to be schedulable.", Permission = "sample.write")]
    [Schedulable(1)]
    public sealed class SchedulableQuery : IQuery<SampleInput, SampleOutput>
    {
        public Task<OneOf<SampleOutput, SampleNotFound>> Run(SampleInput input, ActionContext ctx) => RunOk();
    }

    public abstract class SchedulableBase : SampleMutationBase
    {
        public Task<OneOf<SampleAgg, SampleNotFound>> Load(SampleInput input, ActionContext ctx) => LoadOk(input.Name, ctx);

        public Task<OneOf<Success, SampleLocked>> Apply(SampleAgg target, SampleInput input, ActionContext ctx) => ApplyOk();
    }

    [Action("schedulable_zero", "Version 0.", Permission = "sample.write")]
    [Schedulable(0)]
    public sealed class SchedulableVersionZero : SchedulableBase;

    [Action("schedulable_no_upgrade", "Version 2 without an upgrade.", Permission = "sample.write")]
    [Schedulable(2)]
    public sealed class SchedulableWithoutUpgrade : SchedulableBase;

    [Action("schedulable_own_former_name", "Its former name is still taken.", Permission = "sample.write")]
    [Schedulable(1, FormerNames = ["schedulable_own_former_name"])]
    public sealed class SchedulableFormerNameTaken : SchedulableBase;

    [Action("schedulable_upgraded", "Version 2 with an upgrade.", Permission = "sample.write")]
    [Schedulable(2, FormerNames = ["sample_old_name"])]
    public sealed class SchedulableUpgraded : SchedulableBase, IUpgradesInput
    {
        public static JsonObject UpgradeInput(int fromVersion, JsonObject input) => new() { ["name"] = $"from {fromVersion}" };
    }

    [Action("schedulable_same_input", "Takes the same input.", Permission = "sample.write")]
    [Schedulable(1)]
    public sealed class SchedulableSameInput : SchedulableBase;

    // ---- Registry: valid ----

    [Fact]
    public void Build_SchedulableAction_KeepsVersionFormerNamesAndUpgrade()
    {
        var d = ActionRegistry.Build([typeof(SchedulableUpgraded)], _ => false).Find("schedulable_upgraded").ShouldNotBeNull();
        d.Schedulable.ShouldNotBeNull().Version.ShouldBe(2);
        d.Schedulable.FormerNames.ShouldBe(["sample_old_name"]);
        d.UpgradeInput.ShouldNotBeNull()(1, [])["name"]!.GetValue<string>().ShouldBe("from 1");
    }

    [Fact]
    public void Build_TwoSchedulableActionsWithOneInput_Throws()
        => Should.Throw<ActionRegistrationException>(() => ActionRegistry.Build([typeof(SchedulableUpgraded), typeof(SchedulableSameInput)], _ => false))
            .Violations.ShouldHaveSingleItem().ShouldContain("more than one [Schedulable] action");

    [Fact]
    public void Build_ValidMutation_ListsErrorCodesFromLoadAndApply()
    {
        var r = ActionRegistry.Build([typeof(ValidMutation)], _ => false);
        var d = r.Find("sample_do").ShouldNotBeNull();
        d.Kind.ShouldBe(ActionKind.Mutation);
        d.ErrorCodes.ShouldBe(["sample.locked", "sample.not_found"]);
        d.PreviewLifetime.ShouldBe(TimeSpan.FromSeconds(300));
    }

    [Fact]
    public void Build_ValidMutation_DescribesTypes()
    {
        var d = ActionRegistry.Build([typeof(ValidMutation)], _ => false).Find("sample_do").ShouldNotBeNull();
        d.Description.ShouldBe("Does it.");
        d.Permission.ShouldBe("sample.write");
        d.HandlerType.ShouldBe(typeof(ValidMutation));
        d.InputType.ShouldBe(typeof(SampleInput));
        d.AggregateType.ShouldBe(typeof(SampleAgg));
        d.OutputType.ShouldBeNull();
        d.ErrorTypes.ShouldBe([typeof(SampleNotFound), typeof(SampleLocked)]);
        d.HasValidator.ShouldBeFalse();
        d.Destructive.ShouldBeFalse();
        d.RunAsync.ShouldBeNull();
    }

    [Fact]
    public void Build_InputHasValidator_AddsValidationFailedCode()
        => ActionRegistry.Build([typeof(ValidMutation)], _ => true).Find("sample_do")!.ErrorCodes.ShouldContain("validation.failed");

    [Fact]
    public void Build_HasValidator_ReceivesInputType()
    {
        var seen = new List<Type>();
        ActionRegistry.Build([typeof(ValidMutation), typeof(ValidQuery)], t =>
        {
            seen.Add(t);
            return false;
        });
        seen.ShouldBe([typeof(SampleInput), typeof(SampleInput)]);
    }

    [Fact]
    public void Build_ValidQuery_DescribesQueryWithZeroLifetime()
    {
        var d = ActionRegistry.Build([typeof(ValidQuery)], _ => true).Find("sample_list").ShouldNotBeNull();
        d.Kind.ShouldBe(ActionKind.Query);
        d.InputType.ShouldBe(typeof(SampleInput));
        d.OutputType.ShouldBe(typeof(SampleOutput));
        d.AggregateType.ShouldBeNull();
        d.ErrorCodes.ShouldBe(["sample.not_found", "validation.failed"]);
        d.PreviewLifetime.ShouldBe(TimeSpan.Zero);
        d.Destructive.ShouldBeFalse();
        d.RunAsync.ShouldNotBeNull();
        d.LoadAsync.ShouldBeNull();
        d.ApplyAsync.ShouldBeNull();
        d.Summarize.ShouldBeNull();
        d.ToResult.ShouldBeNull();
    }

    [Fact]
    public void Build_DestructiveWithRecordStructInput_ReadsAttributeAndDedupesErrors()
    {
        var d = ActionRegistry.Build([typeof(DestructiveStructInputMutation)], _ => false).Find("sample_destroy").ShouldNotBeNull();
        d.Destructive.ShouldBeTrue();
        d.PreviewLifetime.ShouldBe(TimeSpan.FromSeconds(60));
        d.InputType.ShouldBe(typeof(SampleStructInput));
        d.ErrorTypes.ShouldBe([typeof(SampleNotFound), typeof(SampleLocked)]);
        d.ErrorCodes.ShouldBe(["sample.locked", "sample.not_found"]);
    }

    [Fact]
    public void Build_SeveralTypes_ListsAllSortedByNameAndIgnoresUnattributed()
    {
        var r = ActionRegistry.Build([typeof(ValidQuery), typeof(NotAnAction), typeof(ValidMutation), typeof(string)], _ => false);
        r.All.Count.ShouldBe(2);
        r.All.Select(d => d.Name).ShouldBe(["sample_do", "sample_list"]);
        r.Find("missing").ShouldBeNull();
    }

    [Fact]
    public void Build_NoCandidates_ReturnsEmptyRegistry()
        => ActionRegistry.Build([], _ => false).All.ShouldBeEmpty();

    // ---- Registry: violations ----

    [Fact]
    public void Build_SeveralInvalidTypes_ReportsEveryViolation()
    {
        var ex = Should.Throw<ActionRegistrationException>(() => ActionRegistry.Build(
            [typeof(NonErrorArg), typeof(BadName), typeof(EmptyDescription), typeof(ClassInput), typeof(MissingApply), typeof(DuplicateA), typeof(DuplicateB)],
            _ => false));
        ex.Violations.Count.ShouldBe(7);
        ex.Violations.ShouldContain(v => v.Contains(nameof(NonErrorArg)) && v.Contains("AppError"));
        ex.Violations.ShouldContain(v => v.Contains(nameof(BadName)) && v.Contains("^[a-z][a-z0-9_]*$"));
        ex.Violations.ShouldContain(v => v.Contains(nameof(EmptyDescription)) && v.Contains("description"));
        ex.Violations.ShouldContain(v => v.Contains(nameof(ClassInput)) && v.Contains("record"));
        ex.Violations.ShouldContain(v => v.Contains(nameof(MissingApply)) && v.Contains("Apply"));
        ex.Violations.ShouldContain(v => v.Contains(nameof(DuplicateA)) && v.Contains("duplicate") && v.Contains(nameof(DuplicateB)));
        ex.Violations.ShouldContain(v => v.Contains(nameof(DuplicateB)) && v.Contains("unique") && v.Contains(nameof(DuplicateA)));
        foreach (var v in ex.Violations)
        {
            ex.Message.ShouldContain(v);
        }
    }

    [Theory]
    [InlineData(typeof(BothAttributes), "both [Action] and [Query]")]
    [InlineData(typeof(MissingPermission), "must declare a Permission")]
    [InlineData(typeof(QueryMissingPermission), "must declare a Permission")]
    [InlineData(typeof(MalformedPermission), "permission 'Sample.Write' must match ^[a-z_]+\\.[a-z_]+\\z")]
    [InlineData(typeof(NewlinePermission), "must match ^[a-z_]+\\.[a-z_]+\\z")]
    [InlineData(typeof(QueryNewlinePermission), "must match ^[a-z_]+\\.[a-z_]+\\z")]
    [InlineData(typeof(ActionWithoutMutation), "IMutation<TInput, TAggregate>")]
    [InlineData(typeof(QueryWithoutQuery), "IQuery<TInput, TOutput>")]
    [InlineData(typeof(LoadWrongT0), "Load")]
    [InlineData(typeof(ApplyWrongT0), "Success")]
    [InlineData(typeof(LoadNotTask), "Task<OneOf<")]
    [InlineData(typeof(RunWrongT0), "SampleOutput")]
    [InlineData(typeof(MissingRun), "Run")]
    [InlineData(typeof(UndeclaredError), "[Error")]
    [InlineData(typeof(AbstractHandler), "non-abstract")]
    [InlineData(typeof(OpenGenericHandler<>), "non-generic")]
    [InlineData(typeof(OpenGenericInput<>), "non-generic")]
    [InlineData(typeof(GenericLoad), "Load must not be generic")]
    [InlineData(typeof(PreviewPrefixedQuery), "must not start with 'preview_'")]
    [InlineData(typeof(PreviewPrefixedMutation), "must not start with 'preview_'")]
    [InlineData(typeof(ReasonInputMutation), "'reason' is reserved")]
    [InlineData(typeof(AcknowledgedInputMutation), "'acknowledgedRules' is reserved")]
    [InlineData(typeof(RenamedAcknowledgedInputMutation), "'acknowledgedRules' is reserved")]
    [InlineData(typeof(SchedulableQuery), "must not have [Schedulable]")]
    [InlineData(typeof(SchedulableVersionZero), "starts at 1")]
    [InlineData(typeof(SchedulableWithoutUpgrade), "needs IUpgradesInput")]
    [InlineData(typeof(SchedulableFormerNameTaken), "is the name of an action")]
    public void Build_InvalidType_ReportsSingleViolationNamingTypeAndRule(Type type, string rule)
    {
        var ex = Should.Throw<ActionRegistrationException>(() => ActionRegistry.Build([type], _ => false));
        var v = ex.Violations.ShouldHaveSingleItem();
        v.ShouldContain(type.Name.Split('`')[0]);
        v.ShouldContain(rule);
    }

    [Fact]
    public void Build_OpenGenericAmongInvalidTypes_KeepsEveryViolation()
    {
        var ex = Should.Throw<ActionRegistrationException>(() => ActionRegistry.Build(
            [typeof(BadName), typeof(OpenGenericHandler<>), typeof(EmptyDescription)], _ => false));
        ex.Violations.Count.ShouldBe(3);
        ex.Violations.ShouldContain(v => v.Contains(nameof(BadName)));
        ex.Violations.ShouldContain(v => v.Contains("OpenGenericHandler<T>") && v.Contains("non-generic"));
        ex.Violations.ShouldContain(v => v.Contains(nameof(EmptyDescription)));
    }

    // ---- Invokers ----

    [Fact]
    public async Task Invokers_MutationHappyPath_LoadApplySummarizeToResult()
    {
        using var db = new SqliteTestDatabase();
        await using var dbContext = db.NewContext();
        var ctx = new ActionContext(dbContext, TimeProvider.System, null, TestContext.Current.CancellationToken);
        var d = ActionRegistry.Build([typeof(ValidMutation)], _ => false).Find("sample_do").ShouldNotBeNull();
        var handler = new ValidMutation();
        var input = new SampleInput("after");

        var loaded = await d.LoadAsync.ShouldNotBeNull()(handler, input, ctx);
        loaded.Index.ShouldBe(0);
        var target = loaded.Value.ShouldBeOfType<SampleAgg>();
        d.Summarize.ShouldNotBeNull()(handler, target, input).ShouldBe("Rename 'before' to 'after'");

        var applied = await d.ApplyAsync.ShouldNotBeNull()(handler, target, input, ctx);
        applied.Value.ShouldBeOfType<Success>();
        target.Name.ShouldBe("after");
        d.ToResult.ShouldNotBeNull()(handler, target).ShouldBe(new SampleOutput(5));
    }

    [Fact]
    public async Task Invokers_MutationErrors_ReturnErrorValues()
    {
        using var db = new SqliteTestDatabase();
        await using var dbContext = db.NewContext();
        var ctx = new ActionContext(dbContext, TimeProvider.System, null, TestContext.Current.CancellationToken);
        var d = ActionRegistry.Build([typeof(ValidMutation)], _ => false).Find("sample_do").ShouldNotBeNull();
        var handler = new ValidMutation();

        var missing = await d.LoadAsync!(handler, new SampleInput("missing"), ctx);
        missing.Index.ShouldBe(1);
        missing.Value.ShouldBeOfType<SampleNotFound>();

        var locked = await d.LoadAsync(handler, new SampleInput("locked"), ctx);
        var applied = await d.ApplyAsync!(handler, locked.Value, new SampleInput("locked"), ctx);
        applied.Value.ShouldBeOfType<SampleLocked>();
    }

    [Fact]
    public async Task Invokers_Query_RunReturnsOutputOrError()
    {
        using var db = new SqliteTestDatabase();
        await using var dbContext = db.NewContext();
        var ctx = new ActionContext(dbContext, TimeProvider.System, null, TestContext.Current.CancellationToken);
        var d = ActionRegistry.Build([typeof(ValidQuery)], _ => false).Find("sample_list").ShouldNotBeNull();
        var handler = new ValidQuery();

        (await d.RunAsync!(handler, new SampleInput("abc"), ctx)).Value.ShouldBe(new SampleOutput(3));
        (await d.RunAsync(handler, new SampleInput("missing"), ctx)).Value.ShouldBeOfType<SampleNotFound>();
    }

    // ---- Business rules ----

    private static HardRule SampleRule(string id) => new()
    {
        Id = id,
        Statement = "Sample statement.",
        Owner = "Owner",
        Topic = new Topic("sample", "Sample"),
        ValidFrom = DateTimeOffset.UnixEpoch,
        Sources = [new(SourceType.InternalDecision, "Decision 1", null, SourceWeight.Binding, "The whole rule")],
    };

    private static readonly HardRule RuleOne = SampleRule("sample.one");

    public abstract class GuardedBase
    {
        public Task<OneOf<SampleAgg, SampleNotFound>> Load(SampleInput input, ActionContext ctx) => LoadOk(input.Name, ctx);
        public string Summarize(SampleAgg target, SampleInput input) => "";
        public object ToResult(SampleAgg target) => target;
    }

    [Action("sample_guarded", "Guarded", Permission = "sample.write")]
    public sealed class Guarded : GuardedBase, IMutation<SampleInput, SampleAgg>, IGuardedByRules
    {
        public static IReadOnlyList<BusinessRule> Rules => [RuleOne];
        public Task<OneOf<Success, RuleBlocked>> Apply(SampleAgg target, SampleInput input, ActionContext ctx) => Task.FromResult<OneOf<Success, RuleBlocked>>(new Success());
    }

    [Action("sample_same_id", "Same id, other rule", Permission = "sample.write")]
    public sealed class GuardedSameId : GuardedBase, IMutation<SampleInput, SampleAgg>, IGuardedByRules
    {
        private static readonly HardRule Other = SampleRule("sample.one");
        public static IReadOnlyList<BusinessRule> Rules => [Other];
        public Task<OneOf<Success, RuleBlocked>> Apply(SampleAgg target, SampleInput input, ActionContext ctx) => Task.FromResult<OneOf<Success, RuleBlocked>>(new Success());
    }

    [Action("sample_no_rules", "Lists no rule", Permission = "sample.write")]
    public sealed class GuardedWithoutRules : GuardedBase, IMutation<SampleInput, SampleAgg>, IGuardedByRules
    {
        public static IReadOnlyList<BusinessRule> Rules => [];
        public Task<OneOf<Success>> Apply(SampleAgg target, SampleInput input, ActionContext ctx) => Task.FromResult<OneOf<Success>>(new Success());
    }

    [Action("sample_twice", "Lists a rule twice", Permission = "sample.write")]
    public sealed class GuardedTwice : GuardedBase, IMutation<SampleInput, SampleAgg>, IGuardedByRules
    {
        public static IReadOnlyList<BusinessRule> Rules => [RuleOne, RuleOne];
        public Task<OneOf<Success, RuleBlocked>> Apply(SampleAgg target, SampleInput input, ActionContext ctx) => Task.FromResult<OneOf<Success, RuleBlocked>>(new Success());
    }

    [Action("sample_no_error", "Hard rule without its error", Permission = "sample.write")]
    public sealed class GuardedWithoutError : GuardedBase, IMutation<SampleInput, SampleAgg>, IGuardedByRules
    {
        public static IReadOnlyList<BusinessRule> Rules => [RuleOne];
        public Task<OneOf<Success>> Apply(SampleAgg target, SampleInput input, ActionContext ctx) => Task.FromResult<OneOf<Success>>(new Success());
    }

    [Action("sample_unguarded", "The error without a rule", Permission = "sample.write")]
    public sealed class BlockedWithoutRules : GuardedBase, IMutation<SampleInput, SampleAgg>
    {
        public Task<OneOf<Success, RuleBlocked>> Apply(SampleAgg target, SampleInput input, ActionContext ctx) => Task.FromResult<OneOf<Success, RuleBlocked>>(new Success());
    }

    [Action("sample_two_subjects", "Asked about two kinds of subject", Permission = "sample.write")]
    public sealed class GuardedTwoSubjects : GuardedBase, IMutation<SampleInput, SampleAgg>, ICheckRulesNow<SampleAgg>, ICheckRulesNow<Fixtures.Notes.Note>
    {
        public static IReadOnlyList<BusinessRule> Rules => [RuleOne];
        public Task<OneOf<Success, RuleBlocked>> Apply(SampleAgg target, SampleInput input, ActionContext ctx) => Task.FromResult<OneOf<Success, RuleBlocked>>(new Success());
        public Task<RuleCheck?> CheckNow(Guid subjectId, ActionContext ctx) => Task.FromResult<RuleCheck?>(null);
    }

    [Query("sample_guarded_query", "Guarded query", Permission = "sample.write")]
    public sealed class GuardedQuery : IQuery<SampleInput, SampleOutput>, IGuardedByRules
    {
        public static IReadOnlyList<BusinessRule> Rules => [RuleOne];
        public Task<OneOf<SampleOutput>> Run(SampleInput input, ActionContext ctx) => Task.FromResult<OneOf<SampleOutput>>(new SampleOutput(0));
    }

    [Fact]
    public void Build_GuardedMutation_DescribesRules()
    {
        var d = ActionRegistry.Build([typeof(Guarded)], _ => false).Find("sample_guarded").ShouldNotBeNull();

        d.Rules.ShouldHaveSingleItem().ShouldBeSameAs(RuleOne);
        d.ErrorCodes.ShouldContain("rule.blocked");
    }

    [Theory]
    [InlineData(typeof(GuardedWithoutRules), "at least one rule")]
    [InlineData(typeof(GuardedTwice), "more than once")]
    [InlineData(typeof(GuardedWithoutError), "RuleBlocked")]
    [InlineData(typeof(BlockedWithoutRules), "IGuardedByRules")]
    [InlineData(typeof(GuardedQuery), "[Query]")]
    [InlineData(typeof(GuardedTwoSubjects), "one subject per action")]
    public void Build_InvalidRules_ReportsViolation(Type type, string rule)
        => Should.Throw<ActionRegistrationException>(() => ActionRegistry.Build([type], _ => false))
            .Violations.ShouldHaveSingleItem().ShouldContain(rule);

    [Fact]
    public void Build_TwoRulesWithOneId_ReportsViolation()
        => Should.Throw<ActionRegistrationException>(() => ActionRegistry.Build([typeof(Guarded), typeof(GuardedSameId)], _ => false))
            .Violations.ShouldHaveSingleItem().ShouldContain("sample.one");

    // ---- ActionContext ----

    [Fact]
    public async Task NewId_WithReplayIds_ReturnsThemInOrderThenFresh()
    {
        using var db = new SqliteTestDatabase();
        await using var dbContext = db.NewContext();
        var a = Guid.CreateVersion7();
        var b = Guid.CreateVersion7();
        var ctx = new ActionContext(dbContext, TimeProvider.System, [a, b], TestContext.Current.CancellationToken);

        ctx.NewId().ShouldBe(a);
        ctx.NewId().ShouldBe(b);
        var third = ctx.NewId();
        third.ShouldNotBe(a);
        third.ShouldNotBe(b);
        third.Version.ShouldBe(7);
        ctx.AllocatedIds.ShouldBe([a, b, third]);
    }

    [Fact]
    public async Task NewId_WithoutReplayIds_AllocatesFreshVersion7()
    {
        using var db = new SqliteTestDatabase();
        await using var dbContext = db.NewContext();
        var ctx = new ActionContext(dbContext, TimeProvider.System, null, TestContext.Current.CancellationToken);

        var first = ctx.NewId();
        var second = ctx.NewId();
        first.ShouldNotBe(second);
        first.Version.ShouldBe(7);
        ctx.AllocatedIds.ShouldBe([first, second]);
    }

    [Fact]
    public async Task Warn_Twice_RecordsBoth()
    {
        using var db = new SqliteTestDatabase();
        await using var dbContext = db.NewContext();
        var ctx = new ActionContext(dbContext, TimeProvider.System, null, TestContext.Current.CancellationToken);

        ctx.Warn("sample.one", "First");
        ctx.Warn("sample.two", "Second");

        ctx.Warnings.ShouldBe([new PreviewWarning("sample.one", "First"), new PreviewWarning("sample.two", "Second")]);
    }

    [Fact]
    public async Task Constructor_Arguments_ExposedOnContext()
    {
        using var db = new SqliteTestDatabase();
        await using var dbContext = db.NewContext();
        using var cts = new CancellationTokenSource();
        var ctx = new ActionContext(dbContext, TimeProvider.System, null, cts.Token);

        ctx.Db.ShouldBeSameAs(dbContext);
        ctx.Time.ShouldBeSameAs(TimeProvider.System);
        ctx.CancellationToken.ShouldBe(cts.Token);
        ctx.AllocatedIds.ShouldBeEmpty();
        ctx.Warnings.ShouldBeEmpty();
    }
}
