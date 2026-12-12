namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private const string ReferenceLocatorsCommand = "reference-locators";

    /// <summary>The reader's choice to show the canonical references at the caret in the status bar (#608); off until chosen.</summary>
    internal bool ReferenceStatusVisible { get; private set; }

    private readonly ReferencePositionStatus _referenceStatus = new();

    private void RegisterReferenceLocatorsCommand() => _commandRouter.Register( ReferenceLocatorsCommand, ShowReferenceLocatorsAsync,
        () => RevisionUnavailable() ?? ( Session.Project.References.Schemes.IsEmpty ? ReferenceUiText.ReferenceLocatorsNoSchemes : null ) );

    /// <summary>
    /// Finds canonical locators, copies the selected quotation with its locator and exports an EPUB copy with one scheme's markers (#608).
    /// The dialog reads the committed revision and the reference systems as they are when it opens, together with the revision text
    /// selected then; a place it chooses is shown in Code, an export it chooses is written as a separate copy, and nothing else changes.
    /// </summary>
    private async Task ShowReferenceLocatorsAsync()
    {
        var session = Session;
        if ( session.Project.After is not { } book )
            return;

        var library = session.Project.References;
        var version = session.ChangeVersion;
        ReferenceSelection? selection = null;
        if ( ActiveBuffer is { Side: BookSide.Revision } buffer && ContentSelectionUnavailable() is null )
        {
            var input = PeekContentSelection();
            selection = new( buffer.Path, input.Source.Text, input.Range.Anchor, input.Range.Active );
        }

        ReferenceLocatorWorkbench workbench = new( book, library, selection, text => ClipboardService.WriteTextAsync( this, text ) )
        {
            ShowStatus = ReferenceStatusVisible
        };
        var choice = await _runtime.ReferenceDialogs.ReferenceLocatorsAsync( this, workbench );
        if ( _closed )
            return;
        if ( workbench.ShowStatus != ReferenceStatusVisible )
        {
            ReferenceStatusVisible = workbench.ShowStatus;
            QueuePositionStatus();
        }

        if ( choice is null )
            return;
        if ( !ReferenceEquals( session, Session ) || !ReferenceEquals( book, session.Project.After ) || !ReferenceEquals( library, session.Project.References ) ||
            version != session.ChangeVersion )
        {
            GlobalStatus.Text = ReferenceUiText.ReferenceLocatorsContextChanged;
            return;
        }

        if ( choice.ExportScheme is { } scheme )
        {
            await ExportReferencesAsync( book, scheme, choice.PageList );
            return;
        }

        if ( choice.Start is not { } start )
            return;
        if ( session.FindBuffer( BookSide.Revision, start.Path ) is { Modified: true } )
        {
            GlobalStatus.Text = ReferenceUiText.ReferenceLocatorsContextChanged;
            return;
        }

        var length = choice.End is { } end && end.Path == start.Path ? end.Offset - start.Offset : 0;
        if ( await RevealSourceRangeAsync( new DocumentLocation( BookSide.Revision, start.Path )
        {
            SourceOffset = start.Offset
        }, length ) )
        {
            GlobalStatus.Text = UiText.Format( ReferenceUiText.ReferenceLocatorShown, choice.Label ?? "", start.Path );
        }
    }

    private async Task ExportReferencesAsync( Book book, string scheme, bool pageList )
    {
        if ( OperatingSystem.IsBrowser() )
        {
            GlobalStatus.Text = ReferenceUiText.ReferenceExportBrowser;
            return;
        }

        var session = Session;
        var path = await SaveLivePathAsync( FilePatterns.ExportBookFileName( book.Name, State.Mode ), FilePatterns.Epub );
        if ( path is null || !ReplacementSessionCurrent( session ) )
            return;

        await ExportReferencesToAsync( path, scheme, pageList );
    }

    /// <summary>
    /// Writes a separate EPUB copy whose text carries the scheme's readable markers and, when asked and allowed, its page list, through the
    /// same checks as Export EPUB (drafts applied, validation, protected inputs); the revision and the project are not changed.
    /// </summary>
    internal Task ExportReferencesToAsync( string path, string scheme, bool pageList )
    {
        ReferenceExportReport? report = null;
        return ExportRevisionAsync( ( book, protectedPaths ) => EpubExport.ValidateDestination( book, path, protectedPaths ),
            ( book, protectedPaths ) => Storage.WriteRevisionBytesAsync( book,
                path,
                protectedPaths,
                async () =>
            {
                var result = await ReferenceExport.ExportAsync( book, Session.Project.References, scheme, pageList );
                report = result.Report;
                return result.Bytes;
            } ),
            () => report?.Describe( Session.Project.References ) );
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
        var offset = buffer is null ? location.SourceOffset : ResolveSourceOffset( buffer, location, 0 );
        return offset is { } start ? await _referenceStatus.LabelsAsync( Session, path, start, ct ) : [];
    }
}
