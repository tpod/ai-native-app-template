using AppTemplate.Api.Tests.Fixtures.Notes;
using AppTemplate.Api.Tests.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace AppTemplate.Api.Tests.Actions;

/// <summary>The changes of neither answer hold what an action withholds from its caller, and the change still counts.</summary>
public sealed class WithheldChangeTests : ApiTestBase
{
    protected override void ConfigureServices(IServiceCollection services) => WithheldNoteFixture.Register(services);

    [Fact]
    public async Task PreviewAndExecute_WithheldField_ShowsThatItChangesWithoutItsValues()
    {
        var (_, created) = await PreviewAndExecute("fixture_create_note", new { text = "what nobody may read" });
        var noteId = created.Body.GetProperty("result").GetProperty("id").GetGuid();

        var (preview, execute) = await PreviewAndExecute("fixture_edit_note_blind", new { noteId, text = "new" });

        execute.ShouldSucceed();
        foreach (var answer in new[] { preview, execute })
        {
            var change = answer.Body.GetProperty("changes").EnumerateArray().ShouldHaveSingleItem();
            change.GetProperty("field").GetString().ShouldBe("text");
            change.GetProperty("before").GetString().ShouldBe("withheld");
            change.GetProperty("after").GetString().ShouldBe("withheld");
        }
    }
}
