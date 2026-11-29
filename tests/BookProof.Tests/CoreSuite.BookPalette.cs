internal sealed partial class CoreSuite
{
    private async Task BookPaletteChecks()
    {
        await Test( "A book palette is its own linked stylesheet, survives applying another design and one Undo restores the prior CSS",
            async () =>
        {
            var ( book, session ) = await ContentsSession();
            var before = book.Resources.ToDictionary( pair => pair.Key, pair => pair.Value.ToArray() );
            BookDesignPalette palette = new( "Ocean", [ "#f1f8fa", "#173847", "#205e78", "#3b889c", "#176c91" ] );
            await session.ApplyBookPaletteAsync( palette );
            var revision = session.Project.After!;
            Check( BookPalette.Read( revision ) is { Name: "Ocean" } read && read.Colors.SequenceEqual( palette.Colors ), "The palette was not read back" );
            var file = Path.GetFileName( BookPalette.StylesheetPath( revision )! );
            bool LinkedLast( Book current ) => current.Documents.All( document => current.GetDocumentSource( document.Path ) is var source
                && source.IndexOf( file, StringComparison.Ordinal ) > source.LastIndexOf( "<link", StringComparison.Ordinal ) );
            Check( LinkedLast( revision ), "The palette was not linked last in every document" );

            await session.ChangeBookThemeAsync( new( BookThemeOperation.Apply, BookThemes.Presets[ 1 ] ) );
            revision = session.Project.After!;
            Check( BookPalette.Read( revision ) is { Name: "Ocean" } && LinkedLast( revision ),
                "Applying a design dropped the palette or moved it before the design" );

            await session.UndoAsync();
            await session.UndoAsync();
            var restored = session.Project.After!;
            Check( BookPalette.Read( restored ) is null && restored.Resources.Count == before.Count && before.All( pair => restored.Resources[ pair.Key ].SequenceEqual( pair.Value ) ),
                "Undo did not restore the prior CSS" );
        } );
    }
}
