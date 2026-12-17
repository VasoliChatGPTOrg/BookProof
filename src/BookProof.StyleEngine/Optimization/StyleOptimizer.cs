namespace Vipl.BookProof.StyleEngine;

/// <summary>Normalizes local edits while preserving both selection offsets.</summary>
internal static class StyleOptimizer
{
    internal static async Task<SourceStructureResult> NormalizeLocalAsync( Book book, string path, SourceStructureResult selection,
        DirectStylesheet layer, ValidationProfile profile, CancellationToken ct, IReadOnlySet<int>? paragraphs = null )
    {
        var file = await NormalizeLocalFileAsync( book, path, selection, layer, profile, ct, paragraphs ).ConfigureAwait( false );
        return new( file.After, file.MapOffset( selection.Anchor ), file.MapOffset( selection.Active ) );
    }

    internal static async Task<SourceFileTransformation> NormalizeLocalFileAsync( Book book, string path, SourceStructureResult selection,
        DirectStylesheet layer, ValidationProfile profile, CancellationToken ct, IReadOnlySet<int>? paragraphs = null )
    {
        var inputs = GeneratedStyleNormalization.LocalInputs( selection.Text,
            path,
            book.CaptureSourceResources( ct ),
            Math.Min( selection.Anchor, selection.Active ),
            Math.Max( selection.Anchor, selection.Active ),
            false,
            ct );
        inputs = inputs with
        {
            AllowedElements = profile.AllowedElements.ToImmutableHashSet( StringComparer.Ordinal )
        };
        if ( paragraphs is not null )
        {
            inputs = inputs with
            {
                Blocks = paragraphs
            };
        }
        var result = GeneratedStyleNormalization.Preview( inputs, layer, ct );
        if ( result.Source.Text != selection.Text )
        {
            await book.ReplaceDocumentSourceAsync( path, result.Source.Text, ct ).ConfigureAwait( false );
        }
        result.Layer.RemoveUnused( book, ct );
        result.Layer.Save( book );
        return new( path, selection.Text, result.Source.Text, result.Source.Stages );
    }
}
