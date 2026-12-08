using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using AngleSharp.Dom;
using AngleSharp.Css.Dom;
using AngleSharp.Css.Parser;

namespace Vipl.BookProof.Core;

public sealed record NamedStyle( string Id, string Name, string? Tag, string ClassName, Dictionary<string, string> Properties )
{
    /// <summary>The interface name, which list and choice controls show.</summary>
    public override string ToString() => BookStyles.DisplayName( this );

    [ JsonIgnore ] public string Selector => ( Tag ?? "" ) + "." + CssIdentifier( ClassName );

    [ JsonIgnore ] public string Css => Rule( Selector );

    internal string Rule( string selector ) => CssRules.SerializeRule( selector, Properties );

    public static string CssIdentifier( string value )
    {
        var output = new StringBuilder();
        var index = 0;
        foreach ( var rune in value.EnumerateRunes() )
        {
            if ( rune.Value >= 128 || rune.Value is >= 'a' and <= 'z' or >= 'A' and <= 'Z' or '_' || index > 0 && rune.Value is >= '0' and <= '9' or '-' )
            {
                output.Append( rune );
            }
            else
            {
                output.Append( '\\' ).Append( rune.Value.ToString( "x", CultureInfo.InvariantCulture ) ).Append( ' ' );
            }

            index ++;
        }
        return output.ToString();
    }
}

/// <summary>Owned user styles that nothing in the book references, and the resources whose references are uncertain.</summary>
public sealed record UnusedStyles( ImmutableArray<NamedStyle> Styles, ImmutableArray<string> UncertainResources );

/// <summary>Named styles have one reusable class and one rule in a registered EPUB stylesheet.</summary>
public static partial class BookStyles
{
    [ GeneratedRegex( @"^-?(?:\d+(?:\.\d+)?|\.\d+)(?:em|rem|pt|px|%)$", RegexOptions.CultureInvariant ) ]
    private static partial Regex CssLength();

    [ GeneratedRegex( "^(?:[\\p{L}_][\\p{L}\\p{N}_ -]*|'[\\p{L}\\p{N}_ -]+'|\"[\\p{L}\\p{N}_ -]+\")(?:\\s*,\\s*(?:[\\p{L}_][\\p{L}\\p{N}_ -]*|'[\\p{L}\\p{N}_ -]+'|\"[\\p{L}\\p{N}_ -]+\"))*$" ) ]
    private static partial Regex FontFamilyList();

    [ GeneratedRegex( "^[1-9]00$" ) ]
    private static partial Regex NumericFontWeight();

    [ GeneratedRegex( "^#(?:[0-9a-fA-F]{3}|[0-9a-fA-F]{6}|[0-9a-fA-F]{8})$" ) ]
    private static partial Regex HexColor();

    public const string BodyId = "body";
    public const string QuoteId = "quote";
    private const string SubtitleId = "subtitle";
    private const string HeadingIdPrefix = "heading-";
    private const string ClassStyleIdPrefix = "class:";
    private const string UserStyleIdPrefix = "user-";
    private const string ManagedClassPrefix = "bp-";
    private const int MaximumIdentifierLength = 150;
    public const int MaximumNameLength = 100;
    private const string ManagedStylesheetStem = "Styles/bookproof";
    /// <summary>Identity of the transient style used only to validate one imported declaration.</summary>
    private const string ImportProbeId = "import";
    private const string Header = "/* BookProof named styles v2\n";
    private const string LegacyHeader = "/* BookProof named styles v1\n";

    public static IReadOnlyList<NamedStyle> Defaults { get; } = CreateDefaults();

    /// <summary>
    /// The interface name of a style. Default styles keep invariant names in the book, so a saved stylesheet never
    /// depends on the interface language; a default style that still has its invariant name shows it translated.
    /// </summary>
    public static string DisplayName( NamedStyle style ) =>
        Defaults.FirstOrDefault( entry => entry.Id == style.Id ) is { } template && template.Name == style.Name ? DefaultName( style.Id, CultureInfo.CurrentUICulture ) : style.Name;

