using System.Runtime.CompilerServices;
using System.Text;
using System.Text.RegularExpressions;
using AngleSharp.Css.Dom;
using AngleSharp.Css.Parser;
using AngleSharp.Dom;

namespace Vipl.BookProof.Formatting;

/// <summary>Where a class of the book comes from, in the order the inventory lists the classes.</summary>
public enum StyleClassOrigin
{
    /// <summary>A style the user named in this application; its rule stands in the stylesheet the style catalog keeps.</summary>
    Named,

    /// <summary>A default style of the application, such as body text or a heading, whose rule stands in that stylesheet too.</summary>
    BuiltIn,

    /// <summary>A class the book's own stylesheets define.</summary>
    Author,

    /// <summary>A class this application wrote for direct formatting.</summary>
    Generated,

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
/// class rules as styles), every rule that names it by stylesheet and place and then by document, how many elements carry
/// it and in which documents.
/// </summary>
public sealed record StyleClassEntry( string ClassName, StyleClassOrigin Origin, NamedStyle? Style, ImmutableArray<StyleClassRule> Rules, int Uses, ImmutableArray<string> Documents );

/// <summary>What a class does where it is used: the first element that carries it and the cascade of that element.</summary>
public sealed record StyleClassEffect( StyleUse Use, ImmutableArray<CssPropertyInspection> Properties );

/// <summary>
/// The classes of a book as its own CSS and documents state them (#466): the styles the user named, the built-in styles, the
/// classes the author's stylesheets define, the generated classes of direct formatting and the classes that are used without
/// a definition. It reads the book's stylesheets, the style elements of its documents and the documents themselves, each with
/// its valid draft (#599), never a print profile or anything this application adds for display, and it changes nothing.
/// </summary>
public sealed partial class StyleInventory
{
    private const string WithClass = "[class]";

    /// <summary>A class in a selector: a dot, then an identifier; a backslash escape keeps its character.</summary>
    [ GeneratedRegex( @"\.(-?(?:[_a-zA-Z\u0080-\uFFFF]|\\.)(?:[-_a-zA-Z0-9\u0080-\uFFFF]|\\.)*)" ) ]
    private static partial Regex ClassInSelector();

    /// <summary>Quoted text and attribute tests of a selector, which may hold dots that name no class.</summary>
    [ GeneratedRegex( """\[[^\]]*\]|"[^"]*"|'[^']*'""" ) ]
    private static partial Regex NotClassText();

    /// <summary>What one stylesheet or document says: its rules under each class they name, and how many elements carry each class.</summary>
    private sealed record SourceClasses( string Source, ImmutableArray<( string ClassName, StyleClassRule Rule )> Rules, ImmutableArray<KeyValuePair<string, int>> Uses );

    private readonly ImmutableDictionary<string, SourceClasses> _read;

    private StyleInventory( StyleSources sources, ImmutableDictionary<string, SourceClasses> read, ImmutableArray<StyleClassEntry> classes )
    {
        Sources = sources;
        _read = read;
        Classes = classes;
    }

    /// <summary>What the classes were read from; a place of a class opens through it.</summary>
    public StyleSources Sources { get; }

    /// <summary>Every class of the book by origin, and by class name within one origin.</summary>
    public ImmutableArray<StyleClassEntry> Classes { get; }

