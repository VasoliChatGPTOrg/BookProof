using System.Text.Json;
using Xunit;

namespace Vipl.BookProof.Formatting.Tests;

public sealed partial class FormattingSuite
{
    // Issue #259 (f103001d): renaming keeps the design's identity and styles, and a built-in, duplicate or
    // Unicode-equivalent name is refused.
    [ Fact( DisplayName = "Renaming a saved book design keeps its identity and styles and refuses built-in, duplicate and Unicode-equivalent names" ) ]
    public async Task RenamedDesign()
    {
        var ( book, session ) = await ContentsSession();
        var mine = BookThemes.Capture( book, "Mine" );
        var other = BookThemes.Capture( book, "My Design" );
        await session.ChangeBookThemeAsync( new( BookThemeOperation.Save, mine ), ct: TestContext.Current.CancellationToken );
        await session.ChangeBookThemeAsync( new( BookThemeOperation.Save, other ), ct: TestContext.Current.CancellationToken );
        await session.ChangeBookThemeAsync( new( BookThemeOperation.Save, BookThemes.Rename( mine, "Renamed" ) ), ct: TestContext.Current.CancellationToken );
        var renamed = BookThemes.Catalog( session.Project.After! ).Single( theme => theme.Id == mine.Id );
        Assert.True( renamed.Name == "Renamed"
            && JsonSerializer.Serialize( renamed.Styles, FixtureJson.Default.ImmutableArrayNamedStyleSnapshot ) == JsonSerializer.Serialize( mine.Styles, FixtureJson.Default.ImmutableArrayNamedStyleSnapshot ), "Renaming changed the identity or styles" );
        foreach ( var name in new[] { "Classic", "classic", "my design", "Ｍｙ Ｄｅｓｉｇｎ" }

        )
        {
            var refused = false;
            try
            {
                await session.ChangeBookThemeAsync( new( BookThemeOperation.Save, BookThemes.Rename( renamed, name ) ), ct: TestContext.Current.CancellationToken );
            }
            catch ( BookOperationRefusedException )
            {
                refused = true;
            }

            Assert.True( refused
                && BookThemes.Catalog( session.Project.After! ).Single( theme => theme.Id == mine.Id ).Name == "Renamed", $"The name {name} was accepted" );
        }

        await session.UndoAsync( ct: TestContext.Current.CancellationToken );
        Assert.True( BookThemes.Catalog( session.Project.After! ).Single( theme => theme.Id == mine.Id ).Name == "Mine", "Undo did not restore the old name" );
    }
}
