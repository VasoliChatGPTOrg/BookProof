using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Text.Unicode;
using System.Xml;
using System.Xml.Linq;
using AngleSharp;
using AngleSharp.Dom;
using Vipl.BookProof.BookModel.Localization;

namespace Vipl.BookProof.BookModel;

public sealed partial class Book
{
    /// <summary>The encoding that the first line of an XML file or a stylesheet declares.</summary>
    [ GeneratedRegex( """\A(?:\xEF\xBB\xBF)?\s*(?:<\?xml\b[^>]*?\bencoding\s*=\s*['"]|@charset\s+")([\w.:-]+)""", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant ) ]
    private static partial Regex DeclaredEncoding();

    /// <summary>The encoding that the metadata of an HTML page names. XHTML is UTF-8 whatever it names, so it counts only for text that is not UTF-8.</summary>
    [ GeneratedRegex( """<meta\b[^>]*\bcharset\s*=\s*['"]?([\w.:-]+)""", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant ) ]
    private static partial Regex MetadataEncoding();

    /// <summary>Encoding declarations are read from the start of a file only.</summary>
    private const int EncodingDeclarationWindow = 4096;

    public required string Name { get; init; }
    public string? SourcePath { get; private init; }
    public bool IsEpub { get; init; }

    /// <summary>Whether the book is a text without markup. Its one document is derived from it, and the text itself is what a project keeps (#736).</summary>
    internal bool IsPlainText => !IsEpub && EpubFormat.IsPlainText( Path.GetExtension( Name ).ToLowerInvariant() );

    public ImmutableArray<byte> OriginalContent { get; private init; } = [];
    public ResourceMap Resources { get; private init; } = new();

    private readonly List<ContentDocument> _documents = [];
    private readonly List<ContentDocument> _auxiliaryDocuments = [];
    private readonly List<string> _importWarnings = [];

    public Book()
    {
        Documents = _documents.AsReadOnly();
        AuxiliaryDocuments = _auxiliaryDocuments.AsReadOnly();
        ImportWarnings = _importWarnings.AsReadOnly();
    }

    public IReadOnlyList<ContentDocument> Documents { get; }
    public IReadOnlyList<ContentDocument> AuxiliaryDocuments { get; }

    public IEnumerable<ContentDocument> AllDocuments => Documents.Concat( AuxiliaryDocuments );

    public ContentDocument? FindDocument( string? path ) =>
        path is null ? null : AllDocuments.FirstOrDefault( document => document.Path == path );

    public ImmutableArray<MetadataItem> Metadata { get; private set; } = [];
    public IReadOnlyList<string> ImportWarnings { get; }

    public void ReplaceMetadata( IEnumerable<MetadataItem> items ) => Metadata = [ .. items ];

    internal void RestoreImportWarnings( IEnumerable<string> warnings )
    {
        _importWarnings.Clear();
        _importWarnings.AddRange( warnings );
    }

    public string Title => Metadata.FirstOrDefault( x => x.Name == "title" )?.Value ?? ( Documents is [ var first, .. ] ? first.Title : Name );

    public string? PackagePath { get; private set; }

    private async Task AddDocumentAsync( string path, string html, CancellationToken ct, bool inSpine = true )
    {
        var document = await ParseContentAsync( path, html, ct ).ConfigureAwait( false );
        AddParsedDocument( document, inSpine );
    }

    internal void AddParsedDocument( ContentDocument document, bool inSpine ) => ( inSpine ? _documents : _auxiliaryDocuments ).Add( document );

    private static async Task<ContentDocument> ParseContentAsync( string path, string source, CancellationToken ct )
    {
        const string contentTypeHeader = "Content-Type";
        const string utf8Html = EpubFormat.Html + EpubFormat.Utf8Parameter;
        const string documentBase = EpubFormat.DocumentBase;
        // No resource loader is installed. Resources are supplied by the book.
        var context = BrowsingContext.New( CssEnvironment.Configuration );
        var dom = await context.OpenAsync( request => request.Content( SourceDom.ForHtml( source ) ).Header( contentTypeHeader, utf8Html ).Address( documentBase + path ), ct ).ConfigureAwait( false );
        return new()
        {
            Path = path,
            OriginalHtml = source,
            Dom = dom
        };
    }

