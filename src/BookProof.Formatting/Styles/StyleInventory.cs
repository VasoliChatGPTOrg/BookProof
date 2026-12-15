using System.Runtime.CompilerServices;
using System.Text;
using System.Text.RegularExpressions;
using AngleSharp.Css.Dom;
using AngleSharp.Css.Parser;
using AngleSharp.Dom;

namespace Vipl.BookProof.Formatting;

/// <summary>Where a class of the book comes from.</summary>
public enum StyleClassOrigin
{
    /// <summary>A style the user named in this application; its rule stands in the stylesheet the style catalog keeps.</summary>
    Named,

    /// <summary>A class this application wrote for direct formatting.</summary>
    Generated,

    /// <summary>A class the book's own stylesheets define.</summary>
    Author,

    /// <summary>A class elements carry although no stylesheet of the book defines it.</summary>
    Undefined
}

/// <summary>A declaration of a rule as the cascade reads it: a shorthand is stated by its longhand properties.</summary>
public sealed record StyleClassDeclaration( string Property, string Value, bool Important );

/// <summary>
/// One rule that names a class: its whole selector, the stylesheet or document it stands in, the offset and one-based
/// line of the selector there, the condition of the group it stands in (a media query, for instance) and its declarations.
/// </summary>
public sealed record StyleClassRule( string Selector, string Resource, int Offset, int Line, string? Condition, ImmutableArray<StyleClassDeclaration> Declarations );

/// <summary>
/// A class of the book: where it comes from, the style the catalog offers for it (the catalog also reads the author's
/// class rules as styles), every rule that names it in cascade order, how many elements carry it and in which documents.
/// </summary>
public sealed record StyleClassEntry( string ClassName, StyleClassOrigin Origin, NamedStyle? Style, ImmutableArray<StyleClassRule> Rules, int Uses, ImmutableArray<string> Documents );

/// <summary>What a class does where it is used: the first element that carries it and the cascade of that element.</summary>
public sealed record StyleClassEffect( StyleUse Use, ImmutableArray<CssPropertyInspection> Properties );

/// <summary>
/// The classes of a book as its own CSS and documents state them (#466): the named styles, the generated classes of
/// direct formatting, the classes the author's stylesheets define and the classes that are used without a definition.
/// It reads the book's stylesheets, the style elements of its documents and the documents themselves, never a print
/// profile or anything this application adds for display, and it changes nothing.
/// </summary>
public static partial class StyleInventory
{
    /// <summary>A class in a selector: a dot, then an identifier; a backslash escape keeps its character.</summary>
    [ GeneratedRegex( @"\.(-?(?:[_a-zA-Z\u0080-\uFFFF]|\\.)(?:[-_a-zA-Z0-9\u0080-\uFFFF]|\\.)*)" ) ]
    private static partial Regex ClassInSelector();

    /// <summary>Quoted text and attribute tests of a selector, which may hold dots that name no class.</summary>
    [ GeneratedRegex( """\[[^\]]*\]|"[^"]*"|'[^']*'""" ) ]
    private static partial Regex NotClassText();

    /// <summary>
    /// Every class of the book in the order named styles, generated, author and undefined, each group by class name. The
    /// source of a document or stylesheet comes from <paramref name="sourceOf"/> when given, so rules, uses and embedded
    /// styles follow a valid draft and a rule's place is its place in that draft (#599).
    /// </summary>
    public static ImmutableArray<StyleClassEntry> Read( Book book, Func<string, string?>? sourceOf = null, CancellationToken cancellationToken = default )
    {
        ArgumentNullException.ThrowIfNull( book );
        var rules = new Dictionary<string, List<StyleClassRule>>( StringComparer.Ordinal );
        var parser = new CssParser();

        foreach ( var path in book.StylesheetPaths.Order( StringComparer.Ordinal ) )
        {
            cancellationToken.ThrowIfCancellationRequested();
            if ( book.Resources.TryGetValue( path, out var bytes ) && ( sourceOf?.Invoke( path ) ?? Decoded( bytes ) ) is { } css )
            {
                Collect( path, css, 0, 0 );
            }
        }

        var uses = new Dictionary<string, ( int Count, List<string> Documents )>( StringComparer.Ordinal );
        foreach ( var document in book.AllDocuments )
        {
            cancellationToken.ThrowIfCancellationRequested();
            var source = sourceOf?.Invoke( document.Path ) ?? book.GetDocumentSource( document.Path );
            using var model = new DesignDocument( source, book, document.Path );
            foreach ( var style in model.Document.QuerySelectorAll( HtmlTags.Style ).Where( style => !style.HasAttribute( MarkupAttributes.DataBookproofInjected ) ) )
            {
                var start = model.CurrentSourceOffset( style ) is { } offset ? source.IndexOf( '>', offset ) + 1 : 0;
                Collect( document.Path, style.TextContent, start, source[ .. start ].Count( character => character == '\n' ) );
            }

            foreach ( var name in model.Document.QuerySelectorAll( "[class]" ).SelectMany( element => element.ClassList ) )
            {
                var use = uses.TryGetValue( name, out var known ) ? known : ( 0, [] );
                if ( use.Documents.Count == 0 || use.Documents[ ^ 1 ] != document.Path )
                {
                    use.Documents.Add( document.Path );
                }

                uses[ name ] = ( use.Count + 1, use.Documents );
            }
        }

        var catalog = BookStyles.Catalog( book ).ToLookup( style => style.ClassName, StringComparer.Ordinal );
        return
        [
            .. rules.Keys.Union( uses.Keys, StringComparer.Ordinal )
                .Select( name =>
                {
                    var defined = rules.TryGetValue( name, out var named ) ? named : [];
                    var style = catalog[ name ].FirstOrDefault();
                    var origin = style is not null && BookStyles.IsUserStyle( style ) && defined.Count > 0 ? StyleClassOrigin.Named
                        : DirectFormatting.OwnsClass( name ) ? StyleClassOrigin.Generated
                        : defined.Count > 0 ? StyleClassOrigin.Author
                        : StyleClassOrigin.Undefined;
                    var used = uses.TryGetValue( name, out var use ) ? use : ( 0, [] );
                    return new StyleClassEntry( name, origin, style, [ .. defined ], used.Count, [ .. used.Documents ] );
                } )
                .OrderBy( entry => entry.Origin )
                .ThenBy( entry => entry.ClassName, StringComparer.Ordinal )
        ];

        void Collect( string resource, string css, int offset, int lines )
        {
            foreach ( var rule in Rules( parser.ParseStyleSheet( css ), css, resource, offset, lines ) )
            {
                foreach ( var name in ClassNames( rule.Selector ) )
                {
                    if ( !rules.TryGetValue( name, out var named ) )
                    {
                        rules[ name ] = named = [];
                    }

                    named.Add( rule );
                }
            }
        }
    }

