namespace Vipl.BookProof.Core;

/// <summary>Access to the generated rules of a single staged book, preserving author classes and appearance.</summary>
public sealed class GeneratedStyleSheet
{
    private readonly Book _book;
    private readonly DirectStylesheet _layer;

    private GeneratedStyleSheet( Book book, DirectStylesheet layer )
    {
        _book = book;
        _layer = layer;
    }

    public static GeneratedStyleSheet? Existing( Book book, CancellationToken ct )
        => DirectStylesheet.Existing( book, ct ) is { } layer ? new( book, layer ) : null;

    public IReadOnlyDictionary<int, SourceElement>? Targets( string source, DesignDocument model, StyleSourceRange? range, CancellationToken ct )
        => StyleOptimizationSafety.CanNormalize( source, model, _layer, null, false, ct )
            ? GeneratedStyleNormalization.Targets( source, range, ct ) : null;

    public IReadOnlyDictionary<string, string> PropertiesFor( IReadOnlyList<string> classes ) => _layer.PropertiesFor( classes );

    public IEnumerable<string> AuthorClasses( SourceElement element ) => GeneratedStyleNormalization.Tokens( element )
        .Where( token => token != _layer.Catalog.ScopeClass && !_layer.IsOwnedClass( token ) );

    public static bool PreservesAppearance( DesignDocument before, DesignDocument after, CancellationToken ct )
        => GeneratedStyleAppearance.Capture( before, null, null, ct ).Matches( GeneratedStyleAppearance.Capture( after, null, null, ct ) );

    /// <summary>Captures draft inputs before starting background work. Never persists generated rules.</summary>
    public async Task<SourceFileTransformation?> PreviewDraftAsync( string path, string source, SourceSpan change, ValidationProfile profile, CancellationToken ct )
    {
        var resources = _book.CaptureSourceResources( ct );
        var allowed = profile.AllowedElements.ToImmutableHashSet( StringComparer.Ordinal );
        var result = await Task.Run( () =>
            {
                var inputs = GeneratedStyleNormalization.LocalInputs( source, path, resources, change.Offset, change.Offset + change.Length, true, ct )
                    with
                {
                    AllowedElements = allowed
                };
                return GeneratedStyleNormalization.Preview( inputs, _layer, ct );
            },
            ct ).ConfigureAwait( false );
        return result.Source.Text == source ? null : new( path, source, result.Source.Text, result.Source.Stages );
    }

    public void RemoveUnused( CancellationToken ct )
    {
        _layer.RemoveUnused( _book, ct );
        _layer.Save( _book );
    }

    public async Task<( ImmutableArray<SourceFileTransformation> Files, StyleOptimizationSummary Summary, ImmutableArray<StyleOptimizationNotice> Notices )>
        NormalizeAsync( IReadOnlyList<string> paths, StyleSourceRange? range, StyleOptimizationMode mode, ValidationProfile profile, CancellationToken ct )
    {
        var book = _book;
        var layer = _layer;
        var beforeResources = book.CaptureSourceResources( ct );
        var existing = EditConformance.Findings( book, profile, ct );
        var files = ImmutableArray.CreateBuilder<SourceFileTransformation>();
        var notices = ImmutableArray.CreateBuilder<StyleOptimizationNotice>();
        var summary = new StyleOptimizationSummary();
        foreach ( var path in paths )
        {
            ct.ThrowIfCancellationRequested();
            var source = book.GetDocumentSource( path );
            var inputs = new GeneratedStyleNormalization.Inputs( source, path, book.CaptureSourceResources( ct ), range, null, mode,
                AllowedElements: profile.AllowedElements.ToImmutableHashSet( StringComparer.Ordinal ) );
            var result = GeneratedStyleNormalization.Preview( inputs, layer, ct );
            layer = result.Layer;
            summary = summary.Add( result.Source.Summary );
            notices.AddRange( result.Source.Notices );
            if ( result.Source.Text == source )
                continue;
            files.Add( new( path, source, result.Source.Text, result.Source.Stages ) );
            await book.ReplaceDocumentSourceAsync( path, result.Source.Text, ct ).ConfigureAwait( false );
            layer.Save( book );
        }
        var references = book.ClassReferences( ct );
        summary = summary.Add( new( Rules: layer.RemoveUnused( references ) ) );
        notices.AddRange( references.UncertainResources.Select( path => new StyleOptimizationNotice( path, ErrorText.OptimizationUncertainReferences ) ) );
        layer.Save( book );
        var beforeCss = Book.Decode( beforeResources[ layer.Path ] );
        var afterCss = Book.Decode( book.Resources[ layer.Path ] );
        if ( beforeCss != afterCss )
        {
            files.Add( new( layer.Path, beforeCss, afterCss, [ SourceOffsetMapping.Between( beforeCss, afterCss, ct ) ] ) );
        }
        EditConformance.ThrowIfIntroduced( existing, book, profile, ct );
        return ( files.ToImmutable(), summary, notices.ToImmutable() );
    }
}
