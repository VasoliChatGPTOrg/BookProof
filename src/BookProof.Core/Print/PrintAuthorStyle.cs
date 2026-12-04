using AngleSharp.Css;
using AngleSharp.Css.Dom;
using AngleSharp.Css.Parser;
using System.Globalization;
using System.Text;

namespace Vipl.BookProof.Core;

/// <summary>Which rule of the book's author CSS states a print value.</summary>
public enum PrintAuthorSource
{
    /// <summary>A style rule for the root element or the body, whose values the whole text inherits.</summary>
    StyleRule,

    /// <summary>An <c>@page</c> rule without a page selector, which applies to every page.</summary>
    PageRule
}

/// <summary>A value the book's author CSS states for a print setting, and the kind of rule that states it.</summary>
public readonly record struct AuthorPrintValue( PrintSettingValue Value, PrintAuthorSource Source );

/// <summary>
/// What a book's author CSS states for the print settings it can supply: the document step of
/// <see cref="PrintSettingResolver"/>, between the profile and the output device. Stylesheets are read in the order they
/// apply, and only what a print uses counts:
/// <list type="bullet">
/// <item>Rules outside any group, and rules inside <c>@media</c> for print or all media without media features.
/// <c>@supports</c> and other groups, nested rules and imported sheets are not followed.</item>
/// <item>The paper and orientation come from the <c>size</c> of <c>@page</c> rules without a page selector. A CSS
/// page-size keyword names its catalog format, in portrait unless an orientation goes with it; an orientation alone
/// states only the orientation; one or two absolute lengths give a catalog or custom format and the orientation of its
/// edges. <c>auto</c> states nothing, and a size that is not valid takes no part.</item>
/// <item>The text settings come from style rules whose selector is exactly <c>html</c>, <c>:root</c> or <c>body</c>. A
/// declaration for the body wins over one for the root element, which the body inherits only where it states nothing or
/// <c>inherit</c>; for one element an important declaration wins, then the more specific selector, then the later one.</item>
/// <item>A value counts only where it converts exactly: an absolute length in the setting's unit, a unitless line height,
/// a whole count, hyphenation <c>auto</c>, <c>manual</c> or <c>none</c>, and a font family or alignment among the
/// setting's choices. A winning declaration that does not convert, such as a relative length, <c>normal</c> or a family
/// the setting does not offer, states nothing and still hides weaker declarations, as in the cascade.</item>
/// </list>
/// Margins, paragraph spacing and the styles of single elements are not read here.
/// </summary>
public sealed class PrintAuthorStyle
{
    private const string PaperKey = "paper", OrientationKey = "orientation";

    /// <summary>The elements of a document that bring CSS into a print, in the order they come: stylesheet links and style elements.</summary>
    private const string StyleSources = HtmlGrammar.StylesheetLinks + "," + HtmlTags.Style;

    /// <summary>
    /// Unknown declarations are kept, since the parser knows neither <c>size</c> nor the prefixed hyphenation properties,
    /// and so are selectors it cannot match, so that a page selector such as <c>:first</c> is not taken for none.
    /// </summary>
    private static readonly CssParserOptions ParserOptions = new()
    {
        IsIncludingUnknownDeclarations = true,
        IsToleratingInvalidSelectors = true
    };

    /// <summary>The settings the root element or the body states, each with how a value converts and the properties that state it.</summary>
    private static readonly ImmutableArray<TextSetting> TextSettings =
    [
        new( "font", FirstFamily, [ CssProperties.FontFamily ] ),
        new( "size", Length, [ CssProperties.FontSize ] ),
        new( "leading", static ( _, value ) => UnitlessNumber( value ), [ CssProperties.LineHeight ] ),
        new( "align", Choice, [ CssProperties.TextAlign ] ),
        new( "indent", Length, [ CssProperties.TextIndent ] ),
        new( "hyphenation", static ( _, value ) => Hyphenation( value ), [ CssProperties.Hyphens, CssProperties.EpubHyphens, CssProperties.WebkitHyphens ] ),
        new( "widows", static ( _, value ) => WholeNumber( value ), [ CssProperties.Widows ] ),
        new( "orphans", static ( _, value ) => WholeNumber( value ), [ CssProperties.Orphans ] ),
        new( "columns", static ( _, value ) => WholeNumber( value ), [ CssProperties.ColumnCount ] ),
        new( "columnGap", Length, [ CssProperties.ColumnGap ] )
    ];