    public static string HeadingId( int level ) => HeadingIdPrefix + level.ToString( CultureInfo.InvariantCulture );

    /// <summary>Returns the first default style declared for the tag; body text precedes the subtitle for paragraphs.</summary>
    public static string DefaultIdFor( string tag ) => Defaults.FirstOrDefault( style => style.Tag == tag )?.Id ?? BodyId;

    /// <summary>Copies a template into a new managed style whose class Apply removes when another style replaces it.</summary>
    public static NamedStyle CreateUserStyle( NamedStyle template, string name )
    {
        var id = UserStyleIdPrefix + Guid.NewGuid().ToString( "N" );
        return Copy( template ) with
        {
            Id = id,
            Name = name,
            ClassName = ManagedClassPrefix + id,
            Tag = template.Tag ?? HtmlTags.Paragraph
        };
    }

    public static IReadOnlyList<NamedStyle> Catalog( Book book )
    {
        var managed = ReadCatalog( book ).Where( style => !CharacterStyles.Owns( style ) ).ToList();
        var directClasses = DirectStylesheet.ClassNames( book );
        var result = Defaults.Select( s => managed.FirstOrDefault( m => m.Id == s.Id ) ?? Copy( s ) ).ToList();
        result.AddRange( managed.Where( s => result.All( r => r.Id != s.Id ) ) );
        var classes = book.AllDocuments
            .SelectMany( document => DesignDocument.GetBlocks( document.Dom ) )
            .SelectMany( element => element.ClassList.Select( token => ( Token: token, Tag: element.LocalName ) ) )
            .GroupBy( entry => entry.Token, StringComparer.Ordinal )
            .OrderBy( group => group.Key, StringComparer.Ordinal );
        var rules = ReadSimpleRules( book );
        foreach ( var group in classes )
        {
            var token = group.Key;
            if ( directClasses.Contains( token ) || result.Any( s => s.ClassName == token ) )
                continue;
            var tags = group.Select( x => x.Tag ).Distinct( StringComparer.Ordinal ).ToArray();
            var tag = tags.Length == 1 && HtmlGrammar.StyleBlocks.Contains( tags[ 0 ] ) ? tags[ 0 ] : null;
            var style = new NamedStyle( ClassStyleIdPrefix + token, token, tag, token, [] );
            foreach ( var selector in new[] { "." + NamedStyle.CssIdentifier( token ), style.Selector }.Distinct() )
            {
                if ( !rules.TryGetValue( selector, out var properties ) )
                    continue;
                foreach ( var pair in properties )
                {
                    style.Properties[ pair.Key ] = pair.Value;
                }
            }

            result.Add( style );
        }
        return result;
    }

    private static Dictionary<string, Dictionary<string, string>> ReadSimpleRules( Book book )
    {
        var result = new Dictionary<string, Dictionary<string, string>>( StringComparer.Ordinal );
        var parser = new CssParser();
        foreach ( var css in book.AllDocuments.SelectMany( d => d.Dom.QuerySelectorAll( HtmlTags.Style ) ).Select( s => s.TextContent ).Distinct( StringComparer.Ordinal ) )
        {
            foreach ( var rule in parser.ParseStyleSheet( css ).Rules.OfType<ICssStyleRule>() )
            {
                foreach ( var selector in rule.SelectorText.Split( ',' ).Select( s => s.Trim() ) )
                {
                    if ( !result.TryGetValue( selector, out var values ) )
                    {
                        result[ selector ] = values = [];
                    }

                    foreach ( var property in rule.Style )
                    {
                        try
                        {
                            var safe = Validate( new( ImportProbeId, ImportProbeId, null, ImportProbeId, new()
                            {
                                [ property.Name ] = property.Value
                            } ) );
                            values[ property.Name ] = safe.Properties[ property.Name ];
                        }
                        catch ( InvalidDataException )
                        { /* Unsupported imported declarations remain in their original stylesheet. */
                        }
                    }
                }
            }
        }

        return result;
    }

