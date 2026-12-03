namespace Vipl.BookProof.Core;

public sealed partial class EditingSession
{
    public Task<SourceStructureResult> ApplyCaptionAsync( SourceBuffer buffer, int anchor, int active, string caption, CancellationToken ct = default )
        => EditSelectedXhtmlAsync( buffer, ( source, profile, token ) => SourceCaptions.Apply( source, anchor, active, caption, profile, token ), ct );

    /// <summary>Inserts or regenerates the list of figures in one document as one undoable transaction.</summary>
    public Task<SourceStructureResult> ApplyFigureListAsync( SourceBuffer buffer, int anchor, int active, string heading, IReadOnlyList<FigureEntry> figures, CancellationToken ct = default )
        => EditSelectedXhtmlAsync( buffer, ( source, _, token ) => FigureList.Apply( source, buffer.Path, anchor, active, heading, figures, token ), ct );
}
