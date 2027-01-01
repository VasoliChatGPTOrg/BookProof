using System.Globalization;
using System.Text;
using AngleSharp.Css;
using AngleSharp.Css.Dom;
using AngleSharp.Css.Parser;
using AngleSharp.Dom;

namespace Vipl.BookProof.PrintModel;

/// <summary>Where the book states a print value: the rule of its author CSS, or its package.</summary>
public enum PrintAuthorSource
{
    /// <summary>A style rule for the root element or the body, whose values the whole text inherits.</summary>
    StyleRule,

    /// <summary>An <c>@page</c> rule without a page selector, which applies to every page.</summary>
    PageRule,

    /// <summary>A style rule for the paragraph element <c>p</c>, which states the paragraph settings of the body text.</summary>
    ParagraphRule,

    /// <summary>The spine of the package, whose page progression says on which edge the book is bound (#618).</summary>
    PageProgression
}

/// <summary>A value the book states for a print setting, and what states it.</summary>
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
/// <item>The text settings come from style rules whose selector is exactly <c>html</c>, <c>:root</c>, <c>body</c> or
/// <c>p</c>, or is <c>*</c>, which names each of them; a selector list counts for each of these it names. Issue #444 (author CSS in the precedence): the paragraph
/// element is read because the registry lets the document supply paragraph settings, and the paragraph spacing exists only
/// there. The font, size and columns come from the body, or the root element where the body states nothing or
/// <c>inherit</c>; the columns are read from <c>column-count</c> and from the count of the <c>columns</c> shorthand. The paragraph settings that CSS inherits (leading, alignment, indent, hyphenation, widows and orphans)
/// come from <c>p</c>, then the body, then the root element, each taken where the nearer element states nothing or
/// <c>inherit</c>. The space before and after a paragraph, which CSS does not inherit, come from the <c>margin-top</c> and
/// <c>margin-bottom</c> of <c>p</c> only. For one element an important declaration wins, then the more specific selector,
/// then the later one.</item>
/// <item>A value counts only where it converts exactly: an absolute length in the setting's unit, a length in <c>em</c>
/// for a setting kept in em, a unitless line height, a whole count, hyphenation <c>auto</c>, <c>manual</c> or <c>none</c>,
/// and a font family or alignment among the setting's choices. A winning declaration that does not convert, such as a
/// relative length, <c>normal</c> or a family the setting does not offer, states nothing and still hides weaker
/// declarations, as in the cascade.</item>
/// <item>Issue #618: the binding edge comes from the package of the book rather than from its CSS: a spine whose pages progress
/// from right to left states the right edge (<see cref="PrintMargins.BindingOf"/>).</item>
/// <item>A stylesheet longer than <see cref="MaximumStylesheetLength"/> takes no part and is counted in
/// <see cref="TooLargeStylesheets"/>; malformed CSS is read as CSS error recovery reads it, so a broken rule states nothing.</item>
/// </list>
/// Compound and descendant selectors such as <c>body p</c> or <c>p.first</c>, classes and the styles of other elements are
/// not read. Neither are the page margins: the print engine lets the book's own <c>@page</c> margins apply only while the
/// <c>docMargins</c> toggle is on, which a value inherited here would contradict (#417).
/// </summary>
public sealed class PrintAuthorStyle
{
    private const string PaperKey = "paper", OrientationKey = "orientation";

    /// <summary>The longest stylesheet read, in characters; a book's CSS is far shorter, and a longer sheet is no stylesheet to guess from.</summary>
    public const int MaximumStylesheetLength = 2 * 1024 * 1024;

    /// <summary>The unit of the paragraph spacing settings, which CSS states relative to the paragraph's font size.</summary>
    private const string EmUnit = "em", RootEmUnit = "rem";

    /// <summary>The selector of a rule for all elements, which many books start with to take the margins of the browser away.</summary>
    private const string EveryElement = "*";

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

    /// <summary>The body, then the root element: where the font, the size and the columns come from.</summary>
    private static readonly ImmutableArray<AuthorElement> BodyFirst = [ AuthorElement.Body, AuthorElement.Root ];

    /// <summary>The paragraph, then the elements it inherits from: where the inherited paragraph settings come from.</summary>
    private static readonly ImmutableArray<AuthorElement> ParagraphFirst = [ AuthorElement.Paragraph, AuthorElement.Body, AuthorElement.Root ];

