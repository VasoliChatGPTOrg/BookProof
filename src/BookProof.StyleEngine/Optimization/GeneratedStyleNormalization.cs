using AngleSharp.Dom;
using Vipl.BookProof.SourceModel.Localization;
using Vipl.BookProof.StyleEngine.Localization;

namespace Vipl.BookProof.StyleEngine;

/// <summary>Local lexical normalization. Every accepted batch retains the supported computed appearance.</summary>
internal static class GeneratedStyleNormalization
{
    private const int StructuralPassLimit = 4;
    private static readonly ImmutableHashSet<string> InheritedProperties =
    [ CssProperties.FontFamily, CssProperties.FontWeight, CssProperties.FontStyle, CssProperties.Color, CssProperties.TextAlign ];

    internal sealed record Inputs( string Source,
        string Path,
        ImmutableDictionary<string, ImmutableArray<byte>> Resources,
        StyleSourceRange? Range,
        IReadOnlySet<int>? Blocks,
        StyleOptimizationMode Mode,
        bool Local = false,
        bool ExistingRulesOnly = false,
        ImmutableHashSet<string>? AllowedElements = null );

    internal sealed record Result( GeneratedSourceResult Source, DirectStylesheet Layer );

    internal static Result Preview( Inputs inputs, DirectStylesheet layer, CancellationToken ct )
    {
        using var model = DesignDocument.WithResources( inputs.Source, inputs.Path, inputs.Resources );
        if ( !StyleOptimizationSafety.CanNormalize( inputs.Source, model, layer, inputs.Blocks, inputs.Local, ct ) )
            return new( new( inputs.Source, [], new( Skipped: 1 ), [ new( inputs.Path, StyleEngineErrors.OptimizationUnsupportedCss ) ] ), layer );

        var targets = Targets( inputs.Source, inputs.Range, ct );
        if ( inputs.Blocks is { } blocks )
        {
            targets = targets.Where( pair => model.BlockAtSourceOffset( pair.Key ) is { } index && blocks.Contains( index ) )
                .ToDictionary();
        }
        var generated = targets.Values
            .Where( element => element.Local == HtmlTags.Span && Tokens( element ).Any( layer.IsOwnedClass ) )
            .Select( element => element.Start )
            .ToHashSet();
        var trial = layer.Fork();
        var classes = PreviewClasses( inputs, model, targets, trial, ct );
        var stages = ImmutableArray.CreateBuilder<SourceCleanupPreview>();
        var summary = new StyleOptimizationSummary();
        if ( classes.Source.Changes.Count > 0 )
        {
            using var after = DesignDocument.WithResources( classes.Source.After, inputs.Path, inputs.Resources.SetItem( layer.Path, trial.Bytes() ) );
            if ( GeneratedStyleAppearance.Capture( model, inputs.Blocks, null, ct ).Matches(
                GeneratedStyleAppearance.Capture( after, inputs.Blocks, null, ct ) ) )
            {
                layer = trial;
                Accept( classes.Source, classes.Summary );
            }
            else
            {
                summary = summary.Add( new( Skipped: classes.Source.Changes.Count ) );
            }
        }

        var resources = inputs.Resources.SetItem( layer.Path, layer.Bytes() );
        for ( var pass = 0; pass < StructuralPassLimit && generated.Count > 0; pass ++ )
        {
            ct.ThrowIfCancellationRequested();
            var source = stages.Count == 0 ? inputs.Source : stages[ ^ 1 ].After;
            using var current = DesignDocument.WithResources( source, inputs.Path, resources );
            var normalized = GeneratedSpanNormalization.Preview( current, source, inputs.Path, resources, layer, inputs.Blocks, generated, ct );
            summary = summary.Add( normalized.Summary );
            if ( normalized.Source.Changes.Count == 0 )
                break;
            Accept( normalized.Source, new() );
        }
        var text = stages.Count == 0 ? inputs.Source : stages[ ^ 1 ].After;
        var emphasis = GeneratedEmphasisNormalization.Preview( inputs with
        {
            Source = text,
            Resources = resources
        }, layer, generated, ct );
        if ( emphasis.Source.Changes.Count > 0 )
        {
            Accept( emphasis.Source, emphasis.Summary );
            text = emphasis.Source.After;
        }
        else
        {
            summary = summary.Add( emphasis.Summary );
        }
        return new( new( text, stages.ToImmutable(), summary,
            summary.Skipped == 0 ? [] : [ new( inputs.Path, StyleEngineErrors.OptimizationAppearanceChanged ) ] ), layer );

        void Accept( SourceCleanupPreview stage, StyleOptimizationSummary counts )
        {
            stages.Add( stage );
            summary = summary.Add( counts );
            generated =
            [
                .. generated
                    .Where( start => !stage.Changes.Any( change => change.After.Length == 0
                    && change.Start <= start && start < change.Start + change.Length ) )
                    .Select( stage.MapOffset )
            ];
        }
    }

