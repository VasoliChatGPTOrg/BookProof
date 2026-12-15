using System.Text;
using Vipl.BookProof.Core.Localization;
using Vipl.BookProof.Formatting.Localization;
using Vipl.BookProof.Shell;

namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private BookTheme CurrentBookDesign()
    {
        var themes = DesignCatalog();
        return themes.FirstOrDefault( item => item.Id == _candidateDesign ) ?? themes[ 0 ];
    }

    private ImmutableArray<string> _bookDesignCommands = [];

    private void RegisterBookDesignCommands()
    {
        RegisterBookColorCommands();
        _commandRouter.RegisterPrefix( "apply-design:", id => ChangeDesignAsync( id[ "apply-design:".Length .. ], BookThemeOperation.Apply ), RevisionUnavailable );
        _commandRouter.Register( "apply-book-design", () => ChangeDesignAsync( CurrentBookDesign().Id, BookThemeOperation.Apply ), RevisionUnavailable );
        _commandRouter.Register( "delete-book-design",
            () => ChangeDesignAsync( CurrentBookDesign().Id, BookThemeOperation.Delete ),
            () => RevisionUnavailable() ?? ( BookThemes.IsPreset( CurrentBookDesign() ) ? ErrorText.BuiltinBookThemesAreReadOnly : null ) );
        _commandRouter.Register( [ "new-book-design", "edit-book-design", "duplicate-book-design" ], EditDesignDefinitionAsync, _ => RevisionUnavailable() );
        _commandRouter.Register( "export-book-design", ExportBookDesignAsync, RevisionUnavailable );
        _commandRouter.Register( "restore-book-design", RestoreOriginalDesignAsync,
            () => RevisionUnavailable() ?? ( BookDesignOrigin.IsAvailable( Session.Project.After! ) ? null : ErrorText.TheBookHasNoOriginalDesign ) );
        _commandRouter.Register( "import-book-design", ImportBookDesignAsync, RevisionUnavailable );
        _commandRouter.Register( "rename-book-design", RenameBookDesignAsync,
            () => RevisionUnavailable() ?? ( BookThemes.IsPreset( CurrentBookDesign() ) ? ErrorText.BuiltinBookThemesAreReadOnly : null ) );
        _commandRouter.Register( "preview-book-design",
            async () =>
        {
            var design = CurrentBookDesign();
            var dialog = new RibbonNoticeDialog( FormattingText.PreviewBookDesign, BookThemes.DisplayName( design ), DesignDefinitionDialog.PageSample( design, false ) );
            await dialog.ShowDialog( this );
        },
            RevisionUnavailable );
    }

    private async Task ChangeDesignAsync( string id, BookThemeOperation operation )
    {
        var context = StyleWorkflows.Capture();
        var definition = DesignCatalog().FirstOrDefault( theme => theme.Id == id );
        if ( definition is null )
            return;
        await Session.ChangeBookThemeAsync( new( operation, definition ) );
        _candidateDesign = operation == BookThemeOperation.Delete ? null : id;
        await StyleWorkflows.CompleteAsync( context, operation == BookThemeOperation.Delete ? FormattingText.BookThemeDeleted : FormattingText.BookThemeApplied );
    }

    /// <summary>Restores the stylesheets the book had before its first design; text edits made since then stay, and Undo brings the design back.</summary>
    private async Task RestoreOriginalDesignAsync()
    {
        var context = StyleWorkflows.Capture();
        await Session.RestoreOriginalDesignAsync();
        _candidateDesign = null;
        await StyleWorkflows.CompleteAsync( context, FormattingText.OriginalBookDesignRestored );
    }

    /// <summary>
    /// Writes the selected design as a portable versioned file. The book has no stored palette yet, so the file carries none; the book
    /// itself does not change.
    /// </summary>
    private async Task ExportBookDesignAsync()
    {
        var design = CurrentBookDesign();
        if ( await SaveLivePathAsync( FilePatterns.BookDesignFileName( BookThemes.DisplayName( design ) ), FilePatterns.BookDesignPattern ) is not { } path )
            return;
        await WriteFileAsync( FileWrite.StyleLibrary,
            async () =>
            {
                await Storage.WriteBookDesignAsync( design, null, path, ProtectedFileInputs() );
                GlobalStatus.Text = UiText.Format( FormattingText.BookDesignExported, BookThemes.DisplayName( design ), Path.GetFileName( path ) );
            } );
    }

    /// <summary>
    /// Reads a design file, previews the name it will be saved under and its palette, and saves it as a new definition only after
    /// confirmation. An unreadable or unsupported file changes nothing.
    /// </summary>
    private async Task ImportBookDesignAsync()
    {
        var context = StyleWorkflows.Capture();
        if ( await PickLiveAsync( UiText.RibbonImportBookDesign, [ FilePatterns.BookDesignPattern ] ) is not { } path )
            return;
        var bytes = await Storage.ReadResourceAsync( path, CancellationToken.None );
        var ( design, palette ) = BookDesignFile.Parse( Encoding.UTF8.GetString( bytes.AsSpan() ) );
        var import = BookDesignFile.PreviewImport( context.Book, design, palette );
        if ( !await Dialogs.ImportBookDesignAsync( this, import ) || !StyleWorkflows.IsCurrent( context ) )
            return;
        await Session.ChangeBookThemeAsync( new( BookThemeOperation.Save, import.Design ) );
        _candidateDesign = import.Design.Id;
        await StyleWorkflows.CompleteAsync( context, UiText.Format( FormattingText.BookDesignImported, import.Design.Name ) );
    }

    /// <summary>Renames the selected saved design in one undoable step; its identity, styles, applied state and the book's palette stay.</summary>
    private async Task RenameBookDesignAsync()
    {
        var context = StyleWorkflows.Capture();
        var design = CurrentBookDesign();
        if ( await Dialogs.RenameBookDesignAsync( this, design ) is not { } name || !StyleWorkflows.IsCurrent( context ) )
            return;
        await Session.ChangeBookThemeAsync( new( BookThemeOperation.Save, BookThemes.Rename( design, name ) ) );
        _candidateDesign = design.Id;
        await StyleWorkflows.CompleteAsync( context, UiText.Format( FormattingText.BookDesignRenamed, name.Trim() ) );
    }

    private async Task EditDesignDefinitionAsync( string command )
    {
        var context = StyleWorkflows.Capture();
        var selected = CurrentBookDesign();
        var create = command == "new-book-design" || command == "duplicate-book-design" || BookThemes.IsPreset( selected );
        var initial = command == "new-book-design" ? BookThemes.Capture( context.Book, FormattingText.NewBookTheme )
            : create ? BookThemes.Duplicate( selected, UiText.Format( FormattingText.NamedStyleCopy, BookThemes.DisplayName( selected ) ) ) : selected;
        var result = await Dialogs.DesignDefinitionAsync( this, initial, create );
        if ( result is null || !StyleWorkflows.IsCurrent( context ) )
            return;
        await Session.ChangeBookThemeAsync( new( BookThemeOperation.Save, result ) );
        _candidateDesign = result.Id;
        await StyleWorkflows.CompleteAsync( context, FormattingText.BookThemeSaved );
    }
}