    /// <summary>The paragraph alone, for a property CSS does not inherit.</summary>
    private static readonly ImmutableArray<AuthorElement> ParagraphOnly = [ AuthorElement.Paragraph ];

    /// <summary>The settings style rules state, each with how a value converts, the properties that state it and the elements it is looked up on, nearest first.</summary>
    private static readonly ImmutableArray<TextSetting> TextSettings =
    [
        new( "font", FirstFamily, [ CssProperties.FontFamily ], BodyFirst ),
        new( "size", Length, [ CssProperties.FontSize ], BodyFirst ),
        new( "leading", static ( _, value ) => UnitlessNumber( value ), [ CssProperties.LineHeight ], ParagraphFirst ),
        new( "align", Choice, [ CssProperties.TextAlign ], ParagraphFirst ),
        new( "indent", Length, [ CssProperties.TextIndent ], ParagraphFirst ),
        new( "spaceBefore", static ( _, value ) => EmLength( value ), [ CssProperties.MarginTop ], ParagraphOnly ),
        new( "spaceAfter", static ( _, value ) => EmLength( value ), [ CssProperties.MarginBottom ], ParagraphOnly ),
        new( "hyphenation", static ( _, value ) => Hyphenation( value ), [ CssProperties.Hyphens, CssProperties.EpubHyphens, CssProperties.WebkitHyphens ], ParagraphFirst ),
        new( "widows", static ( _, value ) => WholeNumber( value ), [ CssProperties.Widows ], ParagraphFirst ),
        new( "orphans", static ( _, value ) => WholeNumber( value ), [ CssProperties.Orphans ], ParagraphFirst ),
        new( "columns", static ( _, value ) => ColumnCount( value ), [ CssProperties.ColumnCount, CssProperties.Columns ], BodyFirst ),
        new( "columnGap", Length, [ CssProperties.ColumnGap ], BodyFirst )
    ];

    private PrintAuthorStyle( ImmutableDictionary<string, AuthorPrintValue> values, int tooLargeStylesheets, ImmutableArray<string> stylesheets, ImmutableArray<string> styleAttributes )
    {
        Values = values;
        TooLargeStylesheets = tooLargeStylesheets;
        Stylesheets = stylesheets;
        StyleAttributes = styleAttributes;
    }

    /// <summary>A book whose CSS states nothing for print: every setting inherits from the device and the default.</summary>
    public static PrintAuthorStyle None { get; } = new( ImmutableDictionary.Create<string, AuthorPrintValue>( StringComparer.Ordinal ), 0, [], [] );

    /// <summary>
    /// Issue #587 (effective computed preview): the stylesheets read, in the order they apply, without those too large to
    /// read, so that the inspector can count what the profile's style policy does to them as the print does.
    /// </summary>
    public ImmutableArray<string> Stylesheets { get; }

    /// <summary>
    /// Issue #587 (review of the <c>sourceCss</c> default): the style attributes of the text of the book's documents in reading
    /// order, as written; empty where only stylesheets were read.
    /// </summary>
    public ImmutableArray<string> StyleAttributes { get; }

    /// <summary>How many stylesheets took no part because they are longer than <see cref="MaximumStylesheetLength"/>.</summary>
    public int TooLargeStylesheets { get; }

    /// <summary>The settings the book can state here, by key; the registry marks each as one the document can supply.</summary>
    public static ImmutableArray<string> SettingKeys { get; } = [ PaperKey, OrientationKey, .. TextSettings.Select( setting => setting.Key ), PrintMargins.BindingKey ];

    /// <summary>The values the book states, by setting key; each is one its setting accepts.</summary>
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
        var tooLarge = 0;
        var read = ImmutableArray.CreateBuilder<string>();
        foreach ( var stylesheet in stylesheets )
        {
            cancellationToken.ThrowIfCancellationRequested();
            if ( stylesheet.Length > MaximumStylesheetLength )
            {
                tooLarge ++;
                continue;
            }

            declarations.Add( parser.ParseStyleSheet( stylesheet ).Rules );
            read.Add( stylesheet );
        }

        var values = ImmutableDictionary.CreateBuilder<string, AuthorPrintValue>( StringComparer.Ordinal );
        if ( Winner( declarations.Page.Where( declaration => SizeOf( declaration ) is not null ) ) is { } size && SizeOf( size ) is { } page )
        {
            State( values, PaperKey, page.Paper, PrintAuthorSource.PageRule );
            State( values, OrientationKey, page.Orientation, PrintAuthorSource.PageRule );
        }