    private PrintAuthorStyle( ImmutableDictionary<string, AuthorPrintValue> values ) => Values = values;

    /// <summary>A book whose CSS states nothing for print: every setting inherits from the device and the default.</summary>
    public static PrintAuthorStyle None { get; } = new( ImmutableDictionary.Create<string, AuthorPrintValue>( StringComparer.Ordinal ) );

    /// <summary>The settings author CSS can state here, by key; the registry marks each as one the document can supply.</summary>
    public static ImmutableArray<string> SettingKeys { get; } = [ PaperKey, OrientationKey, .. TextSettings.Select( setting => setting.Key ) ];

    /// <summary>The values the author CSS states, by setting key; each is one its setting accepts.</summary>
    public ImmutableDictionary<string, AuthorPrintValue> Values { get; }

    /// <summary>What the author CSS states for the setting and the rule that states it, or null where it states nothing read here.</summary>
    public AuthorPrintValue? Find( string key ) => Values.TryGetValue( key, out var stated ) ? stated : null;

    /// <summary>The value the author CSS states for the setting, as <see cref="PrintSettingResolver"/> takes it.</summary>
    public PrintSettingValue? Value( string key ) => Find( key )?.Value;

    /// <summary>Reads stylesheets in the order they apply, so that a later sheet wins over an earlier one where the cascade lets it.</summary>
    public static PrintAuthorStyle Read( IEnumerable<string> stylesheets, CancellationToken cancellationToken = default )
    {
        var parser = new CssParser( ParserOptions );
        var declarations = new AuthorDeclarations( cancellationToken );
        foreach ( var stylesheet in stylesheets )
        {
            declarations.Add( parser.ParseStyleSheet( stylesheet ).Rules );
        }

        var values = ImmutableDictionary.CreateBuilder<string, AuthorPrintValue>( StringComparer.Ordinal );
        if ( Winner( declarations.Page.Where( declaration => SizeOf( declaration ) is not null ) ) is { } size && SizeOf( size ) is { } page )
        {
            State( values, PaperKey, page.Paper, PrintAuthorSource.PageRule );
            State( values, OrientationKey, page.Orientation, PrintAuthorSource.PageRule );
        }

        foreach ( var setting in TextSettings )
        {
            State( values, setting.Key, TextValue( setting, declarations ), PrintAuthorSource.StyleRule );
        }

        return new( values.ToImmutable() );
    }

    /// <summary>
    /// Reads the CSS a print of the book uses: for each document in reading order, its linked local stylesheets and its own
    /// style elements in the order they come, each stylesheet once, where it is first linked. A remote stylesheet, one
    /// whose bytes do not decode and the styles this application adds for display take no part. The book is only read.
    /// </summary>
    public static PrintAuthorStyle Read( Book book, CancellationToken cancellationToken = default ) => Read( Stylesheets( book, cancellationToken ), cancellationToken );

    private static IEnumerable<string> Stylesheets( Book book, CancellationToken cancellationToken )
    {
        var linked = new HashSet<string>( StringComparer.Ordinal );
        foreach ( var document in book.Documents )
        {
            foreach ( var element in document.Dom.QuerySelectorAll( StyleSources ) )
            {
                cancellationToken.ThrowIfCancellationRequested();
                if ( element.LocalName.Equals( HtmlTags.Style, StringComparison.OrdinalIgnoreCase ) )
                {
                    if ( !element.HasAttribute( MarkupAttributes.DataBookproofInjected ) )
                    {
                        yield return element.TextContent;
                    }

                    continue;
                }

                var href = element.GetAttribute( MarkupAttributes.Href )!;
                var path = Book.IsRemote( href ) ? null : Book.ResolvePath( document.Path, href );
                if ( path is not null && linked.Add( path ) && book.Resources.TryGetValue( path, out var bytes ) && Decoded( bytes ) is { } css )
                {
                    yield return css;
                }
            }
        }
    }

    /// <summary>A stylesheet's text, or null when its bytes do not decode.</summary>
    private static string? Decoded( ImmutableArray<byte> bytes )
    {
        try
        {
            return Book.Decode( bytes );
        }
        catch ( DecoderFallbackException )
        {
            return null;
        }
    }

    /// <summary>Keeps a value its setting accepts; any other, such as a font size of 40pt, states nothing.</summary>
    private static void State( ImmutableDictionary<string, AuthorPrintValue>.Builder values, string key, PrintSettingValue? value, PrintAuthorSource source )
    {
        if ( value is { } stated && PrintSettingRegistry.Find( key )!.Accepts( stated ) )
        {
            values[ key ] = new( stated, source );
        }
    }