    public static NamedStyle Copy( NamedStyle style ) => style with
    {
        Properties = new( style.Properties, StringComparer.Ordinal )
    };

    public static NamedStyle Validate( NamedStyle style )
    {
        if ( string.IsNullOrWhiteSpace( style.Id ) || style.Id.Length > MaximumIdentifierLength || string.IsNullOrWhiteSpace( style.Name ) || style.Name.Length > MaximumNameLength )
        {
            throw new InvalidDataException( ErrorText.Format( ErrorText.StyleNameAndIdLimits, MaximumNameLength ) );
        }

        if ( style.Tag is not null && !HtmlGrammar.StyleBlocks.Contains( style.Tag ) )
        {
            throw new InvalidDataException( ErrorText.UnsupportedParagraphStyleTag );
        }

        if ( string.IsNullOrWhiteSpace( style.ClassName ) || style.ClassName.Any( c => char.IsWhiteSpace( c ) || char.IsControl( c ) ) || style.ClassName.Length > MaximumIdentifierLength )
        {
            throw new InvalidDataException( ErrorText.AStyleNeedsASingleValidClassToken );
        }

        var normalized = new Dictionary<string, string>( StringComparer.Ordinal );
        foreach ( var ( property, raw ) in style.Properties )
        {
            var value = raw.Trim();
            var length = CssLength().IsMatch( value ) || value == "0";
            var positiveLength = length && !value.StartsWith( '-' );
            var valid = property switch
            {
                CssProperties.FontFamily => FontFamilyList().IsMatch( value ),
                CssProperties.FontSize => positiveLength && value != "0",
                CssProperties.FontWeight => value is "normal" or "bold" || NumericFontWeight().IsMatch( value ),
                CssProperties.FontStyle => value is "normal" or "italic" or "oblique",
                CssProperties.FontVariantCaps => value is "normal" or "small-caps",
                CssProperties.TextDecoration => value is "none" or "underline" or "line-through" or "underline line-through",
                CssProperties.TextAlign => value is "left" or "center" or "right" or "justify" or "start" or "end",
                CssProperties.Color when value == "inherit" => true,
                CssProperties.Color or CssProperties.BackgroundColor => HexColor().IsMatch( value ) || value is "transparent" or "black" or "white",
                CssProperties.LineHeight => positiveLength || value == "normal" || decimal.TryParse( value, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var number ) && number > 0,
                CssProperties.TextIndent => length,
                CssProperties.MarginTop or CssProperties.MarginBottom or CssProperties.MarginLeft or CssProperties.MarginRight => positiveLength,
                CssProperties.BreakBefore or CssProperties.BreakAfter => value is "auto" or "page" or "left" or "right" or "avoid" or "avoid-page",
                CssProperties.PageBreakBefore or CssProperties.PageBreakAfter => value is "auto" or "always" or "left" or "right" or "avoid",
                _ => false
            };
            if ( !valid )
            {
                throw new InvalidDataException( ErrorText.Format( ErrorText.UnsupportedValue, property, value ) );
            }

            normalized[ property ] = value;
        }
        return style with
        {
            Name = style.Name.Trim(),
            Properties = normalized
        };
    }

    public static string Save( Book book, NamedStyle requested )
    {
        return SaveMany( book, [ requested ] );
    }

    internal static string SaveMany( Book book, IEnumerable<NamedStyle> requested )
    {
        var replacements = requested.Select( Validate ).ToArray();
        var ids = replacements.Select( style => style.Id ).ToHashSet( StringComparer.Ordinal );
        return SaveCatalog( book, ReadManaged( book ).Styles.Where( style => !ids.Contains( style.Id ) ).Concat( replacements ) );
    }

    private static string SaveCatalog( Book book, IEnumerable<NamedStyle> requested )
    {
        var definition = PrepareCatalog( book, requested, preserveSelectors: false );
        SaveDefinition( book, definition );
        LinkEverywhere( book, definition.Path );
        return definition.Path;
    }

