using System.Globalization;
using System.Text.RegularExpressions;
using AngleSharp;
using AngleSharp.Css.Dom;
using AngleSharp.Dom;
using AngleSharp.Html.Dom;
using AngleSharp.Html.Parser;

namespace Vipl.BookProof.Findings;

/// <summary>
/// Compares the text and background colors that the stylesheets and style attributes of a document state (WCAG 2.2, criterion 1.4.3). Text without a
/// stated color counts as black, a page without a stated background as white. Text over an image, in a see-through color or in a color that this
/// check cannot read has no finding, because its contrast is not known. Neither has a document with a stylesheet that is remote or missing or that
/// imports another one, because the colors could stand there. A rule or a stylesheet under a condition such as <c>@media</c> is not read.
/// </summary>
internal static partial class ContrastAudit
{
    // WCAG 2.2, 1.4.3: 4.5 to 1, and 3 to 1 for text of at least 18 points (24 pixels), or 14 points (18.66 pixels) in bold.
    private const double RequiredRatio = 4.5;
    private const double RequiredLargeRatio = 3;
    private const double LargeTextSize = 24;
    private const double LargeBoldTextSize = 18.66;
    private const int BoldWeight = 700;
    private const string BackgroundImage = "background-image";
    private const string Opacity = "opacity";
    private const string Opaque = "1";
    private const string NoImage = "none";

    private static readonly ImmutableArray<string> ReadProperties =
        [ CssProperties.Color, CssProperties.BackgroundColor, BackgroundImage, CssProperties.Display, CssProperties.Visibility, Opacity ];

    [ GeneratedRegex( @"^rgba?\(\s*(?<red>\d+),\s*(?<green>\d+),\s*(?<blue>\d+)(,\s*(?<alpha>[\d.]+))?\s*\)$" ) ]
    private static partial Regex RgbColor();

    /// <summary>An opaque color of the page.</summary>
    private readonly record struct PageColor( byte Red, byte Green, byte Blue )
    {
        private double Luminance => .2126 * Linear( Red ) + .7152 * Linear( Green ) + .0722 * Linear( Blue );

        internal double Contrast( PageColor other )
        {
            var ( first, second ) = ( Luminance, other.Luminance );
            return ( Math.Max( first, second ) + .05 ) / ( Math.Min( first, second ) + .05 );
        }

        private static double Linear( byte channel )
        {
            var value = channel / 255d;
            return value <= .04045 ? value / 12.92 : Math.Pow( ( value + .055 ) / 1.055, 2.4 );
        }

        public override string ToString() => $"#{Red:X2}{Green:X2}{Blue:X2}";
    }

    /// <summary>The colors in which an element draws its own text; an unknown one is null.</summary>
    private readonly record struct Paint( PageColor? Text, PageColor? Background, bool Hidden );

    private sealed record ColorRule( ICssStyleRule Rule, int Order );

    /// <summary>
    /// Whether a text is large. A computed style reads the whole cascade, so elements with the same name, style attribute, font rules and kind of
    /// parent share one answer.
    /// </summary>
    private sealed class TextSizes( IDocument document )
    {
        private readonly ImmutableArray<ICssStyleRule> _rules =
        [
            .. CssRules.Descendants( Stylesheets( document ).SelectMany( sheet => sheet.Rules ) )
                .OfType<ICssStyleRule>()
                .Where( rule => CssRules.Parsed( rule ) && rule.Style.Any( property => property.Name.StartsWith( CssProperties.Font, StringComparison.Ordinal ) ) )
        ];
        private readonly Dictionary<IElement, int> _kinds = [];
        private readonly Dictionary<( int Parent, string Name, string? Style, string Rules ), int> _known = [];
        private readonly Dictionary<int, bool> _large = [];

        internal bool IsLarge( IElement element )
        {
            var kind = Kind( element );
            if ( !_large.TryGetValue( kind, out var large ) )
            {
                _large[ kind ] = large = Large( element );
            }

            return large;
        }

        private int Kind( IElement? element )
        {
            if ( element is null )
                return - 1;
            if ( _kinds.TryGetValue( element, out var kind ) )
                return kind;
            var rules = string.Join( ',', Enumerable.Range( 0, _rules.Length ).Where( index => _rules[ index ].Selector.Match( element, null ) ) );
            var key = ( Kind( element.ParentElement ), element.LocalName, element.GetAttribute( MarkupAttributes.Style ), rules );
            if ( !_known.TryGetValue( key, out kind ) )
            {
                _known[ key ] = kind = _known.Count;
            }

            return _kinds[ element ] = kind;
        }

