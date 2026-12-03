namespace Vipl.BookProof.Core;

internal sealed record DraftStyleInput( string Path, string Baseline, string Draft );

/// <summary>Design defers DOM cleanup until Apply; a private candidate keeps it in the same user transaction.</summary>
internal static class DraftStyleNormalization
{
    internal sealed record Prepared( Book Book, ImmutableArray<SourceFileTransformation> Transformations );

    internal static async Task<Prepared> PrepareAsync( Book book, ImmutableArray<DraftStyleInput> inputs, ValidationProfile profile, CancellationToken ct )
    {
        if ( inputs.Any( input => input.Path.EndsWith( EpubFormat.CssExtension, StringComparison.OrdinalIgnoreCase ) )
            || !inputs.Any( input => book.FindDocument( input.Path ) is not null ) )
            return new( book, [] );
        try
        {
            if ( DirectStylesheet.Existing( book, ct ) is null )
                return new( book, [] );
        }
        catch ( InvalidDataException )
        {
            // Manually edited generated metadata is author source and must never be rewritten automatically.
            return new( book, [] );
        }
        var resources = book.CaptureSourceResources( ct );
        var staged = await BookSnapshot.Capture( book, ct ).RestoreAsync( ct ).ConfigureAwait( false );
        var changes = ImmutableArray.CreateBuilder<SourceFileTransformation>();
        foreach ( var input in inputs.Where( input => staged.FindDocument( input.Path ) is not null ) )
        {
            ct.ThrowIfCancellationRequested();
            var range = SourceBuffer.ChangedRange( input.Baseline, input.Draft );
            var source = staged.GetDocumentSource( input.Path );
            var committedSource = SourceOffsetMapping.Between( input.Draft, source, ct );
            var layer = DirectStylesheet.Existing( staged, ct )!;
            var file = await StyleOptimizer.NormalizeLocalFileAsync( staged, input.Path,
                new( source, committedSource.MapOffset( range.Offset ), committedSource.MapOffset( range.Offset + range.Length ) ), layer, profile, ct ).ConfigureAwait( false );
            if ( input.Draft != file.After )
            {
                changes.Add( new( input.Path, input.Draft, file.After, [ committedSource, .. file.Stages ] ) );
            }
        }
        changes.AddRange( SourceOffsetMapping.MetadataChanges( resources, staged, ct ) );
        return changes.Count == 0 ? new( book, [] ) : new( staged, changes.ToImmutable() );
    }
}
