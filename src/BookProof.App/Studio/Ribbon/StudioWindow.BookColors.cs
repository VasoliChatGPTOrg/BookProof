namespace BookProof.App;

public sealed partial class StudioWindow
{
    private const string BookColorsCommand = "book-colors";
    private const string BookColorsPrefix = BookColorsCommand + ":";

    private void RegisterBookColorCommands()
    {
        _commandRouter.RegisterPrefix( BookColorsPrefix, id => ApplyBookColorsAsync( id[ BookColorsPrefix.Length .. ] ), RevisionUnavailable );
        _commandRouter.Register( BookColorsCommand, ChooseBookColorsAsync, RevisionUnavailable );
        _commandRouter.Register( "use-design-colors", UseDesignColorsAsync,
            () => RevisionUnavailable() ?? ( BookPalette.StylesheetPath( Session.Project.After! ) is null ? BookProof.Core.Localization.ErrorText.TheBookHasNoOwnPalette : null ) );
    }

    /// <summary>Removes the book's own palette so its colors follow the applied design again; Undo restores the palette.</summary>
    private async Task UseDesignColorsAsync()
    {
        var context = CaptureStyleManagement();
        await Session.UseDesignColorsAsync();
        await CompleteStyleManagementAsync( context, UiText.BookUsesDesignColors );
    }

    /// <summary>Asks for one of the book palettes and commits it; cancelling leaves the book as it is.</summary>
    private async Task ChooseBookColorsAsync()
    {
        var options = BookPalettes.Select( palette => new ViewChoice<string>( palette.Name, UiText.Resources.GetString( palette.Name )! ) ).ToArray();
        if ( await Dialogs.ChooseBookPaletteAsync( this, options ) is { } key )
        {
            await ApplyBookColorsAsync( key );
        }
    }

    /// <summary>
    /// Commits the named palette as the book's own color stylesheet, linked after the design so a later design keeps it; one Undo
    /// restores the previous CSS.
    /// </summary>
    private async Task ApplyBookColorsAsync( string key )
    {
        var context = CaptureStyleManagement();
        var ( name, colors ) = BookPalettes.FirstOrDefault( palette => palette.Name == key );
        if ( name is null || !StyleManagementCurrent( context ) )
            return;
        var title = UiText.Resources.GetString( name )!;
        await Session.ApplyBookPaletteAsync( new( title, [ .. colors ] ) );
        await CompleteStyleManagementAsync( context, UiText.Format( UiText.BookColorsApplied, title ) );
    }
}