    /// <summary>
    /// What the winning declaration for the body states, or the root element's where the body has none or inherits. A
    /// winning declaration that does not convert states nothing.
    /// </summary>
    private static PrintSettingValue? TextValue( TextSetting setting, AuthorDeclarations declarations )
    {
        var forBody = Winner( declarations.Body.Where( setting.IsStatedBy ) );
        var winner = forBody is null || forBody.Value.Equals( CssVocabulary.Inherit, StringComparison.OrdinalIgnoreCase ) ? Winner( declarations.Root.Where( setting.IsStatedBy ) ) : forBody;
        return winner is null ? null : setting.Convert( PrintSettingRegistry.Find( setting.Key )!, winner.Value.Trim() );
    }

    /// <summary>The declaration the cascade applies among those for one element: important first, then the more specific selector, then the later one.</summary>
    private static AuthorDeclaration? Winner( IEnumerable<AuthorDeclaration> declarations ) =>
        declarations.MaxBy( declaration => ( declaration.Important, declaration.Specificity, declaration.Order ) );

    /// <summary>What a page <c>size</c> declaration states; null for another property or a size a renderer ignores.</summary>
    private static PageSize? SizeOf( AuthorDeclaration declaration )
    {
        if ( !declaration.Property.Equals( CssPagedMedia.Size, StringComparison.OrdinalIgnoreCase ) )
            return null;
        var words = declaration.Value.Split( ( char[]? ) null, StringSplitOptions.RemoveEmptyEntries );
        return words switch
        {
            [ var only ] when only.Equals( CssPagedMedia.AutoSize, StringComparison.OrdinalIgnoreCase ) => new( null, null ),
            [ _ ] or [ _, _ ] => EdgeSize( words ) ?? KeywordSize( words ),
            _ => null
        };
    }

    /// <summary>The format and orientation of one or two absolute lengths, the width first; one length is a square page.</summary>
    private static PageSize? EdgeSize( string[] words )
    {
        if ( CssLengths.ToMicrometers( words[ 0 ] ) is not { } width || CssLengths.ToMicrometers( words[ ^ 1 ] ) is not { } height || !PaperCatalog.IsCustomSize( width, height ) )
            return null;
        return new( PrintSettingValue.Of( PaperCatalog.Custom( width, height ).Id ), PrintSettingValue.Of( width > height ? CssPagedMedia.Landscape : CssPagedMedia.Portrait ) );
    }

    /// <summary>A page-size keyword, an orientation, or both in either order; a keyword alone is portrait, as CSS defines it.</summary>
    private static PageSize? KeywordSize( string[] words )
    {
        string[] named = [ .. words.Select( word => Keyword( CssPagedMedia.PageSizes, word ) ).OfType<string>() ];
        string[] turned = [ .. words.Select( word => Keyword( CssPagedMedia.Orientations, word ) ).OfType<string>() ];
        if ( named.Length > 1 || turned.Length > 1 || named.Length + turned.Length != words.Length )
            return null;
        var paper = named is [ var keyword ] && PaperCatalog.Find( keyword ) is { } format ? PrintSettingValue.Of( format.Id ) : ( PrintSettingValue? ) null;
        var orientation = turned.SingleOrDefault() ?? ( named.Length == 1 ? CssPagedMedia.Portrait : null );
        return new( paper, orientation is null ? null : PrintSettingValue.Of( orientation ) );
    }

    /// <summary>Whether a media list applies to a print: one medium is print or all, not negated and without features that cannot be tested here.</summary>
    private static bool ForPrint( IMediaList media ) =>
        media.Any( medium => !medium.IsInverse && !medium.Features.Any() && Keyword( CssPagedMedia.PrintMediaTypes, medium.Type ) is not null );

    /// <summary>The first family of a font-family list where the setting offers it, in the setting's spelling; later families are only fallbacks.</summary>
    private static PrintSettingValue? FirstFamily( PrintSettingDefinition definition, string value ) =>
        FontFamilies.Parse( value ) is [ var first, .. ] ? Choice( definition, first ) : null;

    /// <summary>One of the setting's choices in any letter case, in the setting's spelling.</summary>
    private static PrintSettingValue? Choice( PrintSettingDefinition definition, string value ) =>
        Keyword( definition.Choices, value ) is { } choice ? PrintSettingValue.Of( choice ) : null;

