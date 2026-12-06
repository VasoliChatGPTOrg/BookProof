namespace Vipl.BookProof.Tests;

internal sealed partial class CoreSuite
{
    /// <summary>A session over the contents fixture with a copy of every resource as opened.</summary>
    private static async Task<( EditingSession Session, Dictionary<string, byte[]> Resources )> ContentsSnapshot()
    {
        var ( book, session ) = await ContentsSession().ConfigureAwait( false );
        return ( session, book.Resources.ToDictionary( pair => pair.Key, pair => pair.Value.ToArray() ) );
    }

    private async Task BookPaletteChecks()
    {
        await Test( "A book palette is its own linked stylesheet, survives another design, gives way to design colors on request and Undo restores each prior CSS",
            async () =>
            {
                var ( session, before ) = await ContentsSnapshot().ConfigureAwait( false );
                BookDesignPalette palette = new( "Ocean", [ "#f1f8fa", "#173847", "#205e78", "#3b889c", "#176c91" ] );
                await session.ApplyBookPaletteAsync( palette ).ConfigureAwait( false );
                var revision = session.Project.After!;
                Check( BookPalette.Read( revision ) is { Name: "Ocean" } read && read.Colors.SequenceEqual( palette.Colors ), "The palette was not read back" );
                var file = Path.GetFileName( BookPalette.StylesheetPath( revision )! );
                Check( LinkedLast( revision ), "The palette was not linked last in every document" );

                await session.ChangeBookThemeAsync( new( BookThemeOperation.Apply, BookThemes.Presets[ 1 ] ) ).ConfigureAwait( false );
                revision = session.Project.After!;
                Check( BookPalette.Read( revision ) is { Name: "Ocean" } && LinkedLast( revision ),
                    "Applying a design dropped the palette or moved it before the design" );

                await session.UseDesignColorsAsync().ConfigureAwait( false );
                revision = session.Project.After!;
                Check( BookPalette.Read( revision ) is null && revision.Documents.All( document => !revision.GetDocumentSource( document.Path ).Contains( file, StringComparison.Ordinal ) ),
                    "Using design colors left the palette or its links" );
                await session.ChangeBookThemeAsync( new( BookThemeOperation.Apply, BookThemes.Presets[ 2 ] ) ).ConfigureAwait( false );
                Check( BookPalette.Read( session.Project.After! ) is null, "A later design switch brought the palette back" );
                await session.UndoAsync().ConfigureAwait( false );
                await session.UndoAsync().ConfigureAwait( false );
                Check( BookPalette.Read( session.Project.After! ) is { Name: "Ocean" }, "Undo did not restore the earlier palette" );

                await session.UndoAsync().ConfigureAwait( false );
                await session.UndoAsync().ConfigureAwait( false );
                var restored = session.Project.After!;
                Check( BookPalette.Read( restored ) is null && restored.Resources.Count == before.Count && before.All( pair => restored.Resources[ pair.Key ].SequenceEqual( pair.Value ) ),
                    "Undo did not restore the prior CSS" );
                return;

                bool LinkedLast( Book current ) => current.Documents.All( document => current.GetDocumentSource( document.Path ) is var source
                    && source.IndexOf( file, StringComparison.Ordinal ) > source.LastIndexOf( "<link", StringComparison.Ordinal ) );
            } ).ConfigureAwait( false );

        // Issue #256: a named custom palette is saved and applied, and a duplicate, reserved or invalid one is refused. Issue #500
        // (TD-53): the invalid palette shares nothing with the saved one, so it is constructed instead of copied with every member
        // replaced.
        await Test( "Custom palettes are saved in the book's catalog and applied, refuse duplicate, reserved and invalid entries and undo both",
            async () =>
            {
                var ( session, before ) = await ContentsSnapshot().ConfigureAwait( false );
                BookDesignPalette custom = new( "House", [ "#ffffff", "#111111", "#222222", "#333333", "#444444" ] );
                await session.SaveCustomPaletteAsync( custom, [ "Office" ] ).ConfigureAwait( false );
                Check( BookPalette.CustomPalettes( session.Project.After! ).Single().Name == "House" && BookPalette.Read( session.Project.After! ) is { Name: "House" },
                    "The custom palette was not saved and applied" );
                foreach ( var refused in new[]
                         {
                             custom with
                             {
                                 Name = "house"
                             }, custom with
                             {
                                 Name = "Office"
                             }, new BookDesignPalette( "Other", [ "#fff", "#111", "#222", "#333", "red" ] )
                         } )
                {
                    var rejected = false;
                    try
                    {
                        await session.SaveCustomPaletteAsync( refused, [ "Office" ] ).ConfigureAwait( false );
                    }
                    catch ( Exception error ) when ( error is BookOperationRefusedException or InvalidDataException )
                    {
                        rejected = true;
                    }

                    Check( rejected && BookPalette.CustomPalettes( session.Project.After! ).Length == 1, "An invalid custom palette was saved: " + refused.Name );
                }

                await session.UndoAsync().ConfigureAwait( false );
                var restored = session.Project.After!;
                Check( restored.Resources.Count == before.Count && BookPalette.CustomPalettes( restored ).IsEmpty && BookPalette.Read( restored ) is null, "Undo did not remove the palette and catalog" );
            } ).ConfigureAwait( false );
    }
}