    /// <summary>
    /// What the class does at its first use in reading order: that element and each of its properties with the computed
    /// value, the declaration that wins, the ones it overrides and the ancestor an inherited value comes from. Null when
    /// no element carries the class.
    /// </summary>
    public static StyleClassEffect? Effect( Book book, string className, Func<string, string?>? sourceOf = null, CancellationToken cancellationToken = default )
    {
        ArgumentNullException.ThrowIfNull( book );
        foreach ( var document in book.AllDocuments )
        {
            cancellationToken.ThrowIfCancellationRequested();
            using var model = new DesignDocument( sourceOf?.Invoke( document.Path ) ?? book.GetDocumentSource( document.Path ), book, document.Path );
            if ( model.Document.QuerySelectorAll( "[class]" ).FirstOrDefault( candidate => candidate.ClassList.Contains( className ) ) is not { } element )
                continue;
            var blocks = model.Blocks.ToList();
            var block = element.Ancestors<IElement>().Prepend( element ).Select( candidate => blocks.IndexOf( candidate ) ).FirstOrDefault( index => index >= 0, - 1 );
            return new( new( document.Path, block, element.LocalName, StyleUsage.Excerpt( element ), model.CurrentSourceOffset( element ) ),
                CssInspection.Inspect( model, element, document.Path ) );
        }

        return null;
    }

    /// <summary>The class names a selector tests, each once, in the order they appear.</summary>
    public static ImmutableArray<string> ClassNames( string selector ) =>
    [
        .. ClassInSelector().Matches( NotClassText().Replace( selector, " " ) )
            .Select( match => Regex.Unescape( match.Groups[ 1 ].Value ) )
            .Distinct( StringComparer.Ordinal )
    ];

    /// <summary>
    /// The style rules of a stylesheet in the order they are written, each at the place of its own selector, also inside
    /// conditional groups (#599). A rule inside groups states their conditions, outermost first. A rule is found by its
    /// first selector followed by a comma or its block, after the rule before it; one that cannot be found keeps the
    /// place the search had reached.
    /// </summary>
    private static IEnumerable<StyleClassRule> Rules( ICssStyleSheet sheet, string css, string resource, int offset, int lines )
    {
        // The place the search has reached, which nested groups move on for the rules after them.
        var cursor = new StrongBox<int>( 0 );
        return Within( sheet.Rules, null );

        IEnumerable<StyleClassRule> Within( IEnumerable<ICssRule> rules, string? condition )
        {
            foreach ( var rule in rules )
            {
                switch ( rule )
                {
                    case ICssStyleRule style when CssRules.Parsed( style ):
                        ( var index, cursor.Value ) = CssRules.SelectorPlace( style, css, cursor.Value );
                        yield return Rule( style, resource, offset + index, lines + CssRules.LineAt( css, index ), condition );
                        break;

                    case ICssGroupingRule group:
                        var own = group.CssText.Split( '{' )[ 0 ].Trim();
                        var opened = css.IndexOf( own, cursor.Value, StringComparison.Ordinal );
                        cursor.Value = opened < 0 ? cursor.Value : opened + own.Length;
                        foreach ( var nested in Within( group.Rules, condition is null ? own : condition + " " + own ) )
                        {
                            yield return nested;
                        }

                        break;
                }
            }
        }
    }

    private static StyleClassRule Rule( ICssStyleRule rule, string resource, int offset, int line, string? condition ) =>
        new( rule.SelectorText, resource, offset, line, condition, [ .. rule.Style.Select( property => new StyleClassDeclaration( property.Name, property.Value, property.IsImportant ) ) ] );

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
}