    /// <summary>Removes the links to the stylesheet from every XHTML head except those of <paramref name="keep"/>.</summary>
    internal static void UnlinkEverywhere( Book book, string path, IReadOnlySet<string>? keep = null )
    {
        foreach ( var document in book.AllDocuments )
        {
            if ( keep?.Contains( document.Path ) == true )
                continue;
            var href = SourceNavigation.Relative( document.Path, path );
            if ( document.Dom.Head?.QuerySelectorAll( HtmlTags.Link ).Where( link => link.GetAttribute( MarkupAttributes.Href ) == href ).ToArray() is not { Length: > 0 } links )
                continue;
            document.Edit( _ =>
            {
                foreach ( var link in links )
                {
                    link.Remove();
                }
            } );
        }
    }

    /// <summary>Links the stylesheet at the end of every XHTML head that does not link it yet, so it follows the stylesheets already there.</summary>
    internal static void LinkEverywhere( Book book, string path )
    {
        // The book palette stays the last stylesheet so a design linked later never overrides its colors.
        var palette = BookPalette.StylesheetPath( book );
        foreach ( var document in book.AllDocuments )
        {
            if ( document.Dom.Head is not { } head )
            {
                throw new InvalidDataException( ErrorText.Format( ErrorText.NeedsAnXHTMLHeadForItsStylesheetLink, document.Path ) );
            }
            if ( Book.LocalStylesheetPaths( document.Dom, document.Path ).Contains( path, StringComparer.Ordinal ) )
                continue;

            document.Edit( dom =>
            {
                var link = dom.CreateElement( HtmlTags.Link );
                link.SetAttribute( MarkupAttributes.Rel, HtmlGrammar.StylesheetRelation );
                link.SetAttribute( MarkupAttributes.Type, EpubFormat.Css );
                link.SetAttribute( MarkupAttributes.Href, SourceNavigation.Relative( document.Path, path ) );
                var paletteLink = palette is null || palette == path ? null : head.QuerySelectorAll( HtmlTags.Link )
                    .FirstOrDefault( existing => existing.GetAttribute( MarkupAttributes.Href ) == SourceNavigation.Relative( document.Path, palette ) );
                if ( paletteLink is null )
                {
                    head.AppendChild( link );
                }
                else
                {
                    head.InsertBefore( link, paletteLink );
                }
            } );
        }
    }

    internal sealed record Definition( string Path, ImmutableArray<byte> Bytes );

    internal static IReadOnlyList<NamedStyle> SavedCatalog( Book book ) => ReadManaged( book ).Styles.Select( Copy ).ToArray();

    internal static Definition PrepareDefinition( Book book, NamedStyle requested )
        => PrepareCatalog( book, SavedCatalog( book ).Where( style => style.Id != requested.Id ).Append( requested ), preserveSelectors: true );

    internal static void SaveDefinition( Book book, Definition definition )
    {
        book.Resources[ definition.Path ] = definition.Bytes;
        BookAssets.Register( book, definition.Path, EpubFormat.Css, "bookproof-styles" );
    }

    private static Definition PrepareCatalog( Book book, IEnumerable<NamedStyle> requested, bool preserveSelectors )
    {
        if ( !book.IsEpub )
        {
            throw new BookOperationRefusedException( ErrorText.NamedStylesCanOnlyChangeTheRevisionEPUB );
        }

        var managed = ReadManaged( book );
        var styles = requested.Select( Validate ).OrderBy( s => s.Id, StringComparer.Ordinal ).ToList();
        if ( styles.Select( s => s.Id ).Distinct( StringComparer.Ordinal ).Count() != styles.Count
            || styles.Select( s => s.ClassName ).Distinct( StringComparer.Ordinal ).Count() != styles.Count )
        {
            throw new InvalidDataException( ErrorText.AnotherNamedStyleAlreadyOwnsThisClass );
        }

        var path = managed.Path ?? NewPath( book );
        var legacy = preserveSelectors && managed.Path is not null && Book.Decode( book.Resources[ managed.Path ] ).StartsWith( LegacyHeader, StringComparison.Ordinal );
        return new( path, [ .. Encoding.UTF8.GetBytes( Serialize( styles, legacy ) ) ] );
    }

