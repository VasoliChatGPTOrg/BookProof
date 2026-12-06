namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private BookTheme CurrentBookDesign()
    {
        var themes = DesignCatalog();
        return themes.FirstOrDefault( item => item.Id == _candidateDesign ) ?? themes[ 0 ];
    }

    private void RegisterBookDesignCommands()
    {
        RegisterBookColorCommands();
        AttachSourcePanel();
        RegisterBookmarkCommands();
        _commandRouter.RegisterPrefix( "apply-design:", id => ChangeDesignAsync( id[ "apply-design:".Length .. ], BookThemeOperation.Apply ), RevisionUnavailable );
        _commandRouter.Register( "apply-book-design", () => ChangeDesignAsync( CurrentBookDesign().Id, BookThemeOperation.Apply ), RevisionUnavailable );
        _commandRouter.Register( "delete-book-design",
            () => ChangeDesignAsync( CurrentBookDesign().Id, BookThemeOperation.Delete ),
            () => RevisionUnavailable() ?? ( BookThemes.IsPreset( CurrentBookDesign() ) ? Vipl.BookProof.Core.Localization.ErrorText.BuiltinBookThemesAreReadOnly : null ) );
        _commandRouter.Register( [ "new-book-design", "edit-book-design", "duplicate-book-design" ], EditDesignDefinitionAsync, _ => RevisionUnavailable() );
        _commandRouter.Register( "export-book-design", ExportBookDesignAsync, RevisionUnavailable );
        _commandRouter.Register( "restore-book-design", RestoreOriginalDesignAsync,
            () => RevisionUnavailable() ?? ( BookDesignOrigin.IsAvailable( Session.Project.After! ) ? null : Vipl.BookProof.Core.Localization.ErrorText.TheBookHasNoOriginalDesign ) );
        _commandRouter.Register( "import-book-design", ImportBookDesignAsync, RevisionUnavailable );
        _commandRouter.Register( "rename-book-design", RenameBookDesignAsync,
            () => RevisionUnavailable() ?? ( BookThemes.IsPreset( CurrentBookDesign() ) ? Vipl.BookProof.Core.Localization.ErrorText.BuiltinBookThemesAreReadOnly : null ) );
        _commandRouter.Register( "preview-book-design",
            async () =>
        {
            var design = CurrentBookDesign();
            var dialog = new RibbonNoticeDialog( UiText.PreviewBookDesign, BookThemes.DisplayName( design ), DesignDefinitionDialog.PageSample( design, false ) );
            await dialog.ShowDialog( this ).ConfigureAwait(false);
        },
            RevisionUnavailable );
    }

    private async Task ChangeDesignAsync( string id, BookThemeOperation operation )
    {
        var context = CaptureStyleManagement();
        var definition = DesignCatalog().FirstOrDefault( theme => theme.Id == id );
        if ( definition is null )
            return;
        await Session.ChangeBookThemeAsync( new( operation, definition ) ).ConfigureAwait(false);
        _candidateDesign = operation == BookThemeOperation.Delete ? null : id;
        await CompleteStyleManagementAsync( context, operation == BookThemeOperation.Delete ? UiText.BookThemeDeleted : UiText.BookThemeApplied ).ConfigureAwait(false);
    }

    /// <summary>Restores the stylesheets the book had before its first design; text edits made since then stay, and Undo brings the design back.</summary>
    private async Task RestoreOriginalDesignAsync()
    {
        var context = CaptureStyleManagement();
        await Session.RestoreOriginalDesignAsync().ConfigureAwait(false);
        _candidateDesign = null;
        await CompleteStyleManagementAsync( context, UiText.OriginalBookDesignRestored ).ConfigureAwait(false);
    }

    /// <summary>
    /// Writes the selected design as a portable versioned file. The book has no stored palette yet, so the file carries none; the book
    /// itself does not change.
    /// </summary>
    private async Task ExportBookDesignAsync()
    {
        var design = CurrentBookDesign();
        if ( await SaveLivePathAsync( FilePatterns.BookDesignFileName( BookThemes.DisplayName( design ) ), FilePatterns.BookDesignPattern ).ConfigureAwait(false) is not { } path )
            return;
        await WriteFileAsync( FileWrite.StyleLibrary,
            async () =>
            {
                await Storage.WriteBookDesignAsync( design, null, path, ProtectedFileInputs() ).ConfigureAwait(false);
                GlobalStatus.Text = UiText.Format( UiText.BookDesignExported, BookThemes.DisplayName( design ), Path.GetFileName( path ) );
            } ).ConfigureAwait(false);
    }

    /// <summary>
    /// Reads a design file, previews the name it will be saved under and its palette, and saves it as a new definition only after
    /// confirmation. An unreadable or unsupported file changes nothing.
    /// </summary>
    private async Task ImportBookDesignAsync()
    {
        var context = CaptureStyleManagement();
        if ( await PickLiveAsync( UiText.RibbonImportBookDesign, [ FilePatterns.BookDesignPattern ] ).ConfigureAwait(false) is not { } path )
            return;
        var bytes = await Storage.ReadResourceAsync( path, CancellationToken.None ).ConfigureAwait(false);
        var ( design, palette ) = BookDesignFile.Parse( System.Text.Encoding.UTF8.GetString( bytes.AsSpan() ) );
        var import = BookDesignFile.PreviewImport( context.Book, design, palette );
        if ( !await Dialogs.ImportBookDesignAsync( this, import ).ConfigureAwait(false) || !StyleManagementCurrent( context ) )
            return;
        await Session.ChangeBookThemeAsync( new( BookThemeOperation.Save, import.Design ) ).ConfigureAwait(false);
        _candidateDesign = import.Design.Id;
        await CompleteStyleManagementAsync( context, UiText.Format( UiText.BookDesignImported, import.Design.Name ) ).ConfigureAwait(false);
    }

    /// <summary>Renames the selected saved design in one undoable step; its identity, styles, applied state and the book's palette stay.</summary>
    private async Task RenameBookDesignAsync()
    {
        var context = CaptureStyleManagement();
        var design = CurrentBookDesign();
        if ( await Dialogs.RenameBookDesignAsync( this, design ).ConfigureAwait(false) is not { } name || !StyleManagementCurrent( context ) )
            return;
        await Session.ChangeBookThemeAsync( new( BookThemeOperation.Save, BookThemes.Rename( design, name ) ) ).ConfigureAwait(false);
        _candidateDesign = design.Id;
        await CompleteStyleManagementAsync( context, UiText.Format( UiText.BookDesignRenamed, name.Trim() ) ).ConfigureAwait(false);
    }

    private async Task EditDesignDefinitionAsync( string command )
    {
        var context = CaptureStyleManagement();
        var selected = CurrentBookDesign();
        var create = command == "new-book-design" || command == "duplicate-book-design" || BookThemes.IsPreset( selected );
        var initial = command == "new-book-design" ? BookThemes.Capture( context.Book, UiText.NewBookTheme )
            : create ? BookThemes.Duplicate( selected, UiText.Format( UiText.NamedStyleCopy, BookThemes.DisplayName( selected ) ) ) : selected;
        var result = await Dialogs.DesignDefinitionAsync( this, initial, create ).ConfigureAwait(false);
        if ( result is null || !StyleManagementCurrent( context ) )
            return;
        await Session.ChangeBookThemeAsync( new( BookThemeOperation.Save, result ) ).ConfigureAwait(false);
        _candidateDesign = result.Id;
        await CompleteStyleManagementAsync( context, UiText.BookThemeSaved ).ConfigureAwait(false);
    }
}
