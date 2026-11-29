namespace BookProof.Core;

public sealed partial class EditingSession
{
    public Task<SourceStructureResult> ApplyCaptionAsync( SourceBuffer buffer, int anchor, int active, string caption, CancellationToken ct = default )
        => EditSelectedXhtmlAsync( buffer, ( source, profile, token ) => SourceCaptions.Apply( source, anchor, active, caption, profile, token ), ct );
}
