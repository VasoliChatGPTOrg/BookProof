using System.Text;
using AngleSharp.Dom;
using Vipl.BookProof.Formatting.Localization;
using Vipl.BookProof.Ribbon.Rendering;
using Vipl.BookProof.Shell;

namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private FormattingHost FormattingAdapter => field ??= new( this );

    private FormattingDialogs FormattingQuestions => field ??= new( this );

    /// <summary>The style library's workflows, which the Formatting module owns. The window hosts them and shows their dialogs.</summary>
    private StyleLibraryWorkflows StyleWorkflows => field ??= new( FormattingAdapter, FormattingQuestions );

    /// <summary>The workflows of the book's designs and colors, which the Formatting module owns.</summary>
    private BookDesignWorkflows DesignWorkflows => field ??= new( FormattingAdapter, FormattingQuestions );

    /// <summary>The paragraph property, style update and style-from-selection workflows, which the Formatting module owns.</summary>
    private ParagraphPropertyWorkflows ParagraphWorkflows => field ??= new( FormattingAdapter, FormattingQuestions );

    private static IEnumerable<CommandDefinition> NamedStyleCommands( NamedStyle style ) =>
        FormattingGallery.StyleActions( style ).Select( action => new CommandDefinition( action.Id, action.Title, FormattingText.Styles ) );

    /// <summary>Gives the Formatting module's workflows the window's session, selection, status line and files.</summary>
    private sealed class FormattingHost( StudioWindow window ) : FeatureHost( window ), IStyleLibraryHost, IBookDesignHost, IParagraphPropertyHost, IFormattingGalleryHost, ITypographyHost, IParagraphInspectorHost, ICharacterFormattingHost, IDraftStyleHost
    {
        public string? SelectionUnavailable() => Window.ContentSelectionUnavailable();

        public void UpdateContentCommands() => Window.UpdateContentCommands();

        public Task<string?> PickColorAsync() => Window.Dialogs.ColorAsync( Window );

        public bool IsExpected( Exception failure ) => CommandFailurePolicy.IsExpected( failure );

        public DraftStyleOptimizer? Optimizer => Window.SessionParticipants?.Find<DraftStyleOptimizer>();

        public bool Busy => Writing || Window._commandRouter.IsExecuting || Window._inputGate.IsLocked;

        public void CaptureReading() => Window.CaptureWorkspaceReading();

        public void RefreshStyles() => Window.UpdateStyleInspector();

        public IParagraphFields Fields => Window._inspector;

        public IEnumerable<Control> AlignmentControls => Window.AlignmentControls;

        public string FormattingHelp => ShellText.ParagraphFormattingValuesHelp;

        public string RevisionParagraphRequired => UiText.SelectARevisionParagraphInDesignOrCodeFirst;

        public void NavigationChanged( BookSide side ) => Window.NavigationChanged( side, false );

        public void UpdateSelectionCommands() => Window.UpdateCommandAvailability( Window.StyleCommands.SelectionCommands );

        public void ShowParagraphIdentity( IElement paragraph, IElement inspected, bool editable ) => Window.ShowParagraphIdentity( paragraph, inspected, editable );

        public void ShowStructure( BookSide side, string path, DesignDocument model, IElement inspected ) => Window.StructureInspector.Show( side, path, model, inspected );

        public void ShowCharacters( IReadOnlyDictionary<string, string>? characters, Book? book, string? family, string? size ) =>
            Window.FontControls.Show( characters, book, family, size );

        public void ClearSelection()
        {
            Window.FontControls.Clear();
            Window.ClearParagraphIdentity();
            Window.StructureInspector.Clear();
        }

        public Task OpenCssRuleAsync( DocumentLocation location ) => Window.Activity.Track( OpenStylesheetRuleAsync( location ) );

        private async Task OpenStylesheetRuleAsync( DocumentLocation location )
        {
            try
            {
                await Window.OpenExplorerLocationAsync( location );
            }
            catch ( Exception error ) when ( CommandFailurePolicy.IsExpected( error ) )
            {
                Window.ShowOperationFailure( error, FormattingText.Stylesheet );
            }
        }

        public bool DesignFocused => !Window.Selections.UsesCode && Window._activeText?.IsKeyboardFocusWithin == true;

        public void ResumeParagraph( SourceBuffer buffer ) => Window.DesignRanges.ResumeParagraph( buffer );

        public Task<TypographyPreview?> ReviewAsync( TypographyDialogRequest request ) => Window.Dialogs.TypographyAsync( Window, request );

        public Task NavigateAsync( DocumentLocation location ) => Window.OpenExplorerLocationAsync( location );

        public bool CanChangeDesign => Window.RevisionUnavailable() is null;

        public bool Available( string command ) => Window.CommandUnavailable( command ) is null;

        public Task RunAsync( string command ) => Window.ExecuteAsync( command );

        public void RefreshDesignCommands() => Window.UpdateCommandAvailability( Window._bookDesignCommands );

        public bool CanApplyStyle => Window.CanApplyNamedStyle();

        public Button StyleButton( string id, string title ) => Window.Cmd( id, title );

        public void TrackStyleItem( string id, MenuItem item )
        {
            Window.Track( id, item );
            if ( Window._actionsAttached )
            {
                item.Click += ( _, _ ) => Window.StartCommand( id );
            }
        }

        public void UntrackStyleControl( string id, Control control ) => Window.Commands.GetValueOrDefault( id )?.Remove( control );

        public IEnumerable<( string Id, string Title )> DesignActions =>
        [
            ( "edit-book-design", FormattingText.RibbonEditTheme ), ( "duplicate-book-design", ShellText.DuplicateStyle ),
            ( "rename-book-design", ControlsText.RibbonRename ), ( "delete-book-design", ShellText.RibbonDelete )
        ];

        public Button ListAction( string id, string title, string icon, Flyout flyout ) => Window.GalleryRows.Create( id, title, icon, flyout );

        public Control Strip( Control cards, string title, Func<Flyout, Control> expand, Action cancel, bool quick = false ) => RibbonGallery.Create( cards, title, expand, cancel, quick );

        public string RevisionRequired => ControlsText.OpenARevisionEPUBFirst;

        public string SelectedStyleId
        {
            get => Window.StyleInspector.SelectedStyleId;
            set => Window.StyleInspector.SelectedStyleId = value;
        }

        public ParagraphSelection? StyleSelection
        {
            get => Window.StyleInspector.StyleSelection;
            set => Window.StyleInspector.StyleSelection = value;
        }

        public string? ActiveRevisionPath => Window.State is { ActiveSide: BookSide.Revision, ActivePath: { } path } ? path : null;

        public Task RefreshAsync( bool structureChanged ) => structureChanged ? Window.RefreshAfterStructureChangeAsync() : Window.RefreshAfterDraftEditAsync();

        public Task<string?> PickLibraryAsync( string title ) => Window.PickLiveAsync( title, [ FilePatterns.StyleLibraryPattern ] );

        public Task<string?> SaveLibraryPathAsync() => Window.SaveLivePathAsync( FilePatterns.StyleLibraryFileName, FilePatterns.StyleLibraryPattern );

        public async Task<string> ReadLibraryAsync( string path, CancellationToken cancellation ) =>
            Encoding.UTF8.GetString( ( await Window.Storage.ReadResourceAsync( path, cancellation ) ).AsSpan() );

        public Task WriteLibraryAsync( IReadOnlyList<NamedStyle> styles, string path, string written ) => Window.Writes.WriteFileAsync( FileWrite.StyleLibrary,
            async () =>
            {
                await Window.Storage.WriteStyleLibraryAsync( styles, path, Window.ProtectedFileInputs() );
                Window.GlobalStatus.Text = written;
            } );

        public IReadOnlyList<ParagraphPropertyCaption> ParagraphProperties => [ .. ParagraphFormattingFields.Select( entry => new ParagraphPropertyCaption( entry.Property, entry.Label ) ) ];

        public IParagraphDialogTarget CaptureParagraphs() => Window.CaptureParagraphDialog();

        public async Task<bool> TryEditParagraphsAsync( Func<Task> edit )
        {
            try
            {
                await edit();
                return true;
            }
            catch ( Exception error ) when ( CommandFailurePolicy.IsExpected( error ) )
            {
                Window.ShowOperationFailure( error, ControlsText.Paragraph, FormattingText.ParagraphChangeCouldNotBeApplied );
                return false;
            }
        }

        public string? CandidateDesign
        {
            get => Window.Galleries.CandidateDesign;
            set => Window.Galleries.CandidateDesign = value;
        }

        public Task<string?> PickDesignAsync() => Window.PickLiveAsync( FormattingText.RibbonImportBookDesign, [ FilePatterns.BookDesignPattern ] );

        public Task<string?> SaveDesignPathAsync( string designName ) => Window.SaveLivePathAsync( FilePatterns.BookDesignFileName( designName ), FilePatterns.BookDesignPattern );

        public Task<string> ReadDesignAsync( string path, CancellationToken cancellation ) => ReadLibraryAsync( path, cancellation );

        public Task WriteDesignAsync( BookTheme design, string path, string written ) => Window.Writes.WriteFileAsync( FileWrite.StyleLibrary,
            async () =>
            {
                await Window.Storage.WriteBookDesignAsync( design, null, path, Window.ProtectedFileInputs() );
                Window.GlobalStatus.Text = written;
            } );
    }

    /// <summary>Shows the Formatting module's questions as the window's dialogs, which a test may answer instead.</summary>
    private sealed class FormattingDialogs( StudioWindow window ) : IStyleLibraryDialogs, IBookDesignDialogs, IParagraphPropertyDialogs
    {
        public Task<StyleUse?> UsageAsync( string? title, IReadOnlyList<StyleUsageEntry> usage, string selectedStyleId ) =>
            window.Dialogs.StyleUsageAsync( window, title ?? UiText.RibbonStyleUsage, usage, selectedStyleId );

        public Task<StyleInventoryChoice?> InventoryAsync( StyleInventoryRequest request ) => window.Dialogs.StyleInventoryAsync( window, request );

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
            DialogViewWindow.ShowAsync<object?>( window, new RibbonNoticeDialog( FormattingText.PreviewBookDesign, BookThemes.DisplayName( design ), DesignDefinitionDialog.PageSample( design, false ) ) );

        public Task<BookDesignPalette?> CustomPaletteAsync( IReadOnlyList<string> initial, IReadOnlyCollection<string> takenNames ) =>
            window.Dialogs.CustomBookPaletteAsync( window, initial, takenNames );

        public Task<string?> ChoosePaletteAsync( IReadOnlyList<BookPaletteOption> palettes ) =>
            window.Dialogs.ChooseBookPaletteAsync( window, [ .. palettes.Select( palette => new ViewChoice<string>( palette.Key, palette.Name ) ) ] );
    }
}
