namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    /// <summary>What the References module asks of this window for its commands and its labels.</summary>
    private sealed class ReferenceHost( StudioWindow window ) : FeatureHost( window ), ICitationCommandHost<Window>, IReferenceNavigationHost<Window>, IReferenceMarkHost
    {
        Window IReferenceCommandHost<Window>.Owner => Window;

        string? IReferenceNavigationHost<Window>.Scan => CurrentScan;

        private string? CurrentScan => Session.Project.PdfContent.IsDefaultOrEmpty ? null : Window._scan.Identity;

        CitationSourceRange? IReferenceCommandHost<Window>.Selection( bool editable ) =>
            Window.ContentEdits.Unavailable( editable, UiText.Lookup ) is null ? CitationSelection.Read( Window.Selections.Peek() ) : null;

        Task ICitationCommandHost<Window>.RunAtSelectionAsync( string command, Func<ICitationSelection, LatestOperation.Ticket, Task> workflow ) =>
            Window.ContentEdits.RunDialogAsync( command, ( context, work ) => workflow( new CitationSelection( Window.ContentEdits, context ), work ) );

        void IReferenceCommandHost<Window>.UpdateCommands() => Window.UpdateContentCommands();

        Task<string?> ICitationCommandHost<Window>.PickLibraryAsync( string title, string[] patterns ) => Window.PickLiveAsync( title, patterns );

        Task<ImmutableArray<byte>> ICitationCommandHost<Window>.ReadLibraryAsync( string path, CancellationToken cancellation ) => Window.Storage.ReadResourceAsync( path, cancellation );

        /// <summary>
        /// The scan's own bytes are rendered and measured page by page off the UI thread (#686). The OCR languages offered are those of
        /// the revision's declared language.
        /// </summary>
        async Task<ReferenceScan?> IReferenceNavigationHost<Window>.ReadScanAsync()
        {
            await Window.PdfTextTask;
            if ( Closed || CurrentScan is not { } scan )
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

        Task IReferenceNavigationHost<Window>.ShowScanPageAsync( int page ) => Window.PdfPages.SetLivePdfPageAsync( page, false );

        Task IReferenceNavigationHost<Window>.ShowScanEvidenceAsync( int page, ReferenceScanRegion? region ) =>
            Window.PdfPages.ShowLabelEvidenceAsync( page, region is null ? null : new Rect( region.Left, region.Top, region.Width, region.Height ) );

        bool IReferenceNavigationHost<Window>.Shows( BookSide side ) => Views[ side ].Host is not null;

        /// <summary>Moves just the selected edition's pane, with synchronization held back.</summary>
        void IReferenceNavigationHost<Window>.SelectText( SourceBuffer buffer, int offset, int endOffset )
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

        Task<bool> IReferenceNavigationHost<Window>.RevealAsync( DocumentLocation start, int length, Func<bool> current ) => Window.RevealSourceRangeAsync( start, length, current );

        Task IReferenceNavigationHost<Window>.OpenAsync( DocumentLocation location, Func<bool> current ) => Window.OpenExplorerLocationAsync( location, current );

        Task IReferenceNavigationHost<Window>.CopyAsync( string text ) => Window.ClipboardService.WriteTextAsync( Window, text );

        /// <summary>Where the application saves to no path (the browser, #686), the save picker's file takes the copy.</summary>
        async Task<ReferenceExportTarget?> IReferenceNavigationHost<Window>.PickExportAsync( Book book )
        {
            var name = FilePatterns.ExportBookFileName( book.Name, State.Mode );
            if ( Window.Storage.SavesToPaths )
                return await Window.SaveLivePathAsync( name, FilePatterns.Epub ) is { } path ? Window.ReferenceExportTo( path ) : null;

            return await Window.Storage.SaveEpubFileAsync( Window.StorageProvider, name ) is { } file
                ? new( file.Name, ( copy, report ) => Window.ExportToBrowserFileAsync( file, copy, report ), file )
                : null;
        }

        void IReferenceNavigationHost<Window>.UpdatePosition() => QueuePosition();

        void IReferenceMarkHost.UpdatePosition() => QueuePosition();

        private void QueuePosition() => Window.PositionIndicator.Queue();

        void IReferenceMarkHost.RedrawMarks()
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

        Book ICitationSelection.Book => Captured.Source.Book;

        CitationSourceRange ICitationSelection.Range => Read( Captured );

        CitationSourceRange ICitationSelection.TextRange => Read( Captured, SourceSelectionState.TextRange( Captured ) );

        bool ICitationSelection.IsCurrent => edits.IsCurrent( context );

        public static CitationSourceRange Read( ContentSelection selection, SourceSelection? range = null )
        {
            var ( anchor, active ) = range ?? selection.Range;
            return new( selection.Source.Buffer, selection.Source.Text, anchor, active );
        }

        Task ICitationSelection.ShowAsync( SourceStructureResult change, string message ) => edits.ShowTransactionAsync( Captured, change, message );

        Task ICitationSelection.EditAsync( Func<string, int, int, CancellationToken, SourceStructureResult> edit, string message, Func<bool> current ) =>
            edits.TransformAsync( Captured, edit, message, current );
    }
}
