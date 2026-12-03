namespace Vipl.BookProof.Core;

public sealed partial class EditingSession
{
    public Task<SourceStructureResult> ApplyDetectedLanguageAsync( SourceBuffer buffer, int anchor, int active, string tag, CancellationToken ct = default )
        => EditSelectedXhtmlAsync( buffer, ( source, profile, token ) => SourceLanguageDetection.Apply( source, anchor, active, tag, profile, token ), ct );
}
