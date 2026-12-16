using System.Text;
using Vipl.BookProof.Ribbon.Rendering;
using Vipl.BookProof.Formatting.Localization;
using Vipl.BookProof.Shell;

namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private FormattingHost FormattingAdapter => field ??= new( this );

    private FormattingDialogs FormattingQuestions => field ??= new( this );

    /// <summary>Captures and completes the style operations the window still runs itself.</summary>
    private BookStyleTargets StyleTargets => field ??= new( FormattingAdapter );

    /// <summary>The style library's workflows, which the Formatting module owns. The window hosts them and shows their dialogs.</summary>
    private StyleLibraryWorkflows StyleWorkflows => field ??= new( FormattingAdapter, FormattingQuestions );

    /// <summary>The workflows of the book's designs and colors, which the Formatting module owns.</summary>
    private BookDesignWorkflows DesignWorkflows => field ??= new( FormattingAdapter, FormattingQuestions );

    /// <summary>The paragraph property, style update and style-from-selection workflows, which the Formatting module owns.</summary>
    private ParagraphPropertyWorkflows ParagraphWorkflows => field ??= new( FormattingAdapter, FormattingQuestions );

    private static IEnumerable<CommandDefinition> NamedStyleCommands( NamedStyle style )
    {
        var name = BookStyles.DisplayName( style );
        yield return new( StyleCommands.SelectPrefix + style.Id, UiText.Format( FormattingText.ApplyNamedStyleCommand, name ), FormattingText.Styles );
        yield return new( StyleCommands.ModifyPrefix + style.Id, UiText.Format( FormattingText.ModifyNamedStyleAction, name ), FormattingText.Styles );
        yield return new( StyleCommands.DuplicatePrefix + style.Id, UiText.Format( FormattingText.DuplicateNamedStyleAction, name ), FormattingText.Styles );
        yield return new( StyleCommands.RenamePrefix + style.Id, UiText.Format( FormattingText.RenameNamedStyleAction, name ), FormattingText.Styles );
        yield return new( StyleCommands.DeletePrefix + style.Id, UiText.Format( FormattingText.DeleteNamedStyleAction, name ), FormattingText.Styles );
        yield return new( StyleCommands.UpdatePrefix + style.Id, UiText.Format( FormattingText.UpdateStyleToMatchSelection, name ), FormattingText.Styles );
    }

    /// <summary>Gives the Formatting module's workflows the window's session, selection, status line and files.</summary>
    private sealed class FormattingHost( StudioWindow window ) : IStyleLibraryHost, IBookDesignHost, IParagraphPropertyHost, IFormattingGalleryHost, ITypographyHost
    {
        public EditingSession Session => window.Session;
        public bool DesignFocused => !window.Selections.UsesCode && window._activeText?.IsKeyboardFocusWithin == true;
        public void ResumeParagraph( SourceBuffer buffer ) => window.ResumeContentParagraph( buffer );
        public Task<T> ShowAsync<T>( DialogView view ) => DialogViewWindow.ShowAsync<T>( window, view );
        public Task<TypographyPreview?> ReviewAsync( TypographyDialogRequest request ) => window.Dialogs.TypographyAsync( window, request );
        public Task NavigateAsync( DocumentLocation location ) => window.OpenExplorerLocationAsync( location );
        public DocumentViews Views => window.Views;
        public bool CanChangeDesign => window.RevisionUnavailable() is null;
        public bool Available( string command ) => window.CommandUnavailable( command ) is null;
        public Task RunAsync( string command ) => window.ExecuteAsync( command );
        public void RefreshDesignCommands() => window.UpdateCommandAvailability( window._bookDesignCommands );
        public IEnumerable<( string Id, string Title )> StyleActions( NamedStyle style ) =>
            NamedStyleCommands( style ).Skip( 1 ).Select( action => ( action.Id, action.Title ) );

        public IEnumerable<( string Id, string Title )> DesignActions =>
        [
            ( "edit-book-design", FormattingText.RibbonEditTheme ), ( "duplicate-book-design", ShellText.DuplicateStyle ),
            ( "rename-book-design", ControlsText.RibbonRename ), ( "delete-book-design", ShellText.RibbonDelete )
        ];

        public Button ListAction( string id, string title, string icon, Flyout flyout ) => window.GalleryListAction( id, title, icon, flyout );

        public Control Strip( Control cards, string title, Func<Flyout, Control> expand, Action cancel ) => RibbonGallery.Create( cards, title, expand, cancel );

        public bool Closed => window._closed;

        public string RevisionRequired => ControlsText.OpenARevisionEPUBFirst;

        public string SelectedStyleId
        {
            get => window._selectedStyleId;
            set => window._selectedStyleId = value;
        }

        public ParagraphSelection? StyleSelection
        {
            get => window.StyleSelection;
            set => window.StyleSelection = value;
        }

        public string? ActiveRevisionPath => window.State is { ActiveSide: BookSide.Revision, ActivePath: { } path } ? path : null;

        public string LiveRevisionSource( Book book, string path ) => window.LiveRevisionSource( book, path );

        public Task RunAsync( Func<LatestOperation.Ticket, Task> workflow ) => window._sourceEdits.RunAsync( workflow );

        public void Report( string status ) => window.GlobalStatus.Text = status;

        public Task RefreshAsync( bool structureChanged ) => structureChanged ? window.RefreshAfterStructureChangeAsync() : window.RefreshAfterDraftEditAsync();

        public Task<string?> PickLibraryAsync( string title ) => window.PickLiveAsync( title, [ FilePatterns.StyleLibraryPattern ] );

        public Task<string?> SaveLibraryPathAsync() => window.SaveLivePathAsync( FilePatterns.StyleLibraryFileName, FilePatterns.StyleLibraryPattern );

        public async Task<string> ReadLibraryAsync( string path, CancellationToken cancellation ) =>
            Encoding.UTF8.GetString( ( await window.Storage.ReadResourceAsync( path, cancellation ) ).AsSpan() );

        public Task WriteLibraryAsync( IReadOnlyList<NamedStyle> styles, string path, string written ) => window.Writes.WriteFileAsync( FileWrite.StyleLibrary,
            async () =>
            {
                await window.Storage.WriteStyleLibraryAsync( styles, path, window.ProtectedFileInputs() );
                window.GlobalStatus.Text = written;
            } );

        public IReadOnlyList<ParagraphPropertyCaption> ParagraphProperties => [ .. ParagraphFormattingFields.Select( entry => new ParagraphPropertyCaption( entry.Property, entry.Label ) ) ];

        public bool Refused( string command ) => window.CommandRefused( command );

        public IParagraphDialogTarget CaptureParagraphs() => window.CaptureParagraphDialog();

        public Task ChangeSelectedParagraphsAsync( string command, Func<ParagraphSelection, ImmutableArray<int>, Task> change, string status ) =>
            window.ChangeParagraphsAsync( command, change, status );

        public string? CandidateDesign
        {
            get => window.Galleries.CandidateDesign;
            set => window.Galleries.CandidateDesign = value;
        }

        public Task<string?> PickDesignAsync() => window.PickLiveAsync( FormattingText.RibbonImportBookDesign, [ FilePatterns.BookDesignPattern ] );

        public Task<string?> SaveDesignPathAsync( string designName ) => window.SaveLivePathAsync( FilePatterns.BookDesignFileName( designName ), FilePatterns.BookDesignPattern );

        public Task<string> ReadDesignAsync( string path, CancellationToken cancellation ) => ReadLibraryAsync( path, cancellation );

        public Task WriteDesignAsync( BookTheme design, string path, string written ) => window.Writes.WriteFileAsync( FileWrite.StyleLibrary,
            async () =>
            {
                await window.Storage.WriteBookDesignAsync( design, null, path, window.ProtectedFileInputs() );
                window.GlobalStatus.Text = written;
            } );
    }

    /// <summary>Shows the Formatting module's questions as the window's dialogs, which a test may answer instead.</summary>
    private sealed class FormattingDialogs( StudioWindow window ) : IStyleLibraryDialogs, IBookDesignDialogs, IParagraphPropertyDialogs
    {
        public Task<NamedStyle?> EditAsync( NamedStyle style, bool create, StyleEditorContext context ) => window.Dialogs.StyleAsync( window, style, create, context );

        public Task<string?> RenameAsync( NamedStyle style ) => window.Dialogs.RenameStyleAsync( window, style );

        public Task<StyleReplacementChoice?> ReplaceAsync( StyleCatalogRequest catalog, string? activePath, Func<string, string, string?, StyleReplacementPreview> preview ) =>
            window.Dialogs.StyleReplacementAsync( window, catalog, activePath, preview );

        public Task<StyleMergeChoice?> MergeAsync( StyleCatalogRequest catalog, ImmutableArray<ImmutableArray<NamedStyle>> candidates,
            Func<string, IReadOnlyCollection<string>, StyleMergePreview> preview ) => window.Dialogs.StyleMergeAsync( window, catalog, candidates, preview );

        public Task<ImmutableArray<string>?> ExportAsync( IReadOnlyList<NamedStyle> styles ) => window.Dialogs.StyleExportAsync( window, styles );

        public Task<ImmutableArray<StyleImportAction>?> ImportAsync( ImmutableArray<StyleImportEntry> entries ) => window.Dialogs.StyleImportAsync( window, entries );

        public Task<UnusedStyleRemoval?> RemoveUnusedAsync( UnusedStyles unused ) => window.Dialogs.UnusedStylesAsync( window, unused );

        public Task<BookThemeChange?> ThemesAsync( BookThemeRequest request ) => window.Dialogs.BookThemesAsync( window, request );

        public Task<ImmutableDictionary<string, string>?> PropertiesAsync( ParagraphFormatRequest request ) => window.Dialogs.ParagraphFormattingAsync( window, request );

        public Task<ImmutableDictionary<string, string>?> StyleUpdateAsync( StyleUpdatePreview preview ) => window.Dialogs.StyleUpdateAsync( window, preview );

        public Task<StyleFromSelectionChoice?> StyleFromSelectionAsync( StyleSeed seed, string suggestedName ) => window.Dialogs.StyleFromSelectionAsync( window, seed, suggestedName );

        public Task<BookTheme?> DefineDesignAsync( BookTheme initial, bool create ) => window.Dialogs.DesignDefinitionAsync( window, initial, create );

        public Task<string?> RenameDesignAsync( BookTheme design ) => window.Dialogs.RenameBookDesignAsync( window, design );

        public Task<bool> ImportDesignAsync( BookDesignImport import ) => window.Dialogs.ImportBookDesignAsync( window, import );

        public Task PreviewDesignAsync( BookTheme design ) =>
            new DialogViewWindow( new RibbonNoticeDialog( FormattingText.PreviewBookDesign, BookThemes.DisplayName( design ), DesignDefinitionDialog.PageSample( design, false ) ) ).ShowDialog( window );

        public Task<BookDesignPalette?> CustomPaletteAsync( IReadOnlyList<string> initial, IReadOnlyCollection<string> takenNames ) =>
            window.Dialogs.CustomBookPaletteAsync( window, initial, takenNames );

        public Task<string?> ChoosePaletteAsync( IReadOnlyList<BookPaletteOption> palettes ) =>
            window.Dialogs.ChooseBookPaletteAsync( window, [ .. palettes.Select( palette => new ViewChoice<string>( palette.Key, palette.Name ) ) ] );
    }
}