    /// <summary>Owned named styles and default roles, excluding imported classes and direct formatting.</summary>
    internal static IReadOnlyList<NamedStyle> OwnedCatalog( Book book )
    {
        var managed = ReadManaged( book ).Styles.Where( style => !CharacterStyles.Owns( style ) ).ToArray();
        return [ .. Defaults.Select( style => Copy( managed.FirstOrDefault( owned => owned.Id == style.Id ) ?? style ) ),
            .. managed.Where( style => Defaults.All( role => role.Id != style.Id ) ).Select( Copy ) ];
    }

    public static bool IsUserStyle( NamedStyle style ) => style.Id.StartsWith( UserStyleIdPrefix, StringComparison.Ordinal );

    /// <summary>Removes an unused owned user style. Existing consumers must be reassigned explicitly first.</summary>
    public static void Delete( Book book, string id )
    {
        var managed = ReadManaged( book ).Styles;
        var style = managed.FirstOrDefault( style => style.Id == id );
        if ( style is null || !IsUserStyle( style ) )
        {
            throw new BookOperationRefusedException( ErrorText.OnlyUnusedUserStylesCanBeDeleted );
        }
        var references = book.ClassReferences( CancellationToken.None );
        if ( !references.UncertainResources.IsEmpty )
        {
            throw new BookOperationRefusedException( ErrorText.StyleUsageCannotBeVerified );
        }
        if ( references.Counts.ContainsKey( style.ClassName ) )
        {
            throw new BookOperationRefusedException( ErrorText.StyleIsStillUsed );
        }
        SaveCatalog( book, managed.Where( entry => entry.Id != id ) );
    }

    /// <summary>
    /// Gives a named style a new display name while its identity, class and selector stay the same, so no reference in the
    /// book changes. Names must stay unique, and classes of the book's own stylesheets are renamed in their source.
    /// </summary>
    public static NamedStyle Rename( Book book, string id, string name )
    {
        var catalog = Catalog( book );
        var style = catalog.FirstOrDefault( entry => entry.Id == id ) ?? throw new BookOperationRefusedException( ErrorText.TheNamedStyleNoLongerExists );
        if ( id.StartsWith( ClassStyleIdPrefix, StringComparison.Ordinal ) )
        {
            throw new BookOperationRefusedException( ErrorText.Format( ErrorText.BookClassStylesCannotBeRenamed, style.ClassName ) );
        }

        var trimmed = name.Trim();
        RequireUniqueName( catalog, id, trimmed );
        var renamed = Validate( style with
        {
            Name = trimmed
        } );
        Save( book, renamed );
        return renamed;
    }

    /// <summary>Removes owned definitions whose references the caller has already moved, in one catalog write.</summary>
    internal static void RemoveDefinitions( Book book, IReadOnlyCollection<string> ids ) => SaveCatalog( book, ReadManaged( book ).Styles.Where( style => !ids.Contains( style.Id ) ) );

    /// <summary>Refuses a name that another style of the catalog already shows, ignoring case.</summary>
    internal static void RequireUniqueName( IReadOnlyList<NamedStyle> catalog, string id, string name )
    {
        if ( catalog.Any( other => other.Id != id && string.Equals( DisplayName( other ), name, StringComparison.OrdinalIgnoreCase ) ) )
        {
            throw new BookOperationRefusedException( ErrorText.Format( ErrorText.StyleNameAlreadyUsed, name ) );
        }
    }

