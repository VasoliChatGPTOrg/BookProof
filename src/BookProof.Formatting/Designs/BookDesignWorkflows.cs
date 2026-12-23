namespace Vipl.BookProof.Formatting;

/// <summary>
/// The workflows of the book's designs and colors. Each one asks its dialog, checks that the answer still belongs to
/// the book it was asked for, changes the session in one undoable step and reports the result. A cancelled or outdated
/// answer changes nothing.
/// </summary>
public sealed class BookDesignWorkflows( IBookDesignHost host, IBookDesignDialogs dialogs )
{
    private const string CustomPalettePrefix = "custom:";

    private readonly BookStyleTargets _targets = new( host );

    /// <summary>The designs the gallery offers: the book's saved designs after the built-in ones, or the built-in ones without a revision.</summary>
    public ImmutableArray<BookTheme> Catalog() => host.Session.Project.After is { } book ? BookThemes.Catalog( book ) : BookThemes.Presets;

    /// <summary>The design selected in the gallery, or the first design when none is.</summary>
    public BookTheme Current()
    {
        var themes = Catalog();
        return themes.FirstOrDefault( item => item.Id == host.CandidateDesign ) ?? themes[ 0 ];
    }

    public Task ApplyAsync( string id ) => ChangeAsync( id, BookThemeOperation.Apply );

    public Task ApplyCurrentAsync() => ChangeAsync( Current().Id, BookThemeOperation.Apply );

    public Task DeleteCurrentAsync() => ChangeAsync( Current().Id, BookThemeOperation.Delete );

    public Task PreviewCurrentAsync() => dialogs.PreviewDesignAsync( Current() );

    /// <summary>Restores the stylesheets the book had before its first design; text edits made since then stay, and Undo brings the design back.</summary>
    public async Task RestoreOriginalAsync()
    {
        var target = _targets.Capture();
        await host.Session.RestoreOriginalDesignAsync();
        host.CandidateDesign = null;
        await _targets.CompleteAsync( target, FormattingText.OriginalBookDesignRestored );
    }

    /// <summary>
    /// Writes the selected design as a portable versioned file. The book has no stored palette yet, so the file carries none; the book
    /// itself does not change.
    /// </summary>
    public async Task ExportAsync()
    {
        var design = Current();
        var name = BookThemes.DisplayName( design );
        if ( await host.SaveDesignPathAsync( name ) is not { } path )
            return;
        await host.WriteDesignAsync( design, path, ControlsText.Format( FormattingText.BookDesignExported, name, Path.GetFileName( path ) ) );
    }

    /// <summary>
    /// Reads a design file, previews the name it will be saved under and its palette, and saves it as a new definition only after
    /// confirmation. An unreadable or unsupported file changes nothing.
    /// </summary>
    public async Task ImportAsync()
    {
        var target = _targets.Capture();
        if ( await host.PickDesignAsync() is not { } path )
            return;
        var ( design, palette ) = BookDesignFile.Parse( await host.ReadDesignAsync( path, CancellationToken.None ) );
        var import = BookDesignFile.PreviewImport( target.Book, design, palette );
        if ( !await dialogs.ImportDesignAsync( import ) || !_targets.IsCurrent( target ) )
            return;
        await SaveAsync( target, import.Design, ControlsText.Format( FormattingText.BookDesignImported, import.Design.Name ) );
    }

    /// <summary>Renames the selected saved design in one undoable step; its identity, styles, applied state and the book's palette stay.</summary>
    public async Task RenameAsync()
    {
        var target = _targets.Capture();
        var design = Current();
        if ( await dialogs.RenameDesignAsync( design ) is not { } name || !_targets.IsCurrent( target ) )
            return;
        await SaveAsync( target, BookThemes.Rename( design, name ), ControlsText.Format( FormattingText.BookDesignRenamed, name.Trim() ) );
    }

    /// <summary>
    /// Opens the design editor on a capture of the book, a copy of the selected design or the design itself, and saves the
    /// confirmed definition. A built-in design is always edited as a copy.
    /// </summary>
    public async Task EditAsync( BookDesignEdit edit )
    {
        var target = _targets.Capture();
        var selected = Current();
        var create = edit != BookDesignEdit.Modify || BookThemes.IsPreset( selected );
        var initial = edit == BookDesignEdit.New ? BookThemes.Capture( target.Book, FormattingText.NewBookTheme )
            : create ? BookThemes.Duplicate( selected, ControlsText.Format( FormattingText.NamedStyleCopy, BookThemes.DisplayName( selected ) ) ) : selected;
        var result = await dialogs.DefineDesignAsync( initial, create );
        if ( result is null || !_targets.IsCurrent( target ) )
            return;
        await SaveAsync( target, result, FormattingText.BookThemeSaved );
    }

