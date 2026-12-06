namespace Vipl.BookProof.Core;

public sealed class DraftStyleOptimization
{
    public SourceFileTransformation File { get; }
    internal StyleOptimizationStamp Stamp { get; }
    internal SourceBuffer Buffer { get; }

    internal DraftStyleOptimization( SourceFileTransformation file, StyleOptimizationStamp stamp, SourceBuffer buffer )
    {
        File = file;
        Stamp = stamp;
        Buffer = buffer;
    }
}

public sealed partial class EditingSession
{
    /// <summary>Analyzes one changed paragraph range on a worker. Only already persisted generated rules may be reused.</summary>
    public async Task<DraftStyleOptimization?> PreviewDraftStyleOptimizationAsync( SourceBuffer buffer, CancellationToken ct = default )
    {
        if ( buffer.Side != BookSide.Revision || buffer.ReadOnly || !buffer.Modified || buffer.Error is not null
            || !Buffers.Contains( buffer ) || buffer.LatestDraftChange is not { } change || Project.After is not { IsEpub: true } book
            || book.FindDocument( buffer.Path ) is null || Buffers.Any( entry => entry.Modified && entry.Path.EndsWith( EpubFormat.CssExtension, StringComparison.OrdinalIgnoreCase ) ) )
            return null;
        DirectStylesheet? layer;
        try
        {
            layer = DirectStylesheet.Existing( book, ct );
        }
        catch ( InvalidDataException )
        {
            // Edited catalog metadata remains author source; only the explicit command reports the refusal.
            return null;
        }
        if ( layer is null )
            return null;
        var stamp = new StyleOptimizationStamp( _styleOptimizationSession, ChangeVersion, BookRevision.Capture( book ),
            [ .. Buffers.Select( entry => ( entry, entry.Revision ) ) ] );
        var source = buffer.Draft;
        var path = buffer.Path;
        var resources = book.CaptureSourceResources( ct );
        var allowed = Project.Profile.AllowedElements.ToImmutableHashSet( StringComparer.Ordinal );
        var result = await Task.Run( () =>
            {
                var inputs = GeneratedStyleNormalization.LocalInputs( source, path, resources, change.Offset, change.Offset + change.Length, true, ct )
                    with
                    {
                        AllowedElements = allowed
                    };
                return GeneratedStyleNormalization.Preview( inputs, layer, ct );
            },
            ct ).ConfigureAwait(false);
        if ( result.Source.Text == source )
            return null;
        return new( new( path, source, result.Source.Text, result.Source.Stages ), stamp, buffer );
    }

    public bool ApplyDraftStyleOptimization( DraftStyleOptimization result )
    {
        if ( !OptimizationStampIsCurrent( result.Stamp ) || result.Buffer.Draft != result.File.Before || result.Buffer.LatestDraftChange is null )
            return false;
        result.Buffer.NormalizeLatestDraft( result.File );
        result.File.MapView( Workspace.ViewFor( BookSide.Revision, result.File.Path ) );
        return true;
    }
}
