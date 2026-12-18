namespace Vipl.BookProof.Formatting;

public sealed class DraftStyleOptimization
{
    public SourceFileTransformation File { get; }
    internal RevisionDraftStamp Stamp { get; }
    internal SourceBuffer Buffer { get; }

    internal DraftStyleOptimization( SourceFileTransformation file, RevisionDraftStamp stamp, SourceBuffer buffer )
    {
        File = file;
        Stamp = stamp;
        Buffer = buffer;
    }
}

public static partial class StyleOptimization
{
    extension( EditingSession session )
    {
        /// <summary>Analyzes one changed paragraph range on a worker. Only already persisted generated rules may be reused.</summary>
        public async Task<DraftStyleOptimization?> PreviewDraftStyleOptimizationAsync( SourceBuffer buffer, CancellationToken ct = default )
        {
            if ( buffer.Side != BookSide.Revision || buffer.ReadOnly || !buffer.Modified || buffer.Error is not null
                || !session.Buffers.Contains( buffer ) || buffer.LatestDraftChange is not { } change || session.Project.After is not { IsEpub: true } book
                || book.FindDocument( buffer.Path ) is null || session.Buffers.Any( entry => entry.Modified && entry.Path.EndsWith( EpubFormat.CssExtension, StringComparison.OrdinalIgnoreCase ) ) )
                return null;
            GeneratedStyleSheet? layer;
            try
            {
                layer = GeneratedStyleSheet.Existing( book, ct );
            }
            catch ( InvalidDataException )
            {
                // Edited catalog metadata remains author source; only the explicit command reports the refusal.
                return null;
            }
            if ( layer is null )
                return null;
            var stamp = new RevisionDraftStamp( session );
            var file = await layer.PreviewDraftAsync( buffer.Path, buffer.Draft, change, session.Project.Profile, ct ).ConfigureAwait( false );
            return file is null ? null : new( file, stamp, buffer );
        }

        public bool ApplyDraftStyleOptimization( DraftStyleOptimization result )
            => result.Stamp.TryNormalizeDraft( session, result.Buffer, result.File );
    }
}
