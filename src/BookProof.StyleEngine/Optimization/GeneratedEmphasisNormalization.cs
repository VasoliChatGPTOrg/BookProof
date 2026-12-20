using AngleSharp.Dom;
using Vipl.BookProof.StyleEngine.Localization;

namespace Vipl.BookProof.StyleEngine;

/// <summary>Ordinary visual bold/italic variants may share an existing base; authored semantics are never rewritten.</summary>
internal static class GeneratedEmphasisNormalization
{
    internal static GeneratedSpanNormalization.Stage Preview( GeneratedStyleNormalization.Inputs inputs, DirectStylesheet layer,
        IReadOnlySet<int> generated, CancellationToken ct )
    {
        if ( generated.Count == 0 )
            return new( SourceCleanupPreview.Apply( inputs.Source, [], ct ), new() );
        using var model = DesignDocument.WithResources( inputs.Source, inputs.Path, inputs.Resources );
        var lexical = SourceXml.Read( inputs.Source, ct ).Where( element => generated.Contains( element.Start ) ).ToDictionary( element => element.Start );
        var changes = new List<SourceCleanupChange>();
        var excludedBefore = new HashSet<int>();
        var inserted = new List<( int Offset, int Length, int[] Tags )>();
        foreach ( var element in model.Document.QuerySelectorAll( HtmlTags.Span ) )
        {
            ct.ThrowIfCancellationRequested();
            if ( DesignDocument.SourceStart( element ) is not { } position || !lexical.TryGetValue( position, out var written )
                || written.Empty || !GeneratedSpanNormalization.OnlyOwnedAttributes( written, layer )
                || !StyleOptimizationSafety.NeutralInlineBox( element ) || element.ChildNodes.Any( node => node is not IText )
                || element.Ancestors<IElement>().Any( ancestor => InlineFormats.ForTag( ancestor.LocalName ) != InlineFormat.None ) )
                continue;
            var properties = layer.PropertiesFor( GeneratedStyleNormalization.Tokens( written ) );
            var bold = properties.GetValueOrDefault( CssProperties.FontWeight ) is "bold" or "700";
            var italic = properties.GetValueOrDefault( CssProperties.FontStyle ) is "italic";
            if ( !bold && !italic )
                continue;
            if ( inputs.AllowedElements is { } allowed && ( bold && !allowed.Contains( HtmlTags.Bold ) || italic && !allowed.Contains( HtmlTags.Italic ) ) )
                continue;
            var basis = properties.Where( pair => !( bold && pair.Key == CssProperties.FontWeight || italic && pair.Key == CssProperties.FontStyle ) )
                .ToDictionary( StringComparer.Ordinal );
            if ( basis.Count == 0 || layer.Find( basis ) is not { } shared )
                continue;
            var tokens = new[] { layer.Catalog.ScopeClass, shared.ClassName };
            if ( SourceClassEditing.Replace( inputs.Source, written, tokens, StyleEngineErrors.OptimizationVisualEmphasis ) is not { } classes )
                continue;
            var prefix = written.Name[ .. ( written.Name.IndexOf( ':' ) + 1 ) ];
            string[] tags = [ .. bold ? new[] { prefix + HtmlTags.Bold } : [], .. italic ? new[] { prefix + HtmlTags.Italic } : [] ];
            var opening = string.Concat( tags.Select( tag => "<" + tag + ">" ) );
            var closing = string.Concat( tags.Reverse().Select( tag => "</" + tag + ">" ) );
            var offsets = new List<int>();
            var offset = 0;
            foreach ( var tag in tags )
            {
                offsets.Add( offset );
                offset += tag.Length + 2;
            }
            changes.Add( classes );
            changes.Add( new( written.OpenEnd, 0, "", opening, StyleEngineErrors.OptimizationVisualEmphasis ) );
            changes.Add( new( written.CloseStart, 0, "", closing, StyleEngineErrors.OptimizationVisualEmphasis ) );
            excludedBefore.Add( written.Start );
            inserted.Add( ( written.OpenEnd, opening.Length, [ .. offsets ] ) );
        }
        var preview = SourceCleanupPreview.Apply( inputs.Source, changes, ct );
        if ( changes.Count == 0 )
            return new( preview, new() );
        SourceText.ValidateXhtml( preview.After );
        var excludedAfter = excludedBefore.Select( preview.MapOffset ).ToHashSet();
        foreach ( var insertion in inserted )
        {
            var start = preview.MapOffset( insertion.Offset ) - insertion.Length;
            excludedAfter.UnionWith( insertion.Tags.Select( offset => start + offset ) );
        }
        using var after = DesignDocument.WithResources( preview.After, inputs.Path, inputs.Resources );
        var insertedWrappers = excludedAfter.Except( excludedBefore.Select( preview.MapOffset ) ).ToHashSet();
        var neutral = after.Document.All.Where( element => DesignDocument.SourceStart( element ) is { } position && insertedWrappers.Contains( position ) )
            .All( StyleOptimizationSafety.NeutralInlineBox );
        var equivalent = neutral && GeneratedStyleAppearance.Capture( model, inputs.Blocks, excludedBefore, ct ).Matches(
            GeneratedStyleAppearance.Capture( after, inputs.Blocks, excludedAfter, ct ) );
        return equivalent ? new( preview, new( Consolidated: excludedBefore.Count ) )
            : new( SourceCleanupPreview.Apply( inputs.Source, [], ct ), new( Skipped: excludedBefore.Count ) );
    }
}