    /// <summary>
    /// The owned user styles that no XHTML, inline SVG or embedded stylesheet of the book references, and the resources
    /// whose references could not be read, which may still use them.
    /// </summary>
    public static UnusedStyles FindUnused( Book book )
    {
        var references = book.ClassReferences( CancellationToken.None );
        var unused = ReadManaged( book ).Styles
            .Where( style => IsUserStyle( style ) && !CharacterStyles.Owns( style ) && !references.Counts.ContainsKey( style.ClassName ) )
            .Select( Copy );
        return new( [ .. unused ], references.UncertainResources );
    }

    /// <summary>
    /// Removes the approved unused styles in one catalog write after finding the unused styles again. Uncertain references
    /// refuse the removal unless the caller accepted them explicitly.
    /// </summary>
    public static void RemoveUnused( Book book, IReadOnlyCollection<string> ids, bool acceptUncertain )
    {
        var current = FindUnused( book );
        if ( !current.UncertainResources.IsEmpty && !acceptUncertain )
        {
            throw new BookOperationRefusedException( ErrorText.StyleUsageCannotBeVerified );
        }

        if ( ids.Count == 0 || ids.Any( id => current.Styles.All( style => style.Id != id ) ) )
        {
            throw new BookOperationRefusedException( ErrorText.OnlyUnusedUserStylesCanBeDeleted );
        }

        SaveCatalog( book, ReadManaged( book ).Styles.Where( style => !ids.Contains( style.Id ) ) );
    }

    /// <summary>The stylesheet that holds the named styles, or the path Save will create for it.</summary>
    internal static string ManagedStylesheetPath( Book book ) => ReadManaged( book ).Path ?? NewPath( book );

    /// <summary>The document and its Design paragraphs at <paramref name="indices"/>, which must all still exist.</summary>
    internal static ( ContentDocument Document, IElement[] Blocks ) SelectedBlocks( Book book, string path, IEnumerable<int> indices )
    {
        var document = book.FindDocument( path ) ?? throw new InvalidDataException( ErrorText.SelectAnXHTMLParagraph );
        var blocks = DesignDocument.GetBlocks( document.Dom );
        return ( document, DesignDocument.RequireBlocks( blocks, indices ) );
    }

    /// <summary>Gives the selected paragraphs another paragraph tag, keeping their attributes, classes and content.</summary>
    internal static void Retag( Book book, string path, IEnumerable<int> indices, string tag )
    {
        if ( !HtmlGrammar.StyleBlocks.Contains( tag ) )
        {
            throw new InvalidDataException( ErrorText.UnsupportedParagraphStyleTag );
        }

        var ( document, blocks ) = SelectedBlocks( book, path, indices );
        document.Edit( dom =>
        {
            foreach ( var block in blocks )
            {
                RetagStyledBlock( dom, block, tag );
            }
        } );
    }

    internal static void Apply( Book book, string path, int index, NamedStyle style )
    {
        var ( document, blocks ) = SelectedBlocks( book, path, [ index ] );

        var owned = ReadManaged( book ).Styles
            .Select( entry => entry.ClassName )
            .Concat( Defaults.Select( entry => entry.ClassName ) )
            .Where( token => token.StartsWith( ManagedClassPrefix, StringComparison.Ordinal ) )
            .ToArray();
        document.Edit( dom =>
        {
            var element = RetagStyledBlock( dom, blocks[ 0 ], style.Tag );
            foreach ( var token in owned )
            {
                element.ClassList.Remove( token );
            }

            element.ClassList.Add( style.ClassName );
        } );
        if ( style.Properties.Count > 0 || !style.Id.StartsWith( ClassStyleIdPrefix, StringComparison.Ordinal ) )
        {
            Save( book, style );
        }
    }

