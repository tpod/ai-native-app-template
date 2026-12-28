using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Schema;
using AppTemplate.Api.Actions;
using AppTemplate.Api.Actions.Scheduling;
using Microsoft.AspNetCore.Http.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Shouldly;

namespace AppTemplate.Architecture.Tests;

/// <summary>
/// The input of a planned run is stored for months. A change to the input of a <c>[Schedulable]</c> action therefore needs a
/// new version and an upgrade step, and the committed snapshot of each input shows when one changes.
/// </summary>
public sealed class SchedulableInputTests
{
    private static readonly JsonSerializerOptions Indented = new() { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    private static readonly string Folder = Path.Combine(SkillLintTests.FindRepoRoot(), "tests", "AppTemplate.Architecture.Tests", "ScheduledInputs");

    [Fact(Skip = GuardConditions.NoSchedulableReason, SkipType = typeof(GuardConditions), SkipUnless = nameof(GuardConditions.ApiHasSchedulableActions))]
    public void SchedulableInputs_MatchTheirSnapshot()
    {
        var json = AppJson();
        var actions = CoverageTests.BuildRegistry().All.Where(a => a.Schedulable is not null).ToList();
        actions.ShouldNotBeEmpty();

        var problems = actions.Select(a => Compare(a.Name, a.Schedulable!.Version, SchemaOf(a.InputType, json), Read(a.Name))).OfType<string>().ToList();

        problems.ShouldBeEmpty(string.Join(Environment.NewLine, problems));
    }

    [Fact]
    public void SnapshotFiles_BelongToASchedulableAction()
    {
        var known = CoverageTests.BuildRegistry().All.Where(a => a.Schedulable is not null).Select(a => a.Name).ToHashSet(StringComparer.Ordinal);
        var files = Directory.Exists(Folder) ? Directory.GetFiles(Folder, "*.json").Select(f => Path.GetFileNameWithoutExtension(f)!).ToList() : [];

        files.Where(f => !known.Contains(f)).ShouldBeEmpty("Delete or rename the snapshot of an action that was removed or renamed; a renamed action also needs its old name in FormerNames.");
    }

    /// <summary>Proves the comparison finds each mistake, also while no action is schedulable.</summary>
    [Fact]
    public void Compare_InputChangedInTheSameVersion_AsksForANewVersion()
        => Compare("x", 1, SchemaOf(typeof(Changed), AppJson()), Snapshot(1, SchemaOf(typeof(Original), AppJson())))
            .ShouldNotBeNull().ShouldContain("raise its version to 2");

    [Fact]
    public void Compare_NewVersion_AsksForANewSnapshot()
        => Compare("x", 2, SchemaOf(typeof(Changed), AppJson()), Snapshot(1, SchemaOf(typeof(Original), AppJson())))
            .ShouldNotBeNull().ShouldContain("ScheduledInputs/x.json");

    [Fact]
    public void Compare_NoSnapshot_AsksForOne()
        => Compare("x", 1, SchemaOf(typeof(Original), AppJson()), null).ShouldNotBeNull().ShouldContain("ScheduledInputs/x.json");

    [Fact]
    public void Compare_SameInput_IsFine()
        => Compare("x", 1, SchemaOf(typeof(Original), AppJson()), Snapshot(1, SchemaOf(typeof(Original), AppJson()))).ShouldBeNull();

    private static string? Compare(string action, int version, JsonNode schema, JsonNode? snapshot)
    {
        var now = Snapshot(version, schema);
        if (snapshot is not null && JsonNode.DeepEquals(snapshot, now))
        {
            return null;
        }

        return snapshot is not null && snapshot["version"]!.GetValue<int>() == version
            ? $"The input of '{action}' changed, and planned runs store the old one: raise its version to {version + 1} in [Schedulable], add the step from {version} in UpgradeInput, "
              + "and run this test again for the new snapshot."
            : $"Write this to ScheduledInputs/{action}.json:{Environment.NewLine}{now.ToJsonString(Indented)}";
    }

    private static JsonObject Snapshot(int version, JsonNode schema) => new() { ["version"] = version, ["input"] = schema.DeepClone() };

    private static JsonNode? Read(string action)
    {
        var file = Path.Combine(Folder, action + ".json");
        return File.Exists(file) ? JsonNode.Parse(File.ReadAllText(file)) : null;
    }

    private static JsonNode SchemaOf(Type input, JsonSerializerOptions json) => JsonSchemaExporter.GetJsonSchemaAsNode(json, input);

    /// <summary>The options that the app stores inputs with.</summary>
    private static JsonSerializerOptions AppJson()
    {
        using var services = new ServiceCollection().AddActions().BuildServiceProvider();
        return services.GetRequiredService<IOptions<JsonOptions>>().Value.SerializerOptions;
    }

    private sealed record Original(Guid Id);

    private sealed record Changed(Guid Id, string Text);
}
