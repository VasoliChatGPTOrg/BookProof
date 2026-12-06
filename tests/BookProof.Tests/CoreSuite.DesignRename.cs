namespace Vipl.BookProof.Tests;

internal sealed partial class CoreSuite
{
    private async Task DesignRenameChecks()
    {
        await Test( "Renaming a saved book design keeps its identity and styles and refuses built-in, duplicate and Unicode-equivalent names",
            async () =>
            {
                var ( book, session ) = await ContentsSession().ConfigureAwait( false );
                var mine = BookThemes.Capture( book, "Mine" );
                var other = BookThemes.Capture( book, "My Design" );
                await session.ChangeBookThemeAsync( new( BookThemeOperation.Save, mine ) ).ConfigureAwait( false );
                await session.ChangeBookThemeAsync( new( BookThemeOperation.Save, other ) ).ConfigureAwait( false );

                await session.ChangeBookThemeAsync( new( BookThemeOperation.Save, BookThemes.Rename( mine, "Renamed" ) ) ).ConfigureAwait( false );
                var renamed = BookThemes.Catalog( session.Project.After! ).Single( theme => theme.Id == mine.Id );
                Check( renamed.Name == "Renamed" && System.Text.Json.JsonSerializer.Serialize( renamed.Styles ) == System.Text.Json.JsonSerializer.Serialize( mine.Styles ), "Renaming changed the identity or styles" );

                foreach ( var name in new[] { "Classic", "classic", "my design", "Ｍｙ Ｄｅｓｉｇｎ" } )
                {
                    var refused = false;
                    try
                    {
                        await session.ChangeBookThemeAsync( new( BookThemeOperation.Save, BookThemes.Rename( renamed, name ) ) ).ConfigureAwait( false );
                    }
                    catch ( BookOperationRefusedException )
                    {
                        refused = true;
                    }

                    Check( refused && BookThemes.Catalog( session.Project.After! ).Single( theme => theme.Id == mine.Id ).Name == "Renamed", $"The name {name} was accepted" );
                }

                await session.UndoAsync().ConfigureAwait( false );
                Check( BookThemes.Catalog( session.Project.After! ).Single( theme => theme.Id == mine.Id ).Name == "Mine", "Undo did not restore the old name" );
            } ).ConfigureAwait( false );
    }
}
