using System.Text;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;
using AngleSharp.Html.Parser;

namespace Vipl.BookProof.Core;

/// <summary>
/// The sources of the contents of a print output that the book states itself, read from an immutable snapshot without
/// changing anything: the toc list of the EPUB 3 navigation document (#458), the navigation map of the EPUB 2 NCX and
/// the links of the content documents (#589). Every entry leads to a book path, with the ID it names, if any.
/// </summary>
internal static partial class PrintContentsSources
{
    private const string NcxNavigationPoint = "navPoint", NcxLabel = "navLabel", NcxText = "text", NcxContent = "content", NcxSource = "src";

    [ GeneratedRegex( @"\s+" ) ]
    private static partial Regex Whitespace();

    /// <summary>The entries of the book's navigation document that lead somewhere, with their targets as book paths.</summary>
    internal static List<PrintContentsEntry> Navigation( BookSnapshot book )
    {
        if ( book.NavigationPath is not { } navigation || Decoded( book, navigation ) is not { } source )
            return [];

        return [ .. TableOfContents.ReadEntries( source )
            .Select( entry => Entry( entry.Label, entry.Depth + 1, navigation, entry.Href ) )
            .OfType<PrintContentsEntry>() ];
    }

    /// <summary>
    /// The navigation points of the book's EPUB 2 NCX in document order, nested as the NCX nests them, with the text of
    /// their labels; a point without a label or a target in the book gives no entry, its children still do.
    /// </summary>
    internal static List<PrintContentsEntry> Ncx( BookSnapshot book )
    {
        if ( book.NcxPath is not { } ncx || Decoded( book, ncx ) is not { } source )
            return [];

        XElement? map;
        try
        {
            using var reader = SourceText.ReadXml( source );
            map = XDocument.Load( reader ).Root?.Elements().FirstOrDefault( element => element.Name == Name( "navMap" ) );
        }
        catch ( XmlException )
        {
            return [];
        }

        List<PrintContentsEntry> entries = [];
        AddPoints( map, 1 );
        return entries;

        void AddPoints( XElement? parent, int level )
        {
            foreach ( var point in parent?.Elements( Name( NcxNavigationPoint ) ) ?? [] )
            {
                var label = Collapsed( point.Element( Name( NcxLabel ) )?.Element( Name( NcxText ) )?.Value ?? "" );
                var target = ( string? ) point.Element( Name( NcxContent ) )?.Attribute( NcxSource ) ?? "";
                if ( Entry( label, level, ncx, target ) is { } entry )
                {
                    entries.Add( entry );
                }

                AddPoints( point, level + 1 );
            }
        }

        static XName Name( string localName ) => XName.Get( localName, XmlNamespaces.Ncx );
    }

    /// <summary>
    /// The links of the content documents in reading order (#589) that lead to a content document of the book, labelled
    /// with their text; note references and back links, the locators of the book's index (#595), links without text and
    /// links that leave the book give none.
    /// </summary>
    internal static IEnumerable<PrintContentsEntry> Links( BookSnapshot book, ImmutableArray<StructureSource> sources, CancellationToken ct )
    {
        var documents = book.ReadingOrder.ToHashSet( StringComparer.Ordinal );
        var parser = new HtmlParser();
        foreach ( var source in sources )
        {
            ct.ThrowIfCancellationRequested();
            using var document = parser.ParseDocument( source.Source );
            foreach ( var link in document.QuerySelectorAll( "a[href]" ) )
            {
                var types = link.GetAttribute( MarkupAttributes.EpubType );
                var role = link.GetAttribute( MarkupAttributes.Role );
                if ( NoteSemantics.IsReference( types, role ) || NoteSemantics.IsBacklink( types, role ) || NoteSemantics.HasType( types, NoteSemantics.IndexLocator ) )
                    continue;

                if ( Entry( Excerpt( link.TextContent ), 1, source.Path, link.GetAttribute( MarkupAttributes.Href ) ?? "" ) is { } entry && documents.Contains( entry.Path ) )
                {
                    yield return entry;
                }
            }
        }
    }

    /// <summary>An entry for a label and a reference from the resource at <paramref name="from"/>, or null when the label is empty or the reference leads to no book path.</summary>
    private static PrintContentsEntry? Entry( string label, int level, string from, string href )
    {
        label = Collapsed( label );
        if ( label.Length == 0 || href.Length == 0 || Book.IsRemote( href ) )
            return null;

        try
        {
            var fragment = href.Split( '#', 2 ) is [ _, { Length: > 0 } stated ] ? Uri.UnescapeDataString( stated ) : null;
            return new( label, level, href.StartsWith( '#' ) ? from : Book.ResolvePath( from, href ), fragment );
        }
        catch ( InvalidDataException )
        {
            return null;
        }
    }

    private static string Collapsed( string text ) => Whitespace().Replace( text, " " ).Trim();

    /// <summary>The text of an element as a label, at most <see cref="StructureMatch.ExcerptCharacters"/> characters like the labels taken from elements by #458.</summary>
    private static string Excerpt( string text )
    {
        var collapsed = Collapsed( text );
        return collapsed.Length > StructureMatch.ExcerptCharacters ? collapsed[ .. ( StructureMatch.ExcerptCharacters - 1 ) ].TrimEnd() + "…" : collapsed;
    }

    /// <summary>The text of a resource of the book, or null when the book has no such resource or its bytes cannot be read as text.</summary>
    internal static string? Decoded( BookSnapshot book, string path )
    {
        try
        {
            return book.TryGetResource( path, out var bytes ) ? Book.Decode( bytes ) : null;
        }
        catch ( DecoderFallbackException )
        {
            return null;
        }
    }
}
