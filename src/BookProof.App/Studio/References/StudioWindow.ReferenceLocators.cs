namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    /// <summary>
    /// The reader's choice to show the canonical references at the caret in the status bar (#608), kept in the project and saved with
    /// it (#686); off until chosen.
    /// </summary>
    internal bool ReferenceStatusVisible => ReferenceViewChoices.StatusVisible( Session.Project );

    /// <summary>
    /// The reader's choice to draw the canonical labels beside the text in Code and Design (#686 "inline Design/Code markers"), kept in
    /// the project beside the status bar choice; off until chosen.
    /// </summary>
    internal bool ReferenceInlineVisible => ReferenceViewChoices.InlineVisible( Session.Project );

    private readonly ReferencePositionStatus _referenceStatus = new();

    /// <summary>The marks last handed to drawing for each revision document, kept while the labels they were made from stand.</summary>
    private readonly Dictionary<string, ( ImmutableArray<ReferenceInlineMarker> Labels, SourceMark[] Marks )> _referenceMarks = new( StringComparer.Ordinal );

    private EditingSession? _referenceMarksPreparing;

    /// <summary>
    /// Finds canonical locators, copies the selected quotation with its locator and exports an EPUB copy with one scheme's markers (#608).
    /// The dialog reads the committed revision and the reference systems as they are when it opens, together with the revision text
    /// selected then; a place it chooses is shown in Code, an export it chooses is written as a separate copy, and nothing else changes.
    /// </summary>
    private async Task ShowReferenceLocatorsAsync()
    {
        var session = Session;
        ReferenceLocatorRequest request = new( session, () => _closed ? null : Session );
        ReferenceSelection? selection = null;
        if ( ActiveBuffer is { Side: BookSide.Revision } buffer && ContentSelectionUnavailable() is null )
        {
            var input = Selections.Peek();
            selection = new( buffer.Path, input.Source.Text, input.Range.Anchor, input.Range.Active );
        }

        // #686: the workbench builds every scheme's reference map off the UI thread before the dialog opens.
        var workbench = await request.OpenAsync( selection, text => ClipboardService.WriteTextAsync( this, text ), ReferenceStatusVisible );
        if ( workbench is null )
            return;
        workbench.ShowInline = ReferenceInlineVisible;
        var choice = await _runtime.ReferenceDialogs.ReferenceLocatorsAsync( this, workbench );
        if ( _closed || !ReferenceEquals( session, Session ) )
            return;
        var notStored = StoreReferenceViewChoices( session, workbench );

        // #686: where the application saves to no path (the browser), the save picker's file takes the copy and is released afterwards.
        IPickedFile? pickedFile = null;
        try
        {
            var message = await request.ApplyAsync( choice,
                RevealReferenceRangeAsync,
                async book => Storage.SavesToPaths ? await ChooseReferenceExportPathAsync( book ) : ( pickedFile = await ChooseReferenceExportFileAsync( book ) )?.Name,
                ( path, scheme, pageList ) => pickedFile is null ? ExportReferencesToAsync( path, scheme, pageList ) : ExportReferencesToFileAsync( pickedFile, scheme, pageList ) );
            if ( ( message ?? notStored ) is { } report )
            {
                GlobalStatus.Text = report;
            }
        }
        finally
        {
            pickedFile?.Dispose();
        }
    }

    /// <summary>Keeps the dialog's two view choices with the project and shows them; the text to report when one could not be kept.</summary>
    private string? StoreReferenceViewChoices( EditingSession session, ReferenceLocatorWorkbench workbench )
    {
        var status = workbench.ShowStatus == ReferenceStatusVisible || ReferenceViewChoices.ShowStatus( session.Project, workbench.ShowStatus );
        PositionIndicator.Queue();
        if ( workbench.ShowInline == ReferenceInlineVisible )
            return status ? null : ReferenceUiText.ReferenceLocatorStatusNotStored;

        var inline = ReferenceViewChoices.ShowInline( session.Project, workbench.ShowInline );
        RedrawReferenceMarks();
        return !status ? ReferenceUiText.ReferenceLocatorStatusNotStored : inline ? null : ReferenceUiText.ReferenceLocatorInlineNotStored;
    }

    /// <summary>
    /// The canonical labels to draw in a document as Code and Design show it now (#686): none unless the reader chose them, none for
    /// the original, and none for a pending or invalid draft, whose offsets are not the committed text. Drawing cannot wait, so labels
    /// whose maps are not built yet are prepared off the UI thread and drawn when they are ready.
    /// </summary>
    private IReadOnlyList<SourceMark> ReferenceMarks( SourceBuffer buffer )
    {
        if ( buffer.Side != BookSide.Revision || !ReferenceInlineVisible )
            return [];
        if ( !_referenceStatus.TryPreparedMarkers( Session, buffer.Path, out var labels ) )
        {
            PrepareReferenceMarks();
            return [];
        }
        if ( _referenceMarks.TryGetValue( buffer.Path, out var drawn ) && drawn.Labels == labels )
            return drawn.Marks;

        SourceMark[] marks = [ .. labels.Select( label => new SourceMark( label.Offset, label.Label, label.Ambiguous ) ) ];
        _referenceMarks[ buffer.Path ] = ( labels, marks );
        return marks;
    }

    /// <summary>Builds the maps of the present book and references once, however many views ask while they are built, then draws the labels.</summary>
    private void PrepareReferenceMarks()
    {
        var session = Session;
        if ( ReferenceEquals( _referenceMarksPreparing, session ) )
            return;

        _referenceMarksPreparing = session;
        Events.Start( async () =>
        {
            // Drawing asked for the labels: they are drawn again after it, never from inside it, however soon the maps are ready.
            await Task.Yield();
            try
            {
                await _referenceStatus.PrepareAsync( session );
            }
            finally
            {
                if ( ReferenceEquals( _referenceMarksPreparing, session ) )
                {
                    _referenceMarksPreparing = null;
                }
            }

            // A book or references replaced while the maps were built are asked for again by this redraw.
            if ( !_closed && ReferenceEquals( session, Session ) )
            {
                RedrawReferenceMarks();
            }
        } );
    }

    /// <summary>Draws the labels again in the open Code and Design views, after the labels, a draft or the choice to show them changed.</summary>
    private void RedrawReferenceMarks()
    {
        CodeView.RedrawSourceMarks();
        foreach ( var flow in Views.DesignFlows )
        {
            flow.RefreshSourceMarks();
        }
    }

    /// <summary>Draws the labels of the changed document again while they are shown.</summary>
    private void RedrawShownReferenceMarks()
    {
        if ( ReferenceInlineVisible )
        {
            RedrawReferenceMarks();
        }
    }

    /// <summary>The marks kept for drawing belong to one session's documents.</summary>
    private void ForgetReferenceMarks()
    {
        _referenceMarks.Clear();
        _referenceMarksPreparing = null;
    }

    private string ReferenceExportName( Book book ) => FilePatterns.ExportBookFileName( book.Name, State.Mode );

    private Task<string?> ChooseReferenceExportPathAsync( Book book ) => SaveLivePathAsync( ReferenceExportName( book ), FilePatterns.Epub );

    private Task<IPickedFile?> ChooseReferenceExportFileAsync( Book book ) => Storage.SaveEpubFileAsync( StorageProvider, ReferenceExportName( book ) );

    /// <summary>
    /// Writes a separate EPUB copy whose text carries the scheme's readable markers and, when asked and allowed, its page list, through the
    /// same checks as Export EPUB (drafts applied, validation, protected inputs); the revision and the project are not changed.
    /// </summary>
    internal Task ExportReferencesToAsync( string path, string scheme, bool pageList )
    {
        var copy = ReferenceCopy( scheme, pageList );
        return Writes.ExportRevisionAsync( ( book, protectedPaths ) => EpubExport.ValidateDestination( book, path, protectedPaths ),
            ( book, protectedPaths ) => Storage.WriteRevisionBytesAsync( book, path, protectedPaths, () => copy.Export( book ) ),
            copy.Describe );
    }

    /// <summary>The same copy written into the file a save picker gave, where the application saves to no path (the browser build, #686).</summary>
    private Task ExportReferencesToFileAsync( IPickedFile file, string scheme, bool pageList )
    {
        var copy = ReferenceCopy( scheme, pageList );
        return ExportToBrowserFileAsync( file, copy.Export, copy.Describe );
    }

    /// <summary>The bytes of a reference copy of a book and, once they are made, what the export reports about them.</summary>
    private ( Func<Book, Task<byte[]>> Export, Func<string?> Describe ) ReferenceCopy( string scheme, bool pageList )
    {
        ReferenceExportReport? report = null;
        return ( async book =>
        {
            var result = await ReferenceExport.ExportAsync( book, Session.Project.References, scheme, pageList );
            report = result.Report;
            return result.Bytes;
        }, () => report?.Describe( Session.Project.References ) );
    }

    /// <summary>
    /// The canonical references at a revision place for the status bar, when the reader chose to show them: none for the original, a
    /// pending or invalid draft (whose offsets are not the committed text) or a resource outside the reading order. The maps are built
    /// off the UI thread and kept until the book or its references change.
    /// </summary>
    private async Task<ImmutableArray<string>> CanonicalReferencesAsync( BookSide side, string path, DocumentLocation location, CancellationToken ct )
    {
        if ( !ReferenceStatusVisible || side != BookSide.Revision )
            return [];

        var buffer = Session.FindBuffer( side, path );
        var offset = buffer is null ? location.SourceOffset : Linked.ResolveSourceOffset( buffer, location, 0 );
        return offset is { } start ? await _referenceStatus.LabelsAsync( Session, path, start, ct ) : [];
    }
}