        private static bool Large( IElement element )
        {
            var style = CssEnvironment.ComputedStyle( element );
            if ( style?.GetPropertyValue( CssProperties.FontSize ) is not { } text || !text.EndsWith( "px", StringComparison.Ordinal ) ||
                !double.TryParse( text.AsSpan( 0, text.Length - 2 ), CultureInfo.InvariantCulture, out var size ) )
            {
                return false;
            }

            var weight = style.GetPropertyValue( CssProperties.FontWeight );
            var bold = weight == "bold" || int.TryParse( weight, CultureInfo.InvariantCulture, out var number ) && number >= BoldWeight;
            return size >= ( bold ? LargeBoldTextSize : LargeTextSize );
        }
    }

    /// <summary>One finding for each pair of colors with too little contrast, at the first element of the document that shows text in it.</summary>
    internal static IEnumerable<AccessibilityFinding> Run( string path, string source, IReadOnlyDictionary<string, string> stylesheets, CancellationToken ct )
    {
        using var document = new HtmlParser( new HtmlParserOptions
        {
            IsKeepingSourceReferences = true
        }, BrowsingContext.New( CssEnvironment.Configuration ) ).ParseDocument( source );
        if ( !ReadLinkedStylesheets( document, path, stylesheets ) )
            return [];

        var rules = Rules( document );
        var sizes = new TextSizes( document );
        if ( document.Body is not { } body || rules.Length == 0 && document.QuerySelector( $"[{MarkupAttributes.Style}]" ) is null )
            return [];

        Dictionary<( PageColor Text, PageColor Background, double Required ), ( IElement Element, int Count )> pairs = [];
        Visit( body, Painted( document.DocumentElement, new( new( 0, 0, 0 ), new( byte.MaxValue, byte.MaxValue, byte.MaxValue ), false ), rules ) );
        return pairs.OrderBy( pair => pair.Value.Element.SourceReference!.Position.Index ).Select( Finding );

        void Visit( IElement element, Paint inherited )
        {
            ct.ThrowIfCancellationRequested();
            var paint = Painted( element, inherited, rules );
            if ( paint.Hidden || element.NamespaceUri != XmlNamespaces.Xhtml )
                return;
            if ( paint is { Text: { } text, Background: { } background } && element.SourceReference is not null && ShowsText( element ) && Missing( element, text.Contrast( background ), sizes ) is { } required )
            {
                var ( first, count ) = pairs.GetValueOrDefault( ( text, background, required ), ( element, 0 ) );
                pairs[ ( text, background, required ) ] = ( first, count + 1 );
            }

            foreach ( var child in element.Children )
            {
                Visit( child, paint );
            }
        }

        AccessibilityFinding Finding( KeyValuePair<( PageColor Text, PageColor Background, double Required ), ( IElement Element, int Count )> pair )
        {
            var ( ( text, background, required ), ( element, count ) ) = pair;
            var offset = element.SourceReference!.Position.Index;
            var ratio = Math.Floor( text.Contrast( background ) * 100 ) / 100;
            var evidence = string.Create( CultureInfo.InvariantCulture, $"{text} / {background} · {ratio:0.00}:1 < {required}:1 · ×{count}" );
            return new( AccessibilityRule.LowContrast, AccessibilitySeverity.Warning, path, offset, SourceXml.TagEnd( source, offset ) - offset, evidence );
        }
    }

    /// <summary>
    /// Puts each linked stylesheet in the place of its link, because the cascade follows the order of the document. False when a stylesheet that
    /// applies to the document is not in the book or imports another one.
    /// </summary>
    private static bool ReadLinkedStylesheets( IDocument document, string path, IReadOnlyDictionary<string, string> stylesheets )
    {
        foreach ( var link in document.QuerySelectorAll( HtmlGrammar.StylesheetLinks ).Where( Unconditional ) )
        {
            var href = link.GetAttribute( MarkupAttributes.Href )!;
            if ( Book.IsRemote( href ) || !stylesheets.TryGetValue( Book.ResolvePath( path, href ), out var css ) )
                return false;
            var style = document.CreateElement( HtmlTags.Style );
            style.TextContent = css;
            link.InsertAfter( style );
        }

        return !Stylesheets( document ).SelectMany( sheet => sheet.Rules ).OfType<ICssImportRule>().Any();
    }

