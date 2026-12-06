namespace Vipl.BookProof.Core;

public sealed partial class EditingSession
{
    public Task<SourceStructureResult> DeleteTableAsync( SourceBuffer buffer, int anchor, int active, CancellationToken ct = default )
        => RemoveElementAsync( buffer, anchor, active, HtmlTags.Table, ErrorText.SelectTableCellFirst, ErrorText.SelectTableCellFirst, ct );

    private async Task<SourceStructureResult> RemoveElementAsync( SourceBuffer buffer, int anchor, int active, string tag, string selectTarget, string staleContext, CancellationToken ct )
    {
        RequireRevisionContent( buffer );
        var profile = Project.Profile;
        SourceStructureResult? result = null;
        await RevisionTransactionAsync( async ( book, token ) =>
            {
                var path = buffer.Path;
                result = SourceStructure.RemoveElement( book, path, anchor, active, tag, selectTarget, token );
                var existing = EditConformance.Findings( book, profile, token );
                var edited = await book.ApplyTextSourcesAsync( [ new TextResourceEdit( path, result.Text ) ], token ).ConfigureAwait( false );
                EditConformance.ThrowIfIntroduced( existing, edited, profile, token );
                return edited;
            },
            staleContext,
            ct ).ConfigureAwait( false );
        return result ?? throw new InvalidOperationException( staleContext );
    }
}
