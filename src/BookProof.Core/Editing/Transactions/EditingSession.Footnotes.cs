namespace BookProof.Core;

public sealed partial class EditingSession
{
    /// <summary>Commits reciprocal note links and bodies atomically, keeping valid preceding drafts as their own checkpoint.</summary>
    public async Task<SourceStructureResult> EditFootnoteAsync( SourceBuffer buffer, int anchor, int active, FootnoteEdit edit, CancellationToken ct = default )
    {
        RequireRevisionContent( buffer );
        var profile = Project.Profile;
        return await FootnoteTransactionAsync( ( catalog, token ) => SourceFootnotes.Apply( catalog, buffer.Path, anchor, active, edit, profile, token ), ct );
    }

    /// <summary>Removes the note reference at the range and its returning backlinks, and the body with its last reference, as one Undo step.</summary>
    public Task<SourceStructureResult> RemoveFootnoteAsync( SourceBuffer buffer, int anchor, int active, CancellationToken ct = default )
    {
        RequireRevisionContent( buffer );
        return FootnoteTransactionAsync( ( catalog, token ) => SourceFootnotes.Remove( catalog, buffer.Path, anchor, active, token ), ct );
    }

    private async Task<SourceStructureResult> FootnoteTransactionAsync( Func<FootnoteCatalog, CancellationToken, FootnoteChanges> plan, CancellationToken ct )
    {
        SourceStructureResult? result = null;
        await RevisionTransactionAsync( async ( book, token ) =>
        {
            var changes = plan( FootnoteCatalog.Capture( book ), token );
            foreach ( var document in changes.Documents )
            {
                if ( book.GetDocumentSource( document.Path ) != document.Source )
                {
                    await book.ReplaceDocumentSourceAsync( document.Path, document.Source, token ).ConfigureAwait( false );
                }
            }
            result = changes.Active;
        },
            ErrorText.FootnoteContextChanged,
            ct );
        return result ?? throw new InvalidOperationException( ErrorText.FootnoteContextChanged );
    }
}