    /// <summary>An absolute length in the setting's unit where it converts without rounding.</summary>
    private static PrintSettingValue? Length( PrintSettingDefinition definition, string value ) =>
        CssLengths.ToExact( value, definition.Unit ) is { } length ? PrintSettingValue.Of( length ) : null;

    /// <summary>A unitless line height: the factor of the font size that the setting holds.</summary>
    private static PrintSettingValue? UnitlessNumber( string value ) =>
        decimal.TryParse( value, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var factor ) ? PrintSettingValue.Of( factor ) : null;

    private static PrintSettingValue? WholeNumber( string value ) =>
        int.TryParse( value, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var count ) ? PrintSettingValue.Of( count ) : null;

    /// <summary>Automatic hyphenation for <c>auto</c>; none for <c>none</c> and for <c>manual</c>, which breaks only where the text marks it.</summary>
    private static PrintSettingValue? Hyphenation( string value ) =>
        Keyword( CssHyphens.Keywords, value ) is { } keyword ? PrintSettingValue.Of( keyword == CssHyphens.Auto ) : null;

    /// <summary>The keyword of the list a CSS value names in any letter case, in the list's spelling.</summary>
    private static string? Keyword( ImmutableArray<string> keywords, string? value ) =>
        keywords.FirstOrDefault( keyword => keyword.Equals( value, StringComparison.OrdinalIgnoreCase ) );

    /// <summary>The paper and orientation a page size states; either may be missing.</summary>
    private readonly record struct PageSize( PrintSettingValue? Paper, PrintSettingValue? Orientation );

    /// <summary>A setting the root element or the body states, how a CSS value converts to it, and the properties that state it.</summary>
    private sealed record TextSetting( string Key, Func<PrintSettingDefinition, string, PrintSettingValue?> Convert, ImmutableArray<string> Properties )
    {
        public bool IsStatedBy( AuthorDeclaration declaration ) => Properties.Contains( declaration.Property, StringComparer.OrdinalIgnoreCase );
    }

    /// <summary>One declaration of a rule a print uses, with what the cascade compares.</summary>
    private sealed record AuthorDeclaration( string Property, string Value, bool Important, Priority Specificity, int Order );

    /// <summary>
    /// The declarations of the rules a print uses, in the order they come, for the root element, the body and every page.
    /// It owns the running order, so that the declarations of later rules and later sheets compare as later.
    /// </summary>
    private sealed class AuthorDeclarations( CancellationToken cancellationToken )
    {
        private int _order;

        public List<AuthorDeclaration> Root { get; } = [];

        public List<AuthorDeclaration> Body { get; } = [];

        public List<AuthorDeclaration> Page { get; } = [];

        public void Add( ICssRuleList rules )
        {
            foreach ( var rule in rules )
            {
                cancellationToken.ThrowIfCancellationRequested();
                switch ( rule )
                {
                    case ICssMediaRule media when ForPrint( media.Media ):
                        Add( media.Rules );
                        break;
                    case ICssPageRule page when string.IsNullOrWhiteSpace( page.SelectorText ):
                        Add( page.Style, [ ( Page, default ) ] );
                        break;
                    case ICssStyleRule style:
                        Add( style.Style, [ .. Targets( style.Selector ) ] );
                        break;
                }
            }
        }

        private void Add( ICssStyleDeclaration style, ImmutableArray<( List<AuthorDeclaration> Into, Priority Specificity )> targets )
        {
            foreach ( var property in style )
            {
                _order ++;
                foreach ( var ( into, specificity ) in targets )
                {
                    into.Add( new( property.Name, property.Value, property.IsImportant, specificity, _order ) );
                }
            }
        }

        /// <summary>The root element or the body for each selector of the list that names exactly one of them, with that selector's specificity.</summary>
        private IEnumerable<( List<AuthorDeclaration> Into, Priority Specificity )> Targets( ISelector selector )
        {
            IEnumerable<ISelector> list = selector is IMultiSelector and IEnumerable<ISelector> items ? items : [ selector ];
            foreach ( var item in list )
            {
                var text = item.Text.Trim();
                if ( text.Equals( HtmlTags.Body, StringComparison.OrdinalIgnoreCase ) )
                {
                    yield return ( Body, item.Specificity );
                }
                else if ( text.Equals( HtmlTags.Html, StringComparison.OrdinalIgnoreCase ) || text.Equals( CssRules.RootPseudoClass, StringComparison.OrdinalIgnoreCase ) )
                {
                    yield return ( Root, item.Specificity );
                }
            }
        }
    }
}
