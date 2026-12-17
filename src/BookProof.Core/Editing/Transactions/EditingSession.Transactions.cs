namespace Vipl.BookProof.Core;

public sealed partial class EditingSession
{
    /// <summary>Commits a staged revision and its source offset maps together in a single history entry.</summary>
    public async Task<ImmutableArray<SourceFileTransformation>> TransformRevisionAsync(
        Func<Book, CancellationToken, Task<( Book Revision, ImmutableArray<SourceFileTransformation> Files )>> transform,
        string staleMessage, CancellationToken ct = default )
    {
        ArgumentNullException.ThrowIfNull( transform );
        ImmutableArray<SourceFileTransformation> files = [];
        await RevisionTransactionAsync( async ( book, token ) =>
        {
            var result = await transform( book, token ).ConfigureAwait( false );
            files = result.Files;
            return new RevisionEdit( result.Revision, files );
        },
            staleMessage,
            ct );
        return files;
    }

    private sealed record RevisionEdit( Book Book, ImmutableArray<SourceFileTransformation> Transformations,
        ( string From, string To )? ResourceMove = null, CitationLibrary? Citations = null );

    /// <summary>
    /// Refuses an edit of content that is not an open, writable document of the revision, or whose draft is invalid.
    /// A feature outside Core calls it before it reads the draft its edit starts from.
    /// </summary>
    public void RequireRevisionContent( SourceBuffer buffer )
    {
        if ( !Buffers.Contains( buffer ) || buffer.Side != BookSide.Revision || buffer.ReadOnly || Project.After?.FindDocument( buffer.Path ) is null )
        {
            throw new BookOperationRefusedException( ErrorText.TheOriginalIsReadOnly );
        }
        if ( buffer.Error is not null )
        {
            throw new InvalidDataException( ErrorText.ContentRequiresValidDrafts );
        }
    }

    /// <summary>
    /// Runs a feature's edit of the revision as one undoable transaction. The edit receives a staged copy of the book
    /// with the valid drafts applied; the session validates the result, commits it with one history step and refuses
    /// with <paramref name="staleMessage"/> when the book, a draft or a review decision changed meanwhile. A feature
    /// outside Core changes the revision only through this method.
    /// </summary>
    public Task EditRevisionAsync( Func<Book, CancellationToken, Task> edit, string staleMessage, CancellationToken ct = default )
        => RevisionTransactionAsync( edit, staleMessage, ct );

    /// <summary>Runs a synchronous edit of the revision as one undoable transaction, under the same contract.</summary>
    public Task EditRevisionAsync( Action<Book> edit, string staleMessage, CancellationToken ct = default )
        => RevisionTransactionAsync( ( book, _ ) =>
        {
            edit( book );
            return Task.CompletedTask;
        }, staleMessage, ct );

    /// <summary>
    /// Runs an edit that returns the book to commit, under the same contract. An edit that adds or removes files reloads
    /// the book, so the result may be another instance than the staged copy the edit received.
    /// </summary>
    public Task ReplaceRevisionAsync( Func<Book, CancellationToken, Task<Book>> edit, string staleMessage, CancellationToken ct = default )
        => RevisionTransactionAsync( edit, staleMessage, ct );

    /// <summary>
    /// Runs an edit of the revision that also replaces the citation library, as one undoable transaction under the same
    /// contract. The edit returns the library to commit with the book, or null to keep the current one; every new or
    /// moved anchor of the returned library must resolve in the committed book exactly where it was saved.
    /// </summary>
    public Task EditRevisionWithCitationsAsync( Func<Book, CancellationToken, Task<CitationLibrary?>> edit, string staleMessage, CancellationToken ct = default )
        => RevisionTransactionAsync( async ( book, token ) => new RevisionEdit( book, [], Citations: await edit( book, token ).ConfigureAwait( false ) ), staleMessage, ct );

    private Task RevisionTransactionAsync( Func<Book, CancellationToken, Task> edit, string staleMessage, CancellationToken ct )
        => RevisionTransactionAsync( async ( book, token ) =>
        {
            await edit( book, token ).ConfigureAwait( false );
            return book;
        }, staleMessage, ct );

    public async Task<SourceStructureResult> EditSelectedStructureAsync( SourceBuffer buffer,
        Func<Book, string, ValidationProfile, CancellationToken, Task<SourceStructureResult>> edit, string staleMessage, CancellationToken ct )
    {
        RequireRevisionContent( buffer );
        var source = buffer.Draft;
        var profile = Project.Profile;
        SourceStructureResult? result = null;
        await RevisionTransactionAsync( async ( book, token ) =>
        {
            if ( book.GetDocumentSource( buffer.Path ) != source )
            {
                throw new BookOperationRefusedException( staleMessage );
            }
            result = await edit( book, source, profile, token ).ConfigureAwait( false );
        },
            staleMessage,
            ct ).ConfigureAwait( false );
        return result ?? throw new InvalidOperationException( staleMessage );
    }

