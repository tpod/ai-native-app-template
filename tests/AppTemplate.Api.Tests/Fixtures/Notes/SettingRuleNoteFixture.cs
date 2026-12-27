using AppTemplate.Api.Actions;
using AppTemplate.Api.Tests.Settings;
using AppTemplate.Domain.Common.Rules;
using AppTemplate.Domain.Common.Settings;
using Microsoft.Extensions.DependencyInjection;
using OneOf;
using OneOf.Types;

namespace AppTemplate.Api.Tests.Fixtures.Notes;

/// <summary>
/// A soft rule whose number is the test setting <c>test.limit</c>, and an action it guards. Not part of
/// <see cref="NoteFixture.Register"/>: tests that need it call <see cref="Register"/> from <c>ConfigureServices</c>.
/// </summary>
public static class SettingRuleNoteFixture
{
    public static readonly SoftRule LengthLimit = new()
    {
        Id = "note.length_limit",
        Statement = "A note over {test.limit} characters waits for a second look.",
        Owner = "Test office",
        Topic = NoteRules.Topic,
        ValidFrom = new(2025, 1, 1, 0, 0, 0, TimeSpan.Zero),
        Sources = [new(SourceType.InternalDecision, "Decision 11", null, SourceWeight.Binding, "The rule; the number is the setting test.limit")],
        Settings = [TestSettings.Limit],
    };

    public static void Register(IServiceCollection services)
    {
        TestSettings.Register(services);
        services.Configure<ActionRegistryOptions>(o => o.Types.Add(typeof(SignNoteWithinLimit)));
    }
}

/// <param name="OmitSetting">Leaves the setting's value out of the finding, as a buggy aggregate would.</param>
public sealed record SignNoteWithinLimitInput(Guid NoteId, bool OmitSetting = false);

[Action("fixture_sign_note_within_limit", "Test fixture: lock a note, guarded by a soft rule that reads a setting.", Permission = "notes.write")]
public sealed class SignNoteWithinLimit : IMutation<SignNoteWithinLimitInput, Note>, IGuardedByRules
{
    public static IReadOnlyList<BusinessRule> Rules => [SettingRuleNoteFixture.LengthLimit];

    public async Task<OneOf<Note, NoteNotFound>> Load(SignNoteWithinLimitInput input, ActionContext ctx)
        => await NoteFixture.FindNote(input.NoteId, ctx) is { } note ? note : new NoteNotFound(NoteId.From(input.NoteId));

    public async Task<OneOf<Success, NoteLocked>> Apply(Note target, SignNoteWithinLimitInput input, ActionContext ctx)
    {
        ISettingValue limit = await ctx.Settings.Get(TestSettings.Limit);
        return target.SignWithinLimit(ctx.Time.GetUtcNow(), limit, input.OmitSetting);
    }

    public string Summarize(Note target, SignNoteWithinLimitInput input) => $"Sign note '{target.Text.Value}'";

    public object ToResult(Note target) => NoteDto.From(target);
}