    private static IElement RetagStyledBlock( IDocument dom, IElement element, string? tag )
    {
        if ( tag is null || element.LocalName == tag )
            return element;

        var paragraph = dom.CreateElement( tag );
        var retainContainer = element.LocalName is HtmlTags.ListItem or HtmlTags.TableCell or HtmlTags.TableHeader or HtmlTags.FigureCaption;
        if ( !retainContainer )
        {
            foreach ( var attribute in element.Attributes )
            {
                paragraph.SetAttribute( attribute.Name, attribute.Value );
            }
        }
        while ( element.FirstChild is { } child )
        {
            paragraph.AppendChild( child );
        }

        if ( retainContainer )
        {
            element.AppendChild( paragraph );
        }
        else
        {
            element.Replace( paragraph );
        }
        return paragraph;
    }

    private static List<NamedStyle> ReadCatalog( Book book )
    {
        try
        {
            return ReadManaged( book, requireUnchanged: false ).Styles;
        }
        catch ( InvalidDataException )
        {
            // Raw CSS remains usable when its optional named-style metadata needs repair.
            return [];
        }
    }

    /// <summary>Older character classes can be replaced without rewriting their named-styles stylesheet.</summary>
    internal static IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>> LegacyDirectClasses( Book book ) => ReadCatalog( book )
        .Where( CharacterStyles.Owns )
        .ToDictionary( style => style.ClassName, IReadOnlyDictionary<string, string> ( style ) => style.Properties, StringComparer.Ordinal );

    internal static ImmutableHashSet<string> ApprovedGeneratedClasses( Book book, ValidationProfile profile )
    {
        try
        {
            return ReadManaged( book ).Styles
                .Where( style => style.Properties.Keys.All( profile.AllowedCssProperties.Contains ) )
                .Select( style => style.ClassName )
                .ToImmutableHashSet( StringComparer.Ordinal );
        }
        catch ( InvalidDataException )
        {
            return [];
        }
    }

    private static ( string? Path, List<NamedStyle> Styles ) ReadManaged( Book book, bool requireUnchanged = true )
    {
        foreach ( var ( path, bytes ) in book.StylesheetPaths.Select( path => ( path, book.Resources[ path ] ) ) )
        {
            var css = Encoding.UTF8.GetString( bytes.AsSpan() );
            var legacy = css.StartsWith( LegacyHeader, StringComparison.Ordinal );
            var header = legacy ? LegacyHeader : Header;
            if ( !css.StartsWith( header, StringComparison.Ordinal ) )
                continue;
            var end = css.IndexOf( "\n*/", header.Length, StringComparison.Ordinal );
            if ( end < 0 )
            {
                throw new InvalidDataException( ErrorText.Format( ErrorText.TheNamedStylesCatalogIsDamaged, path ) );
            }

            List<NamedStyle> styles;
            try
            {
                styles = JsonSerializer.Deserialize( css[ header.Length .. end ], StyleJson.Default.ListNamedStyle ) ?? throw new JsonException();
            }
            catch ( JsonException ex )
            {
                throw new InvalidDataException( ErrorText.Format( ErrorText.TheNamedStylesCatalogIsDamaged, path ), ex );
            }
            styles = [ .. styles.Select( Validate ).OrderBy( s => s.Id, StringComparer.Ordinal ) ];
            if ( styles.Select( s => s.Id ).Distinct().Count() != styles.Count || styles.Select( s => s.ClassName ).Distinct().Count() != styles.Count || requireUnchanged && css != Serialize( styles, legacy ) )
            {
                throw new InvalidDataException( ErrorText.Format( ErrorText.TheGeneratedNamedStylesheetWasChangedOutsideTheStyle, path ) );
            }

            return ( path, styles );
        }
        return ( null, [] );
    }

    private static string Serialize( List<NamedStyle> styles, bool legacy = false )
    {
        // Escape slashes so user-defined names can never terminate the metadata comment.
        var metadata = JsonSerializer.Serialize( styles.Select( s => s with
        {
            Properties = s.Properties.OrderBy( p => p.Key, StringComparer.Ordinal ).ToDictionary()
        } ).ToList(),
            StyleJson.Default.ListNamedStyle ).Replace( "/", "\\u002F" );
        return ( legacy ? LegacyHeader : Header ) + metadata + "\n*/\n\n" + string.Join( "\n\n", styles.Select( s => legacy ? s.Rule( "." + NamedStyle.CssIdentifier( s.ClassName ) ) : s.Css ) ) + "\n";
    }

