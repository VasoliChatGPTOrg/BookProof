namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    /// <summary>What the References module asks of this window for its commands and its labels.</summary>
    private sealed class ReferenceHost( StudioWindow window ) : FeatureHost( window ), ICitationCommandHost<Window>, IReferenceNavigationHost<Window>, IReferenceMarkHost
    {
        public Window Owner => Window;

        public string? Scan => Session.Project.PdfContent.IsDefaultOrEmpty ? null : Window._scan.Identity;

        public CitationSourceRange? Selection( bool editable ) =>
            Window.ContentEdits.Unavailable( editable, UiText.Lookup ) is null ? CitationSelection.Read( Window.Selections.Peek() ) : null;

        public Task RunAtSelectionAsync( string command, Func<ICitationSelection, LatestOperation.Ticket, Task> workflow ) =>
            Window.ContentEdits.RunDialogAsync( command, ( context, work ) => workflow( new CitationSelection( Window.ContentEdits, context ), work ) );

        public void UpdateCommands() => Window.UpdateContentCommands();

        public Task<string?> PickLibraryAsync( string title, string[] patterns ) => Window.PickLiveAsync( title, patterns );

        public Task<ImmutableArray<byte>> ReadLibraryAsync( string path, CancellationToken cancellation ) => Window.Storage.ReadResourceAsync( path, cancellation );

        /// <summary>
        /// The scan's own bytes are rendered and measured page by page off the UI thread (#686). The OCR languages offered are those of
        /// the revision's declared language.
        /// </summary>
        public async Task<ReferenceScan?> ReadScanAsync()
        {
            await Window.PdfTextTask;
            if ( Closed || Scan is not { } scan )
                return null;

            var project = Session.Project;
            var pdf = project.PdfContent;
            return new( scan,
                project.PdfName ?? PdfEvidenceText.PDFSource,
                Window.ScanText.Text,
                new( Window._runtime.ScanOcr,
                    ( page, ct ) => Task.Run( () => PdfRasterizer.PageImage( pdf, page, ScanOcrFallback.PageImageDpi ), ct ),
                    ScanOcrFallback.LanguagesFor( TextNormalization.BookLanguage( project.After?.Metadata ?? [] ) ) ),
                ( runs, ct ) => Task.Run( () => TextRegions( pdf, runs, ct ), ct ) );
        }

        /// <summary>The rectangles PDFium measures for runs of the scan's text layer, as the scan regions a label's provenance records.</summary>
        private static ImmutableArray<ReferenceScanRegion?> TextRegions( ImmutableArray<byte> pdf, ImmutableArray<( int Page, int Start, string Text )> runs, CancellationToken ct ) =>
        [
            .. PdfTextReader.Rectangles( pdf, runs, ct )
                .Select( rectangle => rectangle is { } measured ? new ReferenceScanRegion( measured.X, measured.Y, measured.Width, measured.Height ) : null )
        ];

        public Task ShowScanPageAsync( int page ) => Window.PdfPages.SetLivePdfPageAsync( page, false );

        public Task ShowScanEvidenceAsync( int page, ReferenceScanRegion? region ) =>
            Window.PdfPages.ShowLabelEvidenceAsync( page, region is null ? null : new Rect( region.Left, region.Top, region.Width, region.Height ) );

        public bool Shows( BookSide side ) => Views[ side ].Host is not null;

        /// <summary>Moves just the selected edition's pane, with synchronization held back.</summary>
        public void SelectText( SourceBuffer buffer, int offset, int endOffset )
        {
            var side = buffer.Side;
            DocumentLocation start = new( side, buffer.Path )
            {
                SourceOffset = offset,
                BlockIndex = Linked.SourceLocationModel( buffer ).BlockAtAnchor( null, offset )
            };
            using ( Window._synchronizing.Enter() )
            {
                using ( Window._restoringLocations.Enter() )
                {
                    _ = Window.SyncAdapter.Books.PositionSynchronizedBook( buffer, start, 0, true, CancellationToken.None );
                    var view = State.ViewFor( side, buffer.Path );
                    view.Selection = new( start, start with
                    {
                        SourceOffset = endOffset,
                        BlockIndex = null
                    } );
                    view.SelectionStart = offset;
                    view.SelectionEnd = endOffset;
                    Window.Synchronizer.UseCaret( side );
                    if ( Views[ side ].Editors.TryGetValue( buffer.Path, out var code ) )
                    {
                        code.Select( offset, endOffset - offset );
                    }

                    UpdateLayout();
                }
            }
        }

        public Task<bool> RevealAsync( DocumentLocation start, int length, Func<bool> current ) => Window.RevealSourceRangeAsync( start, length, current );

        public Task OpenAsync( DocumentLocation location, Func<bool> current ) => Window.OpenExplorerLocationAsync( location, current );

        public Task CopyAsync( string text ) => Window.ClipboardService.WriteTextAsync( Window, text );

        /// <summary>Where the application saves to no path (the browser, #686), the save picker's file takes the copy.</summary>
        public async Task<ReferenceExportTarget?> PickExportAsync( Book book )
        {
            var name = FilePatterns.ExportBookFileName( book.Name, State.Mode );
            if ( Window.Storage.SavesToPaths )
                return await Window.SaveLivePathAsync( name, FilePatterns.Epub ) is { } path ? Window.ReferenceExportTo( path ) : null;

            return await Window.Storage.SaveEpubFileAsync( Window.StorageProvider, name ) is { } file
                ? new( file.Name, ( copy, report ) => Window.ExportToBrowserFileAsync( file, copy, report ), file )
                : null;
        }

        public void UpdatePosition() => Window.PositionIndicator.Queue();

        public void RedrawMarks()
        {
            Window.CodeView.RedrawSourceMarks();
            foreach ( var flow in Views.DesignFlows )
            {
                flow.RefreshSourceMarks();
            }
        }
    }

    private ReferenceExportTarget ReferenceExportTo( string path ) => new( path,
        ( copy, report ) => Writes.ExportRevisionAsync( ( book, protectedPaths ) => EpubExport.ValidateDestination( book, path, protectedPaths ),
            ( book, protectedPaths ) => Storage.WriteRevisionBytesAsync( book, path, protectedPaths, () => copy( book ) ),
            report ) );

    /// <summary>Writes a reference copy to a path without the locator dialog.</summary>
    internal Task ExportReferencesToAsync( string path, string scheme, bool pageList ) => ReferencePlaces.ExportAsync( ReferenceExportTo( path ), scheme, pageList );

    /// <summary>A Code or Design selection a citation or bibliography dialog was opened for.</summary>
    private sealed class CitationSelection( SourceContentEdits edits, ContentDialogContext context ) : ICitationSelection
    {
        private ContentSelection Captured => context.Selection;

        public Book Book => Captured.Source.Book;

        public CitationSourceRange Range => Read( Captured );

        public CitationSourceRange TextRange => Read( Captured, SourceSelectionState.TextRange( Captured ) );

        public bool IsCurrent => edits.IsCurrent( context );

        public static CitationSourceRange Read( ContentSelection selection, SourceSelection? range = null )
        {
            var ( anchor, active ) = range ?? selection.Range;
            return new( selection.Source.Buffer, selection.Source.Text, anchor, active );
        }

        public Task ShowAsync( SourceStructureResult change, string message ) => edits.ShowTransactionAsync( Captured, change, message );

        public Task EditAsync( Func<string, int, int, CancellationToken, SourceStructureResult> edit, string message, Func<bool> current ) =>
            edits.TransformAsync( Captured, edit, message, current );
    }
}
