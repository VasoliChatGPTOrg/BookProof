using System.Globalization;
using System.Text;
using System.Xml.Linq;
using AngleSharp.Dom;

namespace Vipl.BookProof.BookModel;

/// <summary>
/// Makes a new EPUB of a text or an HTML file that is to be the working text (#736). The working text is always an EPUB, so its chapters, styles and
/// export work as in every other one. The chosen file is only read.
/// </summary>
public static class WorkingText
{
    private const string PackageVersion = "3.0";
    private const string IdentifierId = "book-id";
    private const string TextId = "text";
    private const string NavigationId = "nav";
    private const string EpubPrefix = "epub";
    private const string UndeterminedLanguage = "und";
    private const string ModifiedProperty = "dcterms:modified";
    private const string TimeFormat = "yyyy-MM-dd'T'HH:mm:ss'Z'";

    /// <summary>The book itself when it is an EPUB, and otherwise an EPUB with its text and the files it shows.</summary>
    /// <param name="book">The chosen book.</param>
    /// <param name="created">The time that the new EPUB states as its own.</param>
    /// <param name="ct">Cancels the work.</param>
    public static async Task<Book> AsEpubAsync( Book book, DateTimeOffset created, CancellationToken ct = default )
    {
        if ( book.IsEpub )
            return book;

        var document = book.Documents[ 0 ];
        var stem = Path.GetFileNameWithoutExtension( book.Name );
        var title = book.Title == document.Path || string.IsNullOrWhiteSpace( book.Title ) ? stem : book.Title;
        var assets = book.Resources.Snapshot().Remove( document.Path );
        var text = Free( stem + EpubFormat.XhtmlExtension, assets.Keys );
        var navigation = Free( NavigationId + EpubFormat.XhtmlExtension, [ .. assets.Keys, text ] );
        var package = Free( EpubElements.Package + EpubFormat.PackageExtension, assets.Keys );
        using var content = ( IDocument ) document.Dom.Clone();
        Prepare( content, document.Path, title );

        WorkingTextFiles files = new( text, navigation, [ .. assets.Keys.Order( StringComparer.Ordinal ) ] );
        var statement = Package( files, title, LanguageOf( content ), created, string.Join( ' ', StatedContent( content ) ) );
        var resources = assets
            .Add( text, Utf8( ContentDocument.SerializeXhtml( content, normalizeEncoding: true ) ) )
            .Add( navigation, Utf8( Navigation( title, text ) ) )
            .Add( package, Utf8( statement ) )
            .Add( EpubFormat.ContainerPath, Utf8( Container( package ) ) );
        var packed = await Book.RestoreSnapshotAsync( stem + EpubFormat.Extension, book.SourcePath, true, text, [], resources, ct ).ConfigureAwait( false );
        return await Book.LoadBytesAsync( packed.Name, await packed.ExportBytesAsync( ct ).ConfigureAwait( false ), book.SourcePath, ct ).ConfigureAwait( false );
    }

    /// <summary>The name, with a number when another file of the book has it.</summary>
    private static string Free( string name, IEnumerable<string> taken )
    {
        var names = taken.ToHashSet( StringComparer.OrdinalIgnoreCase );
        var free = name;
        for ( var number = 2; names.Contains( free ); number ++ )
        {
            free = Path.GetFileNameWithoutExtension( name ) + number.ToString( CultureInfo.InvariantCulture ) + Path.GetExtension( name );
        }

        return free;
    }

    /// <summary>Gives the document what XHTML requires of it. A link to the file by its own name leads to the same place under the new one.</summary>
    private static void Prepare( IDocument content, string path, string title )
    {
        content.DocumentElement.SetAttribute( MarkupAttributes.Xmlns, XmlNamespaces.Xhtml );
        if ( string.IsNullOrWhiteSpace( content.Title ) )
        {
            content.Title = title;
        }

        foreach ( var link in content.QuerySelectorAll( HtmlGrammar.LocalLinks ) )
        {
            var href = link.GetAttribute( MarkupAttributes.Href )!;
            if ( href.IndexOf( '#' ) is > 0 and var fragment && Book.FindPath( path, href ) == path )
            {
                link.SetAttribute( MarkupAttributes.Href, href[ fragment .. ] );
            }
        }
    }

    private static string LanguageOf( IDocument content )
    {
        var root = content.DocumentElement;
        var language = root.GetAttribute( MarkupAttributes.XmlLang ) ?? root.GetAttribute( MarkupAttributes.Lang );
        return string.IsNullOrWhiteSpace( language ) ? UndeterminedLanguage : language.Trim();
    }

