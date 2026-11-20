namespace BookProof.Core;

public sealed partial class EditingSession
{
    /// <summary>Commits reciprocal note links and bodies atomically, keeping valid preceding drafts as their own checkpoint.</summary>
    public async Task<SourceStructureResult> EditFootnoteAsync( SourceBuffer buffer, int anchor, int active, FootnoteEdit edit, CancellationToken ct = default )
    {
        RequireRevisionContent( buffer );
        var profile = Project.Profile;
        var path = buffer.Path;
        SourceStructureResult? result = null;
        await RevisionTransactionAsync( async ( book, token ) =>
        {
            var changes = SourceFootnotes.Apply( FootnoteCatalog.Capture( book ), path, anchor, active, edit, profile, token );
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