    public void AttachStyles( CancellationToken ct = default )
    {
        foreach ( var document in AllDocuments )
        {
            AttachStyles( document, ct );
        }
        ct.ThrowIfCancellationRequested();
    }

    private void AttachStyles( ContentDocument document, CancellationToken ct )
    {
        var resources = Resources.Snapshot();
        foreach ( var path in LocalStylesheetPaths( document.Dom, document.Path, ct ) )
        {
            if ( !resources.TryGetValue( path, out var bytes ) )
                continue;
            if ( document.Dom.QuerySelectorAll( HtmlGrammar.InjectedStyles ).Any( element => element.GetAttribute( MarkupAttributes.DataBookproofInjected ) == path ) )
                continue;
            document.AddStylesheetDecoration( path, DecodeStylesheet( bytes ) );
        }
    }

    public static IEnumerable<string> LocalStylesheetPaths( IDocument document, string documentPath, CancellationToken ct = default )
    {
        foreach ( var link in document.QuerySelectorAll( HtmlGrammar.StylesheetLinks ) )
        {
            ct.ThrowIfCancellationRequested();
            if ( FindPath( documentPath, link.GetAttribute( MarkupAttributes.Href ) ) is { } path )
            {
                yield return path;
            }
        }
    }

    private async Task LoadHtmlAssetsAsync( string sourcePath, CancellationToken ct )
    {
        var root = Path.GetDirectoryName( Path.GetFullPath( sourcePath ) )!;
        foreach ( var element in Documents[ 0 ].Dom.QuerySelectorAll( HtmlGrammar.StandaloneAssets ) )
        {
            if ( FindPath( Name, element.GetAttribute( element.LocalName == HtmlTags.Link ? MarkupAttributes.Href : MarkupAttributes.Src ) ) is not { } key )
                continue;
            var full = Path.GetFullPath( Path.Combine( root, key.Replace( '/', Path.DirectorySeparatorChar ) ) );
            if ( !full.StartsWith( root + Path.DirectorySeparatorChar, StringComparison.Ordinal ) )
                continue;
            if ( File.Exists( full ) && new FileInfo( full ).Length < MaximumResourceBytes )
            {
                Resources[ key ] = ImmutableCollectionsMarshal.AsImmutableArray( await File.ReadAllBytesAsync( full, ct ).ConfigureAwait( false ) );
            }
        }
    }

    public Task<byte[]> ExportBytesAsync( CancellationToken ct = default ) => BookSnapshot.Capture( this, ct: ct ).ExportAsync( ct );

    // These readers never expose or mutate immutable backing storage.
    private static byte[] Storage( ImmutableArray<byte> bytes ) => ImmutableCollectionsMarshal.AsArray( bytes )
        ?? throw new ArgumentException( BookModelErrors.ResourceContentMustBeInitialized, nameof( bytes ) );

    public static XDocument ReadXml( ImmutableArray<byte> bytes ) => ReadXml( Storage( bytes ) );

    public static string Decode( ImmutableArray<byte> bytes ) => Decode( Storage( bytes ) );

    public static string SourceEncodingName( ImmutableArray<byte> bytes ) => SourceEncodingName( Storage( bytes ) );

    private static XDocument ReadXml( byte[] bytes )
    {
        using var reader = XmlReader.Create( new MemoryStream( bytes ), new XmlReaderSettings
        {
            // Packages and navigation files of EPUB 2 state a document type. It is passed over, so no entity is declared and nothing is fetched.
            DtdProcessing = DtdProcessing.Ignore,
            XmlResolver = null
        } );
        return XDocument.Load( reader, LoadOptions.PreserveWhitespace );
    }

    public static string Decode( byte[] bytes )
    {
        using var reader = SourceReader( bytes );
        return reader.ReadToEnd();
    }

    /// <summary>
    /// A stylesheet's text for display and inspection. As CSS has it, bytes that its encoding cannot read become replacement characters, so that a
    /// sign in a comment never costs the reader the stylesheet; its source is edited only through <see cref="Decode(ImmutableArray{byte})"/>.
    /// </summary>
    public static string DecodeStylesheet( ImmutableArray<byte> bytes )
    {
        try
        {
            return Decode( bytes );
        }
        catch ( Exception error ) when ( error is DecoderFallbackException or InvalidDataException )
        {
            return Encoding.UTF8.GetString( bytes.AsSpan() );
        }
    }