    /// <summary>What the manifest has to state about the content of the document (EPUB 3.3, section 5.6.2).</summary>
    private static IEnumerable<string> StatedContent( IDocument content )
    {
        if ( content.All.Any( element => element.NamespaceUri == XmlNamespaces.MathMl ) )
        {
            yield return ManifestProperties.MathMl;
        }
        if ( content.All.Any( element => element.NamespaceUri == XmlNamespaces.Svg ) )
        {
            yield return ManifestProperties.Svg;
        }
        if ( content.All.Any( element => element.LocalName is HtmlTags.Script or HtmlTags.Form ||
            element.Attributes.Any( attribute => attribute.Name.StartsWith( MarkupAttributes.EventHandlerPrefix, StringComparison.Ordinal ) ) ) )
        {
            yield return ManifestProperties.Scripted;
        }
        if ( content.All.Any( element => element.GetAttribute( element.LocalName == HtmlTags.Link ? MarkupAttributes.Href : MarkupAttributes.Src ) is { } source && Book.IsRemote( source ) ) )
        {
            yield return ManifestProperties.RemoteResources;
        }
    }

    private static XElement Package( WorkingTextFiles files, string title, string language, DateTimeOffset created, string stated )
    {
        XNamespace package = XmlNamespaces.Package;
        XNamespace dublinCore = XmlNamespaces.DublinCore;
        return new( package + EpubElements.Package,
            new XAttribute( MarkupAttributes.Version, PackageVersion ),
            new XAttribute( MarkupAttributes.UniqueIdentifier, IdentifierId ),
            new XElement( package + EpubElements.Metadata,
                new XAttribute( XNamespace.Xmlns + XmlNamespaces.DublinCorePrefix, XmlNamespaces.DublinCore ),
                new XElement( dublinCore + EpubElements.Identifier, new XAttribute( MarkupAttributes.Id, IdentifierId ), "urn:uuid:" + Guid.NewGuid() ),
                new XElement( dublinCore + EpubElements.Title, title ),
                new XElement( dublinCore + EpubElements.Language, language ),
                new XElement( package + EpubElements.Meta, new XAttribute( MarkupAttributes.Property, ModifiedProperty ), created.UtcDateTime.ToString( TimeFormat, CultureInfo.InvariantCulture ) ) ),
            new XElement( package + EpubElements.Manifest,
                Item( TextId, files.Text, EpubFormat.Xhtml, stated ),
                Item( NavigationId, files.Navigation, EpubFormat.Xhtml, NavigationId ),
                files.Assets.Select( ( path, index ) => Item( "asset" + ( index + 1 ).ToString( CultureInfo.InvariantCulture ), path, EpubFormat.MediaTypeFor( Path.GetExtension( path ).ToLowerInvariant() ), "" ) ) ),
            new XElement( package + EpubElements.Spine, new XElement( package + EpubElements.Itemref, new XAttribute( MarkupAttributes.Idref, TextId ) ) ) );

        XElement Item( string id, string path, string mediaType, string properties ) => new( package + EpubElements.Item,
            new XAttribute( MarkupAttributes.Id, id ),
            new XAttribute( MarkupAttributes.Href, Href( path ) ),
            new XAttribute( MarkupAttributes.MediaType, mediaType ),
            properties.Length == 0 ? null : new XAttribute( MarkupAttributes.Properties, properties ) );
    }

    private static XElement Container( string package )
    {
        XNamespace container = XmlNamespaces.Container;
        return new( container + "container",
            new XAttribute( MarkupAttributes.Version, "1.0" ),
            new XElement( container + "rootfiles",
                new XElement( container + EpubElements.Rootfile,
                    new XAttribute( MarkupAttributes.FullPath, package ),
                    new XAttribute( MarkupAttributes.MediaType, EpubFormat.MediaTypeFor( EpubFormat.PackageExtension ) ) ) ) );
    }

    private static XElement Navigation( string title, string text )
    {
        XNamespace html = XmlNamespaces.Xhtml;
        XNamespace epub = XmlNamespaces.Epub;
        return new( html + HtmlTags.Html,
            new XAttribute( XNamespace.Xmlns + EpubPrefix, XmlNamespaces.Epub ),
            new XElement( html + HtmlTags.Head, new XElement( html + HtmlTags.Title, title ) ),
            new XElement( html + HtmlTags.Body,
                new XElement( html + HtmlTags.Nav,
                    new XAttribute( epub + MarkupAttributes.Type, MarkupAttributes.Toc ),
                    new XElement( html + HtmlTags.OrderedList,
                        new XElement( html + HtmlTags.ListItem, new XElement( html + HtmlTags.Anchor, new XAttribute( MarkupAttributes.Href, Href( text ) ), title ) ) ) ) ) );
    }

    private static string Href( string path ) => string.Join( '/', path.Split( '/' ).Select( Uri.EscapeDataString ) );

    private static ImmutableArray<byte> Utf8( XElement root ) => Utf8( XmlSyntax.Utf8Declaration + root.ToString().ReplaceLineEndings( "\n" ) + "\n" );

    private static ImmutableArray<byte> Utf8( string source ) => [ .. Encoding.UTF8.GetBytes( source ) ];

    private readonly record struct WorkingTextFiles( string Text, string Navigation, ImmutableArray<string> Assets );
}
