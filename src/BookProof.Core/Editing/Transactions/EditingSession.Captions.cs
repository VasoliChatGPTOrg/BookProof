namespace BookProof.Core;

public sealed partial class EditingSession
{
    public Task<SourceStructureResult> ApplyCaptionAsync( SourceBuffer buffer, int anchor, int active, string caption, CancellationToken ct = default )
        => EditSelectedStructureAsync( buffer,
            async ( book, source, profile, token ) =>
        {
            var result = SourceCaptions.Apply( source, anchor, active, caption, profile, token );
            var findings = EditConformance.Findings( book, profile, token );
            await book.ReplaceDocumentSourceAsync( buffer.Path, result.Text, token ).ConfigureAwait( false );
            EditConformance.ThrowIfIntroduced( findings, book, profile, token );
            return result;
        },
            ErrorText.TheSourceSelectionIsOutOfDate,
            ct );
}
