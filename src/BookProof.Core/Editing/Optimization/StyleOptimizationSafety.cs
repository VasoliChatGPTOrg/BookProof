using AngleSharp.Css.Dom;
using AngleSharp.Css.Parser;
using AngleSharp.Dom;
using System.Text.RegularExpressions;

namespace Vipl.BookProof.Core;

/// <summary>Normalization needs a narrower proof than accepting authored CSS for reading or validation.</summary>
internal static partial class StyleOptimizationSafety
{
    [ GeneratedRegex( @"\[\s*(?:[\w-]+|\*)\s*\|(?![=])", RegexOptions.CultureInvariant ) ]
    private static partial Regex NamespacedAttributeSelector();

    private static readonly ImmutableHashSet<string> Properties =
    [
        CssProperties.FontFamily,
        CssProperties.FontSize,
        CssProperties.FontWeight,
        CssProperties.FontStyle,
        CssProperties.FontVariant,
        CssProperties.FontVariantCaps,
        CssProperties.Color,
        CssProperties.BackgroundColor,
        CssProperties.LineHeight,
        CssProperties.TextAlign,
        CssProperties.TextIndent,
        CssProperties.TextDecoration,
        CssProperties.TextTransform,
        CssProperties.LetterSpacing,
        CssProperties.WordSpacing,
        CssProperties.WhiteSpace,
        CssProperties.VerticalAlign,
        CssProperties.Margin,
        CssProperties.MarginTop,
        CssProperties.MarginRight,
        CssProperties.MarginBottom,
        CssProperties.MarginLeft,
        CssProperties.Padding,
        CssProperties.PaddingTop,
        CssProperties.PaddingRight,
        CssProperties.PaddingBottom,
        CssProperties.PaddingLeft,
        CssProperties.Border,
        CssProperties.BorderTop,
        CssProperties.BorderRight,
        CssProperties.BorderBottom,
        CssProperties.BorderLeft,
        CssProperties.BorderColor,
        CssProperties.BorderStyle,
        CssProperties.BorderWidth,
        CssProperties.Width,
        CssProperties.Height,
        CssProperties.MinWidth,
        CssProperties.MaxWidth,
        CssProperties.MaxHeight,
        CssProperties.Display,
        CssProperties.Visibility,
        CssProperties.BorderCollapse,
        CssProperties.BorderSpacing,
        CssProperties.ListStyle,
        CssProperties.ListStyleType,
        CssProperties.ListStylePosition,
        CssProperties.BreakBefore,
        CssProperties.BreakAfter,
        CssProperties.BreakInside,
        CssProperties.PageBreakBefore,
        CssProperties.PageBreakAfter,
        CssProperties.PageBreakInside,
        CssProperties.Orphans,
        CssProperties.Widows,
        CssProperties.Hyphens,
        CssProperties.EpubHyphens,
        CssProperties.WebkitHyphens
    ];

    internal static readonly ImmutableArray<string> TextProperties =
    [
        CssProperties.FontFamily,
        CssProperties.FontSize,
        CssProperties.FontWeight,
        CssProperties.FontStyle,
        CssProperties.FontVariant,
        CssProperties.FontVariantCaps,
        CssProperties.LineHeight,
        CssProperties.Color,
        CssProperties.TextDecoration,
        CssProperties.TextTransform,
        CssProperties.WhiteSpace,
        CssProperties.LetterSpacing,
        CssProperties.WordSpacing,
        CssProperties.VerticalAlign
    ];

    internal static bool CanNormalize( string source, DesignDocument model, DirectStylesheet layer, IReadOnlySet<int>? blocks, bool local, CancellationToken ct )
    {
        if ( model.Body is not { } body || model.HasUnresolvedStylesheets )
            return false;
        var written = SourceXml.Read( source, ct ).ToDictionary( element => element.Start );
        var starts = new HashSet<int>();
        foreach ( var element in model.Document.All )
        {
            ct.ThrowIfCancellationRequested();
            if ( DesignDocument.SourceStart( element ) is not { } start )
                continue;
            if ( !starts.Add( start ) || !written.TryGetValue( start, out var original )
                || original.Local != element.LocalName || original.Namespace != element.NamespaceUri
                || original.Attributes.Any( attribute => !element.Attributes.Any( rendered => rendered.Name == attribute.Name ) ) )
                return false;
        }
        if ( model.Document.QuerySelector( HtmlTags.Script ) is not null || model.Document.All.Any( element =>
            element.Attributes.Any( attribute => attribute.LocalName.StartsWith( MarkupAttributes.EventHandlerPrefix, StringComparison.OrdinalIgnoreCase ) ) ) )
            return false;
        var parser = new CssParser( new CssParserOptions
        {
            IsIncludingUnknownDeclarations = true,
            IsIncludingUnknownRules = true
        } );
        foreach ( var style in model.Document.QuerySelectorAll( HtmlTags.Style ) )
        {
            ct.ThrowIfCancellationRequested();
            if ( model.IsInjectedStylesheet( style ) && style.GetAttribute( MarkupAttributes.DataBookproofInjected ) == layer.Path )
                continue;
            foreach ( var rule in parser.ParseStyleSheet( style.TextContent ).Rules )
            {
                if ( rule is not ICssStyleRule declaration )
                {
                    if ( rule.CssText.StartsWith( CssRules.FontFaceRule, StringComparison.OrdinalIgnoreCase )
                        || rule.CssText.StartsWith( CssRules.NamespaceRule, StringComparison.OrdinalIgnoreCase )
                        || rule.CssText.StartsWith( CssRules.CharsetRule, StringComparison.OrdinalIgnoreCase ) )
                        continue;
                    return false;
                }
                if ( declaration.SelectorText.IndexOfAny( [ ':', '\\' ] ) >= 0
                    || NamespacedAttributeSelector().IsMatch( declaration.SelectorText )
                    || declaration.SelectorText.Contains( layer.Catalog.ScopeClass, StringComparison.Ordinal )
                    || declaration.Rules.Length > 0 || !SafeProperties( declaration.Style, body ) )
                    return false;
                if ( local && declaration.SelectorText.Split( ',' ).Any( selector =>
                    selector.Trim().Any( char.IsWhiteSpace ) || selector.IndexOfAny( [ '>', '+', '~', '[', ']' ] ) >= 0 ) )
                    return false;
            }
        }
        IElement[] roots = blocks is null ? [ body ] : [ .. blocks.Select( index => model.Blocks[ index ] ) ];
        foreach ( var element in roots.SelectMany( root => root.QuerySelectorAll( "*" ).Prepend( root ).Concat( root.Ancestors<IElement>() ) ).Distinct() )
        {
            ct.ThrowIfCancellationRequested();
            if ( element.GetAttribute( MarkupAttributes.Style ) is not { Length: > 0 } inline )
                continue;
            var rules = parser.ParseStyleSheet( "* {" + inline + "}" ).Rules;
            if ( rules.Length != 1 || rules[ 0 ] is not ICssStyleRule inlineRule || !SafeProperties( inlineRule.Style, body ) )
                return false;
        }
        return true;
    }