    private static bool Unconditional( IElement stylesheet ) => stylesheet.GetAttribute( MarkupAttributes.Media ) is null or "" or "all" or "screen";

    private static IEnumerable<ICssStyleSheet> Stylesheets( IDocument document ) => document.QuerySelectorAll( HtmlTags.Style )
        .Where( Unconditional )
        .OfType<IHtmlStyleElement>()
        .Select( style => style.Sheet )
        .OfType<ICssStyleSheet>();

    /// <summary>The ratio that the text needs and does not have, or null. The computed font decides only where the size of the text matters.</summary>
    private static double? Missing( IElement element, double ratio, TextSizes sizes ) => ratio switch
    {
        >= RequiredRatio => null,
        < RequiredLargeRatio => sizes.IsLarge( element ) ? RequiredLargeRatio : RequiredRatio,
        _ => sizes.IsLarge( element ) ? null : RequiredRatio
    };

    private static bool ShowsText( IElement element ) => element.ChildNodes.OfType<IText>().Any( text => !string.IsNullOrWhiteSpace( text.Data ) );

    /// <summary>The rules that can change a color or hide text, in cascade order.</summary>
    private static ImmutableArray<ColorRule> Rules( IDocument document ) =>
    [
        .. Stylesheets( document )
            .SelectMany( sheet => sheet.Rules.OfType<ICssStyleRule>() )
            .Where( rule => CssRules.Parsed( rule ) && rule.Style.Any( property => ReadProperties.Contains( property.Name ) ) )
            .Select( ( rule, order ) => new ColorRule( rule, order ) )
    ];

    private static Paint Painted( IElement element, Paint inherited, ImmutableArray<ColorRule> rules )
    {
        ColorRule[] matching = [ .. rules.Where( rule => rule.Rule.Selector.Match( element, null ) ) ];
        var hidden = inherited.Hidden || element.HasAttribute( MarkupAttributes.Hidden ) || CssProperties.HidesContent( Value( CssProperties.Display ), Value( CssProperties.Visibility ) );
        var solid = Value( Opacity ) is null or Opaque;
        var text = Value( CssProperties.Color ) switch
        {
            null when element.LocalName == HtmlTags.Anchor && element.HasAttribute( MarkupAttributes.Href ) => null,
            null or CssVocabulary.Inherit => inherited.Text,
            var value => Read( value ).Color
        };
        var background = Value( CssProperties.BackgroundColor ) switch
        {
            null or CssVocabulary.Initial => inherited.Background,
            var value => Read( value ) is { Transparent: true } ? inherited.Background : Read( value ).Color
        };
        if ( Value( BackgroundImage ) is not ( null or NoImage or CssVocabulary.Initial ) )
        {
            background = null;
        }

        return new( solid ? text : null, background, hidden );

        // Importance decides first, then the style attribute, the specificity and the order.
        string? Value( string property )
        {
            var own = element.HasAttribute( MarkupAttributes.Style ) ? element.GetStyle()?.GetProperty( property ) : null;
            var rule = matching
                .Where( rule => rule.Rule.Style.GetProperty( property ) is { Value.Length: > 0 } )
                .OrderBy( rule => rule.Rule.Style.GetProperty( property )!.IsImportant )
                .ThenBy( rule => rule.Rule.Selector.Specificity )
                .ThenBy( rule => rule.Order )
                .LastOrDefault()
                ?.Rule.Style.GetProperty( property );
            return own is { Value.Length: > 0 } && ( own.IsImportant || rule is not { IsImportant: true } ) ? own.Value : rule?.Value;
        }
    }

    private static ( PageColor? Color, bool Transparent ) Read( string value )
    {
        if ( RgbColor().Match( value ) is not { Success: true } match )
            return ( null, false );
        var alpha = match.Groups[ "alpha" ] is { Success: true } group ? double.Parse( group.Value, CultureInfo.InvariantCulture ) : 1;
        return alpha switch
        {
            0 => ( null, true ),
            1 when Channel( "red" ) is { } red && Channel( "green" ) is { } green && Channel( "blue" ) is { } blue => ( new( red, green, blue ), false ),
            _ => ( null, false )
        };

        byte? Channel( string name ) => byte.TryParse( match.Groups[ name ].Value, CultureInfo.InvariantCulture, out var channel ) ? channel : null;
    }
}