    internal static Inputs LocalInputs( string source, string path, ImmutableDictionary<string, ImmutableArray<byte>> resources,
        int start, int end, bool existingRulesOnly, CancellationToken ct )
    {
        ct.ThrowIfCancellationRequested();
        using var model = DesignDocument.WithResources( source, path, resources );
        var first = model.BlockAtSourceOffset( Math.Clamp( start, 0, source.Length ) );
        var last = model.BlockAtSourceOffset( Math.Clamp( end > start ? end - 1 : end, 0, source.Length ) );
        IReadOnlySet<int> blocks = first is { } a && last is { } b
            ? Enumerable.Range( Math.Min( a, b ), Math.Abs( a - b ) + 1 ).ToImmutableHashSet() : ImmutableHashSet<int>.Empty;
        return new( source, path, resources, null, blocks, StyleOptimizationMode.Conservative, Local: true, ExistingRulesOnly: existingRulesOnly );
    }

    private static GeneratedSpanNormalization.Stage PreviewClasses( Inputs inputs, DesignDocument model,
        IReadOnlyDictionary<int, SourceElement> targets, DirectStylesheet layer, CancellationToken ct )
    {
        using var baseline = DesignDocument.WithResources( inputs.Source, inputs.Path, inputs.Resources.SetItem( layer.Path, [] ) );
        var original = baseline.Document.All.Where( element => DesignDocument.SourceStart( element ) is not null )
            .ToDictionary( element => DesignDocument.SourceStart( element )!.Value );
        var changes = new List<SourceCleanupChange>();
        var removed = 0;
        var consolidated = 0;
        foreach ( var element in model.Document.All )
        {
            ct.ThrowIfCancellationRequested();
            if ( DesignDocument.SourceStart( element ) is not { } start || !targets.TryGetValue( start, out var written ) )
                continue;
            var tokens = Tokens( written );
            var properties = layer.PropertiesFor( tokens );
            if ( properties.Count == 0 )
                continue;
            var inherited = element.Ancestors<IElement>().Any( ancestor => layer.PropertiesFor( ancestor.ClassList.ToArray() ).Count > 0 );
            var redundant = properties.Keys.Where( property =>
                InheritedProperties.Contains( property ) && element.ParentElement is { } parent
                    && Same( element, parent, property )
                || !inherited && property is not ( CssProperties.FontSize or CssProperties.LineHeight )
                    && original.TryGetValue( start, out var without ) && Same( element, without, property ) )
                .ToImmutableHashSet( StringComparer.Ordinal );
            if ( inputs.ExistingRulesOnly && !CanReuseRemainders( layer, tokens, redundant ) )
                continue;
            var replacement = layer.WithoutProperties( tokens, redundant );
            var remaining = layer.PropertiesFor( replacement );
            if ( remaining.Count > 0 )
            {
                var canonical = inputs.ExistingRulesOnly ? layer.Find( remaining ) : layer.ForProperties( remaining );
                if ( canonical is not null && ( inputs.Mode != StyleOptimizationMode.Conservative
                    || replacement.Count( layer.IsOwnedClass ) == 1 ) )
                {
                    replacement = [ .. replacement.Where( token => !layer.IsOwnedClass( token ) ), canonical.ClassName ];
                }
            }
            if ( SourceClassEditing.Replace( inputs.Source, written, replacement, SourceModelErrors.OptimizationNormalizeClasses ) is not { } change )
                continue;
            changes.Add( change );
            removed += redundant.Count;
            if ( redundant.Count == 0 )
            {
                consolidated ++;
            }
        }
        return new( SourceCleanupPreview.Apply( inputs.Source, changes, ct ), new( Properties: removed, Consolidated: consolidated ) );
    }

    private static bool Same( IElement first, IElement second, string property )
        => DesignDocument.ComputedValue( first, property ) is { Length: > 0 } value && value == DesignDocument.ComputedValue( second, property );

    private static bool CanReuseRemainders( DirectStylesheet layer, IEnumerable<string> tokens, IReadOnlySet<string> removed )
        => tokens.Where( layer.IsOwnedClass ).All( token =>
        {
            var remaining = layer.PropertiesFor( [ layer.Catalog.ScopeClass, token ] )
                .Where( pair => !removed.Contains( pair.Key ) ).ToDictionary( StringComparer.Ordinal );
            return remaining.Count == 0 || layer.Find( remaining ) is not null;
        } );

    internal static string[] Tokens( SourceElement element ) => element.Attribute( MarkupAttributes.Class, "" )
        ?.Split( ( char[]? ) null, StringSplitOptions.RemoveEmptyEntries ) ?? [];

    internal static Dictionary<int, SourceElement> Targets( string source, StyleSourceRange? range, CancellationToken ct )
    {
        var elements = SourceXml.Read( source, ct ).Where( element => element is { InBody: true, Namespace: XmlNamespaces.Xhtml } ).ToArray();
        if ( range is null )
            return elements.ToDictionary( element => element.Start );
        var bounds = new Dictionary<int, ( int Start, int End )>();
        foreach ( var run in SourceTextRuns.Scan( source, ct ) )
        {
            foreach ( var ancestor in run.Ancestors.Where( element => element.InBody ) )
            {
                var previous = bounds.GetValueOrDefault( ancestor.Start, ( run.Start, run.End ) );
                bounds[ ancestor.Start ] = ( Math.Min( previous.Start, run.Start ), Math.Max( previous.End, run.End ) );
            }
        }
        return elements.Where( element => range.Intersects( element ) &&
            ( element.Start >= range.Start && element.End <= range.End
                || bounds.TryGetValue( element.Start, out var content ) && content.Start >= range.Start && content.End <= range.End ) )
            .ToDictionary( element => element.Start );
    }
}