    /// <summary>Removes the book's own palette so its colors follow the applied design again; Undo restores the palette.</summary>
    public async Task UseDesignColorsAsync()
    {
        var target = _targets.Capture();
        await host.Session.UseDesignColorsAsync();
        await _targets.CompleteAsync( target, FormattingText.BookUsesDesignColors );
    }

    /// <summary>
    /// Asks for a named custom palette, saves it in the book's palette catalog and applies it in one undoable step; cancelling leaves
    /// the book and the catalog untouched.
    /// </summary>
    public async Task SaveCustomColorsAsync()
    {
        var target = _targets.Capture();
        var current = BookPalette.Read( target.Book )?.Colors ?? BookColorPresets.All[ 0 ].Colors;
        string[] taken = [ .. BookColorPresets.Names, .. BookPalette.CustomPalettes( target.Book ).Select( palette => palette.Name ) ];
        if ( await dialogs.CustomPaletteAsync( current, taken ) is not { } customPalette || !_targets.IsCurrent( target ) )
            return;
        await host.Session.SaveCustomPaletteAsync( customPalette, BookColorPresets.Names );
        await _targets.CompleteAsync( target, ControlsText.Format( FormattingText.BookColorsApplied, customPalette.Name ) );
    }

    /// <summary>Asks for one of the book palettes and commits it; cancelling leaves the book as it is.</summary>
    public async Task ChooseColorsAsync()
    {
        BookPaletteOption[] options = [ .. PresetPalettes().Concat( CustomPalettes( host.Session.Project.After! ) )
            .Select( entry => new BookPaletteOption( entry.Key, entry.Palette.Name ) ) ];
        if ( await dialogs.ChoosePaletteAsync( options ) is { } key )
        {
            await ApplyColorsAsync( key );
        }
    }

    /// <summary>
    /// Commits the named palette as the book's own color stylesheet, linked after the design so a later design keeps it; one Undo
    /// restores the previous CSS.
    /// </summary>
    public async Task ApplyColorsAsync( string key )
    {
        var target = _targets.Capture();
        var palettes = key.StartsWith( CustomPalettePrefix, StringComparison.Ordinal ) ? CustomPalettes( target.Book ) : PresetPalettes();
        var palette = palettes.FirstOrDefault( entry => entry.Key == key ).Palette;
        if ( palette is null || !_targets.IsCurrent( target ) )
            return;
        await host.Session.ApplyBookPaletteAsync( palette );
        await _targets.CompleteAsync( target, ControlsText.Format( FormattingText.BookColorsApplied, palette.Name ) );
    }

    private static IEnumerable<( string Key, BookDesignPalette Palette )> PresetPalettes() =>
        BookColorPresets.All.Select( preset => ( preset.Key, new BookDesignPalette( preset.Name, preset.Colors ) ) );

    private static IEnumerable<( string Key, BookDesignPalette Palette )> CustomPalettes( Book book ) =>
        BookPalette.CustomPalettes( book ).Select( palette => ( CustomPalettePrefix + palette.Name, palette ) );

    private async Task ChangeAsync( string id, BookThemeOperation operation )
    {
        var target = _targets.Capture();
        var definition = Catalog().FirstOrDefault( theme => theme.Id == id );
        if ( definition is null )
            return;
        await host.Session.ChangeBookThemeAsync( new( operation, definition ) );
        host.CandidateDesign = operation == BookThemeOperation.Delete ? null : id;
        await _targets.CompleteAsync( target, operation == BookThemeOperation.Delete ? FormattingText.BookThemeDeleted : FormattingText.BookThemeApplied );
    }

    private async Task SaveAsync( StyleTarget target, BookTheme design, string message )
    {
        await host.Session.ChangeBookThemeAsync( new( BookThemeOperation.Save, design ) );
        host.CandidateDesign = design.Id;
        await _targets.CompleteAsync( target, message );
    }
}