    /// <summary>
    /// Reads the classes of a book. A stylesheet or document that still holds the text <paramref name="previous"/> read is
    /// not parsed again, so the inventory can follow a draft of a large book.
    /// </summary>
    public static StyleInventory Read( StyleSources sources, StyleInventory? previous = null, CancellationToken cancellationToken = default )
    {
        ArgumentNullException.ThrowIfNull( sources );
        ( string Path, SourceClasses Classes )[] read =
        [
            .. Stylesheets(),
            .. sources.Input.Documents.Select( document => ( document.Path, Known( document.Path, document.Source ) ?? Document( document ) ) )
        ];
        var rules = read
            .SelectMany( source => source.Classes.Rules )
            .ToLookup( entry => entry.ClassName, entry => entry.Rule, StringComparer.Ordinal );
        var uses = read
            .SelectMany( source => source.Classes.Uses.Select( use => ( ClassName: use.Key, Count: use.Value, source.Path ) ) )
            .ToLookup( use => use.ClassName, StringComparer.Ordinal );
        var styles = sources.Catalog.ToLookup( style => style.ClassName, StringComparer.Ordinal );
        return new( sources,
            read.ToImmutableDictionary( source => source.Path, source => source.Classes, StringComparer.Ordinal ),
            [
                .. rules.Select( rule => rule.Key )
                    .Union( uses.Select( use => use.Key ), StringComparer.Ordinal )
                    .Select( Entry )
                    .OrderBy( entry => entry.Origin )
                    .ThenBy( entry => entry.ClassName, StringComparer.Ordinal )
            ] );

        IEnumerable<( string Path, SourceClasses Classes )> Stylesheets()
        {
            var resources = sources.Input.Resources;
            foreach ( var path in resources.Keys.Where( path => path.EndsWith( EpubFormat.CssExtension, StringComparison.OrdinalIgnoreCase ) ).Order( StringComparer.Ordinal ) )
            {
                if ( Decoded( resources[ path ] ) is { } css )
                {
                    yield return ( path, Known( path, css ) ?? new( css, [ .. Named( RulesOf( css, path, 0, 0 ) ) ], [] ) );
                }
            }
        }

        SourceClasses? Known( string path, string source )
        {
            cancellationToken.ThrowIfCancellationRequested();
            return previous?._read.GetValueOrDefault( path ) is { } known && known.Source == source ? known : null;
        }

        StyleClassEntry Entry( string name )
        {
            var style = styles[ name ].FirstOrDefault();
            ImmutableArray<StyleClassRule> defined = [ .. rules[ name ] ];
            return new( name,
                Origin( name, style, !defined.IsEmpty ),
                style,
                defined,
                uses[ name ].Sum( use => use.Count ),
                [ .. uses[ name ].Select( use => use.Path ) ] );
        }
    }

    /// <summary>The style elements of a document and the classes its elements carry.</summary>
    private static SourceClasses Document( NavigationDocument document )
    {
        var source = document.Source;
        using var model = new DesignDocument( source );
        List<( string ClassName, StyleClassRule Rule )> rules = [];
        foreach ( var style in model.Document.QuerySelectorAll( HtmlTags.Style ) )
        {
            var start = model.CurrentSourceOffset( style ) is { } offset ? source.IndexOf( '>', offset ) + 1 : 0;
            rules.AddRange( Named( RulesOf( style.TextContent, document.Path, start, source.AsSpan( 0, start ).Count( '\n' ) ) ) );
        }

        return new( source,
            [ .. rules ],
            [ .. model.Document.QuerySelectorAll( WithClass ).SelectMany( element => element.ClassList ).CountBy( name => name, StringComparer.Ordinal ) ] );
    }

    private static IEnumerable<( string ClassName, StyleClassRule Rule )> Named( IEnumerable<StyleClassRule> rules ) =>
        rules.SelectMany( rule => ClassNames( rule.Selector ).Select( name => ( name, rule ) ) );

    private static StyleClassOrigin Origin( string className, NamedStyle? style, bool defined )
    {
        if ( DirectFormatting.OwnsClass( className ) || CharacterStyles.OwnsClass( className ) )
            return StyleClassOrigin.Generated;
        if ( !defined )
            return StyleClassOrigin.Undefined;
        if ( style is null || BookStyles.IsBookClassStyle( style ) )
            return StyleClassOrigin.Author;
        return BookStyles.IsUserStyle( style ) ? StyleClassOrigin.Named : StyleClassOrigin.BuiltIn;
    }

    /// <summary>
    /// What a class of this inventory does at its first use in reading order: that element and each of its properties with
    /// the computed value, the declaration that wins, the ones it overrides and the ancestor an inherited value comes from.
    /// The cascade is that of the sources read, valid stylesheet drafts included. A container is used at its first paragraph.
    /// Null when no element carries the class.
    /// </summary>
    public StyleClassEffect? Effect( StyleClassEntry entry )
    {
        ArgumentNullException.ThrowIfNull( entry );
        if ( entry.Documents is not [ var path, .. ] )
            return null;
        using var model = DesignDocument.WithResources( _read[ path ].Source, path, Sources.Input.Resources );
        var element = model.Document.QuerySelectorAll( WithClass ).First( candidate => candidate.ClassList.Contains( entry.ClassName ) );
        var blocks = model.Blocks.ToList();
        var block = element.Ancestors<IElement>()
            .Prepend( element )
            .Select( candidate => blocks.IndexOf( candidate ) )
            .FirstOrDefault( index => index >= 0, blocks.FindIndex( element.Contains ) );
        return new( new( path, block, element.LocalName, StyleUsage.Excerpt( element ), model.CurrentSourceOffset( element ) ),
            CssInspection.Inspect( model, element, path ) );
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
    private static IEnumerable<StyleClassRule> RulesOf( string css, string resource, int offset, int lines )
    {
        // The place the search has reached, which nested groups move on for the rules after them.
        var cursor = new StrongBox<int>( 0 );
        return Within( new CssParser().ParseStyleSheet( css ).Rules, null );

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