    public static string SourceEncodingName( byte[] bytes )
    {
        using var reader = SourceReader( bytes );
        reader.Peek();
        return reader.CurrentEncoding.WebName;
    }

    private static StreamReader SourceReader( byte[] bytes )
    {
        Encoding.RegisterProvider( CodePagesEncodingProvider.Instance );
        var header = Encoding.Latin1.GetString( bytes.AsSpan( 0, Math.Min( EncodingDeclarationWindow, bytes.Length ) ) );
        var declaration = DeclaredEncoding().Match( header );
        if ( !declaration.Success && ( Ascii.IsValid( bytes ) || !Utf8.IsValid( bytes ) ) )
        {
            declaration = MetadataEncoding().Match( header );
        }
        var encoding = declaration.Success ? ResolveDeclaredEncoding( declaration.Groups[ 1 ].Value ) : new UTF8Encoding( false, true );
        return new StreamReader( new MemoryStream( bytes ), encoding, true );
    }

    /// <summary>The encoding a source declares, decoding strictly so that bytes it cannot hold are refused rather than replaced.</summary>
    /// <exception cref="InvalidDataException">The declared encoding is not one .NET or its code pages know; the message names it.</exception>
    private static Encoding ResolveDeclaredEncoding( string name )
    {
        try
        {
            return Encoding.GetEncoding( name, EncoderFallback.ExceptionFallback, DecoderFallback.ExceptionFallback );
        }
        catch ( ArgumentException unknown )
        {
            // Issue #451 (encoding at import, malformed encodings): an unknown declared encoding is a localized refusal of
            // the source, never an unlocalized framework error and never a guess at another encoding.
            throw new InvalidDataException( ErrorText.Format( BookModelErrors.UnknownDeclaredEncoding, name ), unknown );
        }
    }

    /// <summary>Whether a reference has an address of its own, whether that is a valid one or not. A path from the root is none.</summary>
    public static bool IsRemote( string value ) => value.StartsWith( "//", StringComparison.Ordinal ) || LinkUris.Scheme( value ) is not ( null or LinkUris.DataScheme );

    /// <summary>The book path that a reference names, whether a file stands there or not; null for an address, for data and for a path that leaves the book.</summary>
    public static string? FindPath( string from, string? href )
    {
        if ( string.IsNullOrWhiteSpace( href ) || SourceNavigation.IsExternal( href ) )
            return null;
        try
        {
            return href.StartsWith( '#' ) ? from : ResolvePath( from, href );
        }
        catch ( InvalidDataException )
        {
            return null;
        }
    }

    public static string ResolvePath( string from, string href )
    {
        var path = Uri.UnescapeDataString( href.Split( '#' )[ 0 ].Split( '?' )[ 0 ] );
        return path.StartsWith( '/' )
            ? throw new InvalidDataException( BookModelErrors.InvalidAbsoluteEPUBPath )
            : NormalizePath( ( from.Contains( '/' ) ? from[ .. ( from.LastIndexOf( '/' ) + 1 ) ] : "" ) + path );
    }

    public static string NormalizePath( string path )
    {
        if ( path.Contains( '\\' ) || path.StartsWith( '/' ) )
        {
            throw new InvalidDataException( BookModelErrors.InvalidAbsoluteEPUBPath );
        }

        var parts = new List<string>();
        foreach ( var part in path.Split( '/' ) )
        {
            switch ( part )
            {
                case "" or ".":
                    continue;

                case "..":
                    if ( parts.Count == 0 )
                    {
                        throw new InvalidDataException( BookModelErrors.ResourcePathEscapesTheBook );
                    }

                    parts.RemoveAt( parts.Count - 1 );
                    break;

                default:
                    parts.Add( part );
                    break;
            }
        }
        return string.Join( '/', parts );
    }
}

public sealed record MetadataItem( string Name, string Value, string Attributes, string? Property = null )
{
    public string Key => Property is null ? Name : Name + ":" + Property;
}
