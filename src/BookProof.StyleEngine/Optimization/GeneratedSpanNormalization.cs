using Vipl.BookProof.StyleEngine.Localization;
using AngleSharp.Dom;

namespace Vipl.BookProof.StyleEngine;

/// <summary>Lexical wrapper edits preserve all text, semantic nodes, comments and unrelated source bytes.</summary>
internal static class GeneratedSpanNormalization
{
    internal sealed record Stage( SourceCleanupPreview Source, StyleOptimizationSummary Summary );

    internal static Stage Preview( DesignDocument model, string source, string path,
        ImmutableDictionary<string, ImmutableArray<byte>> resources, DirectStylesheet layer,
        IReadOnlySet<int>? blocks, IReadOnlySet<int> generated, CancellationToken ct )
    {
        var lexical = SourceXml.Read( source, ct ).Where( element => element is { Local: HtmlTags.Span, Namespace: XmlNamespaces.Xhtml, InBody: true } && generated.Contains( element.Start ) )
            .ToDictionary( element => element.Start );
        var body = model.Body ?? throw new InvalidDataException( StyleEngineErrors.SelectAnXHTMLParagraph );
        var candidates = body.QuerySelectorAll( HtmlTags.Span )
            .Where( element => element.SourceReference?.Position.Index is { } position && lexical.TryGetValue( position, out var written )
                && OnlyOwnedAttributes( written, layer ) && StyleOptimizationSafety.NeutralInlineBox( element ) )
            .Where( element => element.QuerySelector( HtmlGrammar.DesignBlockSelector ) is null )
            .ToArray();
        var byElement = candidates.ToDictionary( element => element,
            element => lexical[ element.SourceReference!.Position.Index ] );
        var pureGenerated = PureGeneratedElements( candidates, ct );
        var unwrap = new HashSet<IElement>();
        foreach ( var element in candidates )
        {
            ct.ThrowIfCancellationRequested();
            var written = byElement[ element ];
            if ( element.ParentElement is { } parent && written.AttributeCount == 0
                && StyleOptimizationSafety.SameText( element, parent ) && !HasComments( element ) )
            {
                unwrap.Add( element );
                continue;
            }
            if ( element.ChildNodes.Length != 1 || element.FirstChild is not IElement child
                || !byElement.TryGetValue( child, out var nested )
                || written.Attribute( MarkupAttributes.Class, "" ) != nested.Attribute( MarkupAttributes.Class, "" )
                || !pureGenerated.Contains( element ) )
                continue;
            if ( CssRules.PropertyIdentity( DesignDocument.Formatting( element ) ) == CssRules.PropertyIdentity( DesignDocument.Formatting( child ) ) )
            {
                unwrap.Add( element );
            }
        }
        var changes = new List<SourceCleanupChange>();
        var removed = new HashSet<int>();
        foreach ( var written in unwrap.Select( element => byElement[ element ] ) )
        {
            removed.Add( written.Start );
            if ( written.Empty )
            {
                Delete( written.Start, written.End, StyleEngineErrors.OptimizationRemoveSpan );
            }
            else
            {
                Delete( written.Start, written.OpenEnd, StyleEngineErrors.OptimizationRemoveSpan );
                Delete( written.CloseStart, written.End, StyleEngineErrors.OptimizationRemoveSpan );
            }
        }
        var merged = 0;
        foreach ( var first in candidates.Where( element => !unwrap.Contains( element ) ) )
        {
            ct.ThrowIfCancellationRequested();
            if ( first.NextSibling is not IElement next || unwrap.Contains( next ) || !byElement.TryGetValue( next, out var second )
                || first.ChildNodes.Any( node => node is not IText ) || next.ChildNodes.Any( node => node is not IText ) )
                continue;
            var written = byElement[ first ];
            if ( written.Empty || second.Empty )
                continue;
            var classes = written.Attribute( MarkupAttributes.Class, "" );
            if ( string.IsNullOrEmpty( classes ) || classes != second.Attribute( MarkupAttributes.Class, "" )
                || written.Name != second.Name || written.End != second.Start
                || CssRules.PropertyIdentity( DesignDocument.Formatting( first ) ) != CssRules.PropertyIdentity( DesignDocument.Formatting( next ) ) )
                continue;
            Delete( written.CloseStart, written.End, StyleEngineErrors.OptimizationMergeSpans );
            Delete( second.Start, second.OpenEnd, StyleEngineErrors.OptimizationMergeSpans );
            removed.Add( second.Start );
            merged ++;
        }
        if ( changes.Count == 0 )
            return new( SourceCleanupPreview.Apply( source, [], ct ), new() );
        var preview = SourceCleanupPreview.Apply( source, changes, ct );
        SourceText.ValidateXhtml( preview.After );
        var before = GeneratedStyleAppearance.Capture( model, blocks, removed, ct );
        using var after = DesignDocument.WithResources( preview.After, path, resources );
        if ( !before.Matches( GeneratedStyleAppearance.Capture( after, blocks, null, ct ) ) )
        {
            return new( SourceCleanupPreview.Apply( source, [], ct ), new( Skipped: 1 ) );
        }
        return new( preview, new( RemovedSpans: unwrap.Count, MergedSpans: merged ) );

        void Delete( int start, int end, string reason ) => changes.Add( new( start, end - start, source[ start .. end ], "", reason ) );
    }

    internal static bool OnlyOwnedAttributes( SourceElement element, DirectStylesheet layer ) => element.Attributes.All( attribute =>
        attribute.Namespace.Length == 0 && attribute.Local == MarkupAttributes.Class
        && attribute.Value.Split( ( char[]? ) null, StringSplitOptions.RemoveEmptyEntries )
            .All( token => token == layer.Catalog.ScopeClass || layer.IsOwnedClass( token ) ) );

    private static bool HasComments( IElement element ) => element.QuerySelectorAll( "*" ).Prepend( element )
        .Any( child => child.ChildNodes.Any( node => node is IComment ) );

    private static HashSet<IElement> PureGeneratedElements( IElement[] elements, CancellationToken ct )
    {
        var pure = new HashSet<IElement>();
        foreach ( var element in elements.Reverse() )
        {
            ct.ThrowIfCancellationRequested();
            if ( element.ChildNodes.All( node => node is IText || node is IElement child && pure.Contains( child ) ) )
            {
                pure.Add( element );
            }
        }
        return pure;
    }
}
