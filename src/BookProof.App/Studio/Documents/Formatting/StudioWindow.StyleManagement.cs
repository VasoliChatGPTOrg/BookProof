using System.Text;
using Vipl.BookProof.Formatting;
using Vipl.BookProof.Formatting.Localization;
using Vipl.BookProof.Shell;

namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    /// <summary>The style library's workflows, which the Formatting module owns. The window hosts them and shows their dialogs.</summary>
    private StyleLibraryWorkflows StyleWorkflows => field ??= new( new StyleLibraryHost( this ), new StyleLibraryDialogs( this ) );

    private static IEnumerable<CommandDefinition> NamedStyleCommands( NamedStyle style )
    {
        var name = BookStyles.DisplayName( style );
        yield return new( StyleCommands.SelectPrefix + style.Id, UiText.Format( FormattingText.ApplyNamedStyleCommand, name ), UiText.Styles );
        yield return new( StyleCommands.ModifyPrefix + style.Id, UiText.Format( FormattingText.ModifyNamedStyleAction, name ), UiText.Styles );
        yield return new( StyleCommands.DuplicatePrefix + style.Id, UiText.Format( FormattingText.DuplicateNamedStyleAction, name ), UiText.Styles );
        yield return new( StyleCommands.RenamePrefix + style.Id, UiText.Format( FormattingText.RenameNamedStyleAction, name ), UiText.Styles );
        yield return new( StyleCommands.DeletePrefix + style.Id, UiText.Format( FormattingText.DeleteNamedStyleAction, name ), UiText.Styles );
        yield return new( StyleCommands.UpdatePrefix + style.Id, UiText.Format( FormattingText.UpdateStyleToMatchSelection, name ), UiText.Styles );
    }

    /// <summary>Gives the style library the window's session, selection, status line and files.</summary>
    private sealed class StyleLibraryHost( StudioWindow window ) : IStyleLibraryHost
    {
        public EditingSession Session => window.Session;

        public bool Closed => window._closed;

        public string RevisionRequired => UiText.OpenARevisionEPUBFirst;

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

        public Task WriteLibraryAsync( IReadOnlyList<NamedStyle> styles, string path, string written ) => window.WriteFileAsync( FileWrite.StyleLibrary,
            async () =>
            {
                await window.Storage.WriteStyleLibraryAsync( styles, path, window.ProtectedFileInputs() );
                window.GlobalStatus.Text = written;
            } );
    }

    /// <summary>Shows the style library's questions as the window's dialogs, which a test may answer instead.</summary>
    private sealed class StyleLibraryDialogs( StudioWindow window ) : IStyleLibraryDialogs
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
    }
}