    /// <summary>
    /// Every declaration names an allowed property with a value the appearance proof can compare. The body's computed style holds
    /// only values the cascade sets on it, so it cannot tell whether a property is supported.
    /// </summary>
    private static bool SafeProperties( ICssStyleDeclaration style, IElement body ) => style.All( property =>
        Properties.Contains( property.Name )
        && ( !property.Value.Contains( '(' ) || property.Name is CssProperties.Color or CssProperties.BackgroundColor
            && CssRules.BasicColorFunctions.Any( function => property.Value.StartsWith( function, StringComparison.OrdinalIgnoreCase ) )
            && property.Value.IndexOf( '(', property.Value.IndexOf( '(' ) + 1 ) < 0 )
        && property.Value is not ( "revert" or "revert-layer" )
        && ( property.Name != CssProperties.Display || property.Value is "none" or "inline" or "block" or "inline-block"
            or "list-item" or "table" or "table-row" or "table-cell" or "table-caption" or "table-row-group" ) );

    internal static bool SameText( IElement first, IElement second ) => TextProperties.All( property =>
        DesignDocument.ComputedValue( first, property ) == DesignDocument.ComputedValue( second, property ) );

    /// <summary>
    /// Whether an inline element draws nothing of its own. The computed style holds only values the cascade sets, so an unset
    /// property keeps its initial value: inline display, no margin and no padding.
    /// </summary>
    internal static bool NeutralInlineBox( IElement element )
    {
        if ( DesignDocument.ComputedValue( element, CssProperties.Display ) is not ( null or "" or "inline" ) )
            return false;
        if ( DesignDocument.ComputedValue( element, CssProperties.VerticalAlign ) is not ( null or "" or "baseline" or "0" or "0px" )
            || DesignDocument.ComputedValue( element, CssProperties.TextDecoration ) is not ( null or "" or "none" )
            || DesignDocument.ComputedValue( element, CssProperties.TextTransform ) is not ( null or "" or "none" ) )
            return false;
        var size = DesignDocument.ComputedValue( element, CssProperties.FontSize )?.Trim();
        if ( size is "larger" or "smaller"
            || size is not null && size.EndsWith( "em", StringComparison.Ordinal ) && !size.EndsWith( "rem", StringComparison.Ordinal ) && size != "1em"
            || size is not null && size.EndsWith( '%' ) && size != "100%" )
            return false;
        var background = DesignDocument.ComputedValue( element, CssProperties.BackgroundColor )?.Replace( " ", "", StringComparison.Ordinal );
        if ( background is not ( null or "" or "transparent" or "rgba(0,0,0,0)" ) )
            return false;
        foreach ( var property in new[]
        {
            CssProperties.MarginTop, CssProperties.MarginRight, CssProperties.MarginBottom, CssProperties.MarginLeft,
            CssProperties.PaddingTop, CssProperties.PaddingRight, CssProperties.PaddingBottom, CssProperties.PaddingLeft
        } )
        {
            if ( DesignDocument.ComputedValue( element, property ) is not ( null or "" or "0" or "0px" ) )
                return false;
        }
        var border = DesignDocument.ComputedValue( element, CssProperties.BorderStyle );
        return DesignDocument.ComputedValue( element, CssProperties.Width ) is null or "" or "auto"
            && DesignDocument.ComputedValue( element, CssProperties.Height ) is null or "" or "auto"
            && ( string.IsNullOrEmpty( border ) || border.Split( ' ', StringSplitOptions.RemoveEmptyEntries ).All( value => value == "none" ) );
    }
}