    private static string NewPath( Book book ) => BookAssets.AvailablePath( book, ManagedStylesheetStem, EpubFormat.CssExtension );

    private static IReadOnlyList<NamedStyle> CreateDefaults()
    {
        var styles = new List<NamedStyle>
        {
            Managed( BodyId,
                DefaultName( BodyId, CultureInfo.InvariantCulture ),
                HtmlTags.Paragraph,
                new()
            {
                [ CssProperties.FontFamily ] = "Georgia, serif",
                [ CssProperties.FontSize ] = "1em",
                [ CssProperties.FontWeight ] = "normal",
                [ CssProperties.FontStyle ] = "normal",
                [ CssProperties.TextAlign ] = "justify",
                [ CssProperties.LineHeight ] = "1.4",
                [ CssProperties.TextIndent ] = "1.25em",
                [ CssProperties.MarginTop ] = "0",
                [ CssProperties.MarginBottom ] = "0.5em"
            } )
        };
        var sizes = new[]
        {
            "2em",
            "1.6em",
            "1.4em",
            "1.2em",
            "1.1em",
            "1em"
        };
        for ( var i = 1; i <= HtmlGrammar.Headings.Length; i ++ )
        {
            styles.Add( Managed( HeadingId( i ),
                DefaultName( HeadingId( i ), CultureInfo.InvariantCulture ),
                HtmlGrammar.Headings[ i - 1 ],
                new()
                {
                    [ CssProperties.FontSize ] = sizes[ i - 1 ],
                    [ CssProperties.FontWeight ] = "bold",
                    [ CssProperties.TextAlign ] = "left",
                    [ CssProperties.LineHeight ] = "1.2",
                    [ CssProperties.TextIndent ] = "0",
                    [ CssProperties.MarginTop ] = "1em",
                    [ CssProperties.MarginBottom ] = "0.5em"
                } ) );
        }

        styles.Add( Managed( QuoteId,
            DefaultName( QuoteId, CultureInfo.InvariantCulture ),
            HtmlTags.Blockquote,
            new()
            {
                [ CssProperties.FontStyle ] = "italic",
                [ CssProperties.TextIndent ] = "0",
                [ CssProperties.MarginLeft ] = "1.5em",
                [ CssProperties.MarginRight ] = "1.5em",
                [ CssProperties.MarginTop ] = "0.75em",
                [ CssProperties.MarginBottom ] = "0.75em"
            } ) );
        styles.Add( Managed( SubtitleId,
            DefaultName( SubtitleId, CultureInfo.InvariantCulture ),
            HtmlTags.Paragraph,
            new()
            {
                [ CssProperties.FontStyle ] = "italic",
                [ CssProperties.FontSize ] = "1.2em",
                [ CssProperties.TextAlign ] = "center",
                [ CssProperties.TextIndent ] = "0",
                [ CssProperties.MarginBottom ] = "1em"
            } ) );
        return styles;

        static NamedStyle Managed( string id, string name, string tag, Dictionary<string, string> properties ) => new( id, name, tag, ManagedClassPrefix + id, properties );
    }

    private static string DefaultName( string id, CultureInfo culture ) => id switch
    {
        BodyId => ErrorText.Lookup( nameof( ErrorText.BodyTextStyle ), culture ),
        QuoteId => ErrorText.Lookup( nameof( ErrorText.QuoteStyle ), culture ),
        SubtitleId => ErrorText.Lookup( nameof( ErrorText.SubtitleStyle ), culture ),
        _ => string.Format( culture, ErrorText.Lookup( nameof( ErrorText.HeadingStyle ), culture ), id[ HeadingIdPrefix.Length .. ] )
    };

    [ JsonSerializable( typeof( List<NamedStyle> ) ) ]
    private sealed partial class StyleJson : JsonSerializerContext;
}