        foreach ( var setting in TextSettings )
        {
            if ( TextValue( setting, declarations ) is var ( value, element ) )
            {
                State( values, setting.Key, value, element == AuthorElement.Paragraph ? PrintAuthorSource.ParagraphRule : PrintAuthorSource.StyleRule );
            }
        }

        return new( values.ToImmutable(), tooLarge, read.ToImmutable(), [] );
    }

    /// <summary>
    /// Reads the CSS a print of the book uses: for each document in reading order, its linked local stylesheets and its own
    /// style elements in the order they come, each stylesheet once, where it is first linked. A remote stylesheet, one
    /// whose bytes do not decode and the styles this application adds for display take no part. The page progression of its
    /// package states the binding edge (#618). The book is only read.
    /// </summary>
    public static PrintAuthorStyle Read( Book book, CancellationToken cancellationToken = default )
    {
        ArgumentNullException.ThrowIfNull( book );
        var read = Read( StylesheetsOf( book, cancellationToken ), cancellationToken );
        var values = PrintMargins.BindingOf( TextDirection.PagesProgressRightToLeft( book ) ) is { } binding
            ? read.Values.SetItem( PrintMargins.BindingKey, new( binding, PrintAuthorSource.PageProgression ) )
            : read.Values;
        return new( values, read.TooLargeStylesheets, read.Stylesheets, [ .. StyleAttributesOf( book, cancellationToken ) ] );
    }

    /// <summary>The elements of the text that have a style attribute. A drawing and what it holds are not text: it has its colours and the sizes of its own coordinates from there.</summary>
    public static IEnumerable<IElement> StyledText( IDocument document )
    {
        ArgumentNullException.ThrowIfNull( document );
        return document.QuerySelectorAll( "[" + MarkupAttributes.Style + "]" ).Where( element => !IsInDrawing( element ) );
    }

    /// <summary>Whether an element is a drawing in the text or a part of one.</summary>
    public static bool IsInDrawing( IElement element )
    {
        ArgumentNullException.ThrowIfNull( element );
        return element.Ancestors<IElement>().Prepend( element ).Any( part => part.LocalName == HtmlTags.Svg );
    }

    /// <summary>The style attributes of the text of the book's documents in reading order, as written.</summary>
    private static IEnumerable<string> StyleAttributesOf( Book book, CancellationToken cancellationToken )
    {
        foreach ( var document in book.Documents )
        {
            foreach ( var element in StyledText( document.Dom ) )
            {
                cancellationToken.ThrowIfCancellationRequested();
                yield return element.GetAttribute( MarkupAttributes.Style )!;
            }
        }
    }

    private static IEnumerable<string> StylesheetsOf( Book book, CancellationToken cancellationToken )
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

                var path = Book.FindPath( document.Path, element.GetAttribute( MarkupAttributes.Href ) );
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
    /// What the winning declaration of the nearest element of the setting's chain states, and that element; an element
    /// with no declaration or with <c>inherit</c> passes the decision to the next. A winning declaration that does not
    /// convert states nothing; null when no element of the chain declares the setting.
    /// </summary>
    private static ( PrintSettingValue? Value, AuthorElement Element )? TextValue( TextSetting setting, AuthorDeclarations declarations )
    {
        foreach ( var element in setting.Chain )
        {
            var winner = Winner( declarations.For( element ).Where( setting.IsStatedBy ) );
            if ( winner is null || winner.Value.Equals( CssVocabulary.Inherit, StringComparison.OrdinalIgnoreCase ) )
                continue;
            return ( setting.Convert( PrintSettingRegistry.Find( setting.Key )!, winner.Value.Trim() ), element );
        }

        return null;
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

    /// <summary>A length in <c>em</c>, or a bare zero: the factor of the paragraph's font size that a spacing setting holds.</summary>
    private static PrintSettingValue? EmLength( string value )
    {
        if ( value == "0" )
            return PrintSettingValue.Of( 0m );
        if ( !value.EndsWith( EmUnit, StringComparison.OrdinalIgnoreCase ) || value.EndsWith( RootEmUnit, StringComparison.OrdinalIgnoreCase ) )
            return null;
        return decimal.TryParse( value[ .. ^ EmUnit.Length ], NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var factor )
            ? PrintSettingValue.Of( factor )
            : null;
    }

    private static PrintSettingValue? WholeNumber( string value ) =>
        int.TryParse( value, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var count ) ? PrintSettingValue.Of( count ) : null;

    /// <summary>
    /// Issue #588 (columns): the count of <c>column-count</c>, or the one count of the <c>columns</c> shorthand, which may
    /// stand beside a width in either order; a width alone or <c>auto</c> states no count.
    /// </summary>
    private static PrintSettingValue? ColumnCount( string value ) =>
        value.Split( ( char[]? ) null, StringSplitOptions.RemoveEmptyEntries ).Select( WholeNumber ).OfType<PrintSettingValue>().ToArray() is [ var count ] ? count : null;

    /// <summary>Automatic hyphenation for <c>auto</c>; none for <c>none</c> and for <c>manual</c>, which breaks only where the text marks it.</summary>
    private static PrintSettingValue? Hyphenation( string value ) =>
        Keyword( CssHyphens.Keywords, value ) is { } keyword ? PrintSettingValue.Of( keyword == CssHyphens.Auto ) : null;

    /// <summary>The keyword of the list a CSS value names in any letter case, in the list's spelling.</summary>
    private static string? Keyword( ImmutableArray<string> keywords, string? value ) =>
        keywords.FirstOrDefault( keyword => keyword.Equals( value, StringComparison.OrdinalIgnoreCase ) );

    /// <summary>The paper and orientation a page size states; either may be missing.</summary>
    private readonly record struct PageSize( PrintSettingValue? Paper, PrintSettingValue? Orientation );

    /// <summary>The elements whose style rules state print settings.</summary>
    private enum AuthorElement
    {
        Paragraph, Body, Root
    }

    /// <summary>A setting style rules state, how a CSS value converts to it, the properties that state it and the elements it is looked up on, nearest first.</summary>
    private sealed record TextSetting( string Key, Func<PrintSettingDefinition, string, PrintSettingValue?> Convert, ImmutableArray<string> Properties, ImmutableArray<AuthorElement> Chain )
    {
        public bool IsStatedBy( AuthorDeclaration declaration ) => Properties.Contains( declaration.Property, StringComparer.OrdinalIgnoreCase );
    }

    /// <summary>One declaration of a rule a print uses, with what the cascade compares.</summary>
    private sealed record AuthorDeclaration( string Property, string Value, bool Important, Priority Specificity, int Order );

    /// <summary>
    /// The declarations of the rules a print uses, in the order they come, for the root element, the body, the paragraph and every page.
    /// It owns the running order, so that the declarations of later rules and later sheets compare as later.
    /// </summary>
    private sealed class AuthorDeclarations( CancellationToken cancellationToken )
    {
        private int _order;

        private List<AuthorDeclaration> Root { get; } = [];

        private List<AuthorDeclaration> Body { get; } = [];

        private List<AuthorDeclaration> Paragraph { get; } = [];

        public List<AuthorDeclaration> Page { get; } = [];

        public List<AuthorDeclaration> For( AuthorElement element ) => element switch
        {
            AuthorElement.Paragraph => Paragraph,
            AuthorElement.Body => Body,
            _ => Root
        };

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

        /// <summary>The root element, the body or the paragraph for each selector of the list that names exactly one of them, and all three for one that names every element, with that selector's specificity.</summary>
        private IEnumerable<( List<AuthorDeclaration> Into, Priority Specificity )> Targets( ISelector selector )
        {
            var list = selector is IMultiSelector and IEnumerable<ISelector> items ? items : [ selector ];
            foreach ( var item in list )
            {
                var text = item.Text.Trim();
                var every = text == EveryElement;
                if ( every || text.Equals( HtmlTags.Body, StringComparison.OrdinalIgnoreCase ) )
                {
                    yield return ( Body, item.Specificity );
                }

                if ( every || text.Equals( HtmlTags.Paragraph, StringComparison.OrdinalIgnoreCase ) )
                {
                    yield return ( Paragraph, item.Specificity );
                }

                if ( every || text.Equals( HtmlTags.Html, StringComparison.OrdinalIgnoreCase ) || text.Equals( CssRules.RootPseudoClass, StringComparison.OrdinalIgnoreCase ) )
                {
                    yield return ( Root, item.Specificity );
                }
            }
        }
    }
}
