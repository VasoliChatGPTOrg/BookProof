namespace BookProof.Core;

public sealed record ParagraphSelection( BookSide Side, string Path, int Index, int Revision );

public sealed partial class EditingSession
{
    public Task ApplyStyleAsync( ParagraphSelection selection, string styleId, CancellationToken ct = default )
    {
        if ( selection.Side != BookSide.Revision )
        {
            throw new InvalidOperationException( ErrorText.TheOriginalIsReadOnly );
        }

        var buffer = Open( selection.Side, selection.Path );
        if ( buffer.Revision != selection.Revision )
        {
            throw new InvalidOperationException( ErrorText.TheParagraphSelectionIsStaleSelectItAgain );
        }

        if ( buffer.Error is not null )
        {
            throw new InvalidDataException( ErrorText.FixTheXHTMLDraftBeforeApplyingAParagraphStyle );
        }

        var style = BookStyles.Catalog( Project.After! ).FirstOrDefault( s => s.Id == styleId ) ?? throw new InvalidDataException( ErrorText.TheNamedStyleNoLongerExists );
        return StyleTransactionAsync( book => BookStyles.Apply( book, selection.Path, selection.Index, style ), ct );
    }

    public Task ModifyStyleAsync( NamedStyle style, CancellationToken ct = default )
    {
        var validated = BookStyles.Validate( style );
        return StyleTransactionAsync( book => BookStyles.Save( book, validated ), ct );
    }

    private async Task StyleTransactionAsync( Action<Book> edit, CancellationToken ct )
    {
        var after = Project.After ?? throw new InvalidOperationException( ErrorText.OpenARevisionEPUBFirst );
        var version = ChangeVersion;
        var buffered = Buffers.Select( b => ( Buffer: b, Revision: b.Revision, Draft: b.Draft, Baseline: b.Baseline, Modified: b.Modified ) ).ToArray();
        var before = Capture( after, ct );
        var staged = await before.Book.RestoreAsync( ct );
        var modified = buffered.Where( b => b.Modified ).ToArray();
        foreach ( var buffer in modified )
        {
            if ( after.GetDocumentSource( buffer.Buffer.Path ) != buffer.Baseline )
            {
                throw new InvalidOperationException( ErrorText.Format( ErrorText.DraftConflictIn, buffer.Buffer.Path ) );
            }

            await staged.ReplaceDocumentSourceAsync( buffer.Buffer.Path, buffer.Draft, ct );
        }
        // Valid drafts form a separate checkpoint: undoing a style must retain preceding text edits.
        var checkpoint = modified.Length == 0 ? before : Capture( staged, ct );
        edit( staged );
        foreach ( var document in staged.AllDocuments.Where( d => d.Dirty ) )
        {
            SourceBuffer.ValidateXhtml( document.Serialize() );
        }

        var committed = await Book.LoadBytesAsync( after.Name, await staged.ExportBytesAsync( ct ), after.SourcePath, ct );
        committed.Resources.ShareUnchanged( staged.Resources.Snapshot() );
        ct.ThrowIfCancellationRequested();
        if ( !ReferenceEquals( Project.After, after ) || version != ChangeVersion || Buffers.Count != buffered.Length || buffered.Any( b => b.Buffer.Revision != b.Revision ) )
        {
            throw new InvalidOperationException( ErrorText.TheDocumentChangedWhileApplyingTheStyleYourDrafts );
        }

        if ( modified.Length > 0 )
        {
            _history.Push( before );
        }

        _history.Push( checkpoint );
        Project.After = committed;
        Touch();
        if ( modified.Length > 0 )
        {
            Project.Reviewed.Clear();
        }

        AcceptBuffers( () =>
        {
            foreach ( var buffer in modified )
            {
                buffer.Buffer.Accept( committed.GetDocumentSource( buffer.Buffer.Path ) );
            }
        } );
        RefreshCleanBuffers();
    }
}
