namespace Vipl.BookProof.Core;

public sealed partial class EditingSession
{
    /// <summary>Edits a printed marker and any renamed XML references as one transaction after pending valid drafts.</summary>
    public async Task<SourceStructureResult> EditPageMarkerAsync( SourceBuffer buffer, int anchor, int active, PageMarkerEdit edit, CancellationToken ct = default )
    {
        RequireRevisionContent( buffer );
        var path = buffer.Path;
        var profile = Project.Profile;
        SourceStructureResult? result = null;
        await RevisionTransactionAsync( async ( book, token ) =>
            {
                var source = book.GetDocumentSource( path );
                var previous = SourcePageMarkers.Describe( source, anchor, active, token );
                result = SourcePageMarkers.Apply( source, anchor, active, edit, profile, token );
                IReadOnlyList<TextResourceEdit> changes = [ new( path, result.Text ) ];
                if ( previous is not { Existing: true, Id.Length: > 0 } || previous.Id == edit.Id )
                {
                    return await book.ApplyTextSourcesAsync( changes, token ).ConfigureAwait( false );
                }

                changes = PageMarkerReferences.Rename( book, path, previous.Id, edit.Id, result, token );
                result = SourcePageMarkers.Select( changes.Single( change => change.Path == path ).Source, edit.Id, anchor > active, token );
                return await book.ApplyTextSourcesAsync( changes, token ).ConfigureAwait( false );
            },
            ErrorText.PageMarkerContextChanged,
            ct );
        return result ?? throw new InvalidOperationException( ErrorText.PageMarkerContextChanged );
    }
}