    public Task<SourceStructureResult> EditSelectedXhtmlAsync( SourceBuffer buffer,
        Func<string, ValidationProfile, CancellationToken, SourceStructureResult> edit, CancellationToken ct )
        => EditSelectedStructureAsync( buffer,
            async ( book, source, profile, token ) =>
        {
            var result = edit( source, profile, token );
            var findings = EditConformance.Findings( book, profile, token );
            await book.ReplaceDocumentSourceAsync( buffer.Path, result.Text, token ).ConfigureAwait( false );
            EditConformance.ThrowIfIntroduced( findings, book, profile, token );
            return result;
        },
            ErrorText.TheSourceSelectionIsOutOfDate,
            ct );

    private Task RevisionTransactionAsync( Func<Book, CancellationToken, Task<Book>> edit, string staleMessage, CancellationToken ct )
        => RevisionTransactionAsync( async ( book, token ) => new RevisionEdit( await edit( book, token ).ConfigureAwait( false ), [] ), staleMessage, ct );

    private async Task RevisionTransactionAsync( Func<Book, CancellationToken, Task<RevisionEdit>> edit, string staleMessage, CancellationToken ct )
    {
        var after = Project.After ?? throw new BookOperationRefusedException( ErrorText.OpenARevisionEPUBFirst );
        var drafts = CaptureRevisionDrafts( after );

        var version = ChangeVersion;
        var revision = BookRevision.Capture( after );
        var buffered = Buffers.Select( b => ( Buffer: b, b.Revision, b.Draft, b.Baseline, b.Modified ) ).ToArray();
        var before = Capture( after, ct );
        var decisions = CaptureReviewDecisions( ct );
        var reviewInputs = decisions.Inputs;
        var modified = buffered.Where( b => b.Modified ).ToArray();
        var profile = Project.Profile;
        var citations = Project.Citations;
        var sections = Project.Sections;
        var prepared = await Task.Run( async () =>
            {
                var staged = await StageRevisionDraftsAsync( before.Book, drafts, profile, ct ).ConfigureAwait( false );

                // Valid drafts form a separate checkpoint so Undo retains preceding source edits.
                var draftDecisions = modified.Length == 0 ? null : await reviewInputs.PrepareAsync( staged, ct ).ConfigureAwait( false );
                var checkpoint = draftDecisions is null ? before : new Snapshot( BookSnapshot.Capture( staged, ct ), [ .. draftDecisions.Reviewed ] );
                var sourceInputs = staged.CaptureSourceResources( ct );
                var edited = await edit( staged, ct ).ConfigureAwait( false );
                staged = edited.Book;
                var transformations = edited.Transformations.AddRange( SourceOffsetMapping.MetadataChanges( sourceInputs, staged, ct )
                    .Where( file => !edited.Transformations.Any( existing => existing.Path == file.Path ) ) );
                foreach ( var document in staged.AllDocuments.Where( d => d.Dirty ) )
                {
                    SourceBuffer.ValidateXhtml( document.Serialize() );
                }

                var committed = await BookSnapshot.Capture( staged, ct ).RestoreAsync( ct ).ConfigureAwait( false );
                var relocated = edited.Citations is { } library ? ValidateCitations( citations, library, committed )
                    : edited.ResourceMove is { } move ? CitationAnchors.Relocate( citations, committed, move.From, move.To ) : null;
                var relocatedSections = edited.ResourceMove is { } moved && CitationAnchors.Relocation( committed, moved.From, moved.To ) is { } relocation
                    ? sections.Update( section => section.Relocate( relocation ) )
                    : null;
                return ( Revision: await reviewInputs.PrepareAsync( committed, ct ).ConfigureAwait( false ),
                    Checkpoint: checkpoint, Transformations: transformations, Citations: relocated, Sections: relocatedSections );
            },
            ct );
        ct.ThrowIfCancellationRequested();
        if ( !revision.MatchesCurrent( Project.After ) || !decisions.IsCurrent( Project ) || version != ChangeVersion ||
            Buffers.Count != buffered.Length || buffered.Any( b => b.Buffer.Revision != b.Revision ) )
        {
            throw new BookOperationRefusedException( staleMessage );
        }

        if ( modified.Length > 0 )
        {
            _history.Push( before );
        }

        CommitRevision( prepared.Checkpoint,
            prepared.Revision,
            () =>
        {
            foreach ( var buffer in modified )
            {
                if ( prepared.Revision.Book.FindResource( buffer.Buffer.Path ) is { IsText: true } )
                {
                    buffer.Buffer.Accept( prepared.Revision.Book.GetResourceSource( buffer.Buffer.Path ), prepared.Transformations.FirstOrDefault( file => file.Path == buffer.Buffer.Path ) );
                }
            }
        },
            prepared.Transformations,
            prepared.Citations,
            prepared.Sections );
    }
}
