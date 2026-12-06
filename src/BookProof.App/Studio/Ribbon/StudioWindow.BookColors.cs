namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private const string BookColorsCommand = "book-colors";
    private const string BookColorsPrefix = BookColorsCommand + ":";
    private const string CustomPalettePrefix = "custom:";

    private void RegisterBookColorCommands()
    {
        _commandRouter.RegisterPrefix( BookColorsPrefix, id => ApplyBookColorsAsync( id[ BookColorsPrefix.Length .. ] ), RevisionUnavailable );
        _commandRouter.Register( BookColorsCommand, ChooseBookColorsAsync, RevisionUnavailable );
        _commandRouter.Register( "use-design-colors", UseDesignColorsAsync,
            () => RevisionUnavailable() ?? ( BookPalette.StylesheetPath( Session.Project.After! ) is null ? Vipl.BookProof.Core.Localization.ErrorText.TheBookHasNoOwnPalette : null ) );
    }

    /// <summary>Removes the book's own palette so its colors follow the applied design again; Undo restores the palette.</summary>
    private async Task UseDesignColorsAsync()
    {
        var context = CaptureStyleManagement();
        await Session.UseDesignColorsAsync().ConfigureAwait(false);
        await CompleteStyleManagementAsync( context, UiText.BookUsesDesignColors ).ConfigureAwait(false);
    }

    private static IEnumerable<string> PresetPaletteNames => BookPalettes.Select( palette => UiText.Lookup( palette.Name ) );

    /// <summary>
    /// Asks for a named custom palette, saves it in the book's palette catalog and applies it in one undoable step; cancelling leaves
    /// the book and the catalog untouched.
    /// </summary>
    private async Task SaveCustomBookColorsAsync()
    {
        var context = CaptureStyleManagement();
        var current = BookPalette.Read( context.Book )?.Colors ?? [ .. BookPalettes[ 0 ].Colors ];
        string[] taken = [ .. PresetPaletteNames, .. BookPalette.CustomPalettes( context.Book ).Select( palette => palette.Name ) ];
        if ( await Dialogs.CustomBookPaletteAsync( this, current, taken ).ConfigureAwait(false) is not { } customPalette || !StyleManagementCurrent( context ) )
            return;
        await Session.SaveCustomPaletteAsync( customPalette, PresetPaletteNames ).ConfigureAwait(false);
        await CompleteStyleManagementAsync( context, UiText.Format( UiText.BookColorsApplied, customPalette.Name ) ).ConfigureAwait(false);
    }

    /// <summary>Asks for one of the book palettes and commits it; cancelling leaves the book as it is.</summary>
    private async Task ChooseBookColorsAsync()
    {
        var options = BookPalettes
            .Select( palette => new ViewChoice<string>( palette.Name, UiText.Lookup( palette.Name ) ) )
            .Concat( BookPalette.CustomPalettes( Session.Project.After! ).Select( palette => new ViewChoice<string>( CustomPalettePrefix + palette.Name, palette.Name ) ) )
            .ToArray();
        if ( await Dialogs.ChooseBookPaletteAsync( this, options ).ConfigureAwait(false) is { } key )
        {
            await ApplyBookColorsAsync( key ).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// Commits the named palette as the book's own color stylesheet, linked after the design so a later design keeps it; one Undo
    /// restores the previous CSS.
    /// </summary>
    private async Task ApplyBookColorsAsync( string key )
    {
        var context = CaptureStyleManagement();
        var palette = key.StartsWith( CustomPalettePrefix, StringComparison.Ordinal )
            ? BookPalette.CustomPalettes( context.Book ).FirstOrDefault( entry => entry.Name == key[ CustomPalettePrefix.Length .. ] )
            : BookPalettes.Where( entry => entry.Name == key ).Select( entry => new BookDesignPalette( UiText.Lookup( entry.Name ), [ .. entry.Colors ] ) ).FirstOrDefault();
        if ( palette is null || !StyleManagementCurrent( context ) )
            return;
        await Session.ApplyBookPaletteAsync( palette ).ConfigureAwait(false);
        await CompleteStyleManagementAsync( context, UiText.Format( UiText.BookColorsApplied, palette.Name ) ).ConfigureAwait(false);
    }
}
