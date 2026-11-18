using System.IO.Compression;
using System.Text;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;
using AngleSharp;
using AngleSharp.Dom;
using AngleSharp.Xhtml;

namespace BookProof.Core;

public sealed class ContentDocument
{
    // Explicit closing tags keep empty page-marker spans from swallowing following text on HTML reload.
    internal static readonly XhtmlMarkupFormatter Formatter = new( false );

    public required string Path { get; init; }
    public required string OriginalHtml { get; init; }
    public required IDocument Dom { get; init; }
    public long Revision { get; private set; }

    public bool Dirty
    {
        get;
        set
        {
            field = value;
            Revision ++;
        }
    }

    public string Title => Dom.QuerySelector( HtmlGrammar.TitleSelector )?.TextContent.Trim() ?? Path;

    public string Serialize()
    {
        if ( !Dirty )
            return OriginalHtml;
        using var clone = ( IDocument ) Dom.Clone( true );
        foreach ( var item in clone.QuerySelectorAll( "[data-bookproof-injected]" ) )
        {
            item.Remove();
        }

        foreach ( var meta in clone.QuerySelectorAll( "meta[charset]" ) )
        {
            meta.SetAttribute( MarkupAttributes.Charset, "utf-8" );
        }

        foreach ( var meta in clone.QuerySelectorAll( "meta[http-equiv]" ) )
        {
            if ( string.Equals( meta.GetAttribute( MarkupAttributes.HttpEquiv ), "content-type", StringComparison.OrdinalIgnoreCase ) )
            {
                meta.SetAttribute( MarkupAttributes.Content, "application/xhtml+xml; charset=utf-8" );
            }
        }

        return "<?xml version=\"1.0\" encoding=\"utf-8\"?>\n" + clone.DocumentElement!.ToHtml( Formatter );
    }
}

public sealed partial class Book
{
    public required string Name { get; init; }
    public string? SourcePath { get; init; }
    public bool IsEpub { get; init; }

    public required byte[] OriginalBytes
    {
        get => OriginalContent.ToArray();
        init => OriginalContent = [ .. value ];
    }

    public ImmutableArray<byte> OriginalContent { get; private init; }
    public ResourceMap Resources { get; } = new();
    public List<ContentDocument> Documents { get; } = [];
    public List<ContentDocument> AuxiliaryDocuments { get; } = [];

    public IEnumerable<ContentDocument> AllDocuments => Documents.Concat( AuxiliaryDocuments );

    public List<MetadataItem> Metadata { get; } = [];
    public List<string> ImportWarnings { get; } = [];

    public string Title => Metadata.FirstOrDefault( x => x.Name == "title" )?.Value ?? Documents.FirstOrDefault()?.Title ?? Name;

    public string? PackagePath { get; private set; }

    private const long MaxTotalSize = 512L * 1024 * 1024;
    private const long MaxFileSize = 64L * 1024 * 1024;

    public static async Task<Book> LoadAsync( string path, CancellationToken ct = default )
        => await LoadBytesAsync( System.IO.Path.GetFileName( path ), await File.ReadAllBytesAsync( path, ct ), path, ct );

    public static Task<Book> LoadBytesAsync( string name, byte[] bytes, string? sourcePath = null, CancellationToken ct = default )
        => LoadBytesAsync( name, bytes, sourcePath, true, ct );

    internal static async Task<Book> LoadBytesAsync( string name, byte[] bytes, string? sourcePath, bool loadLocalAssets, CancellationToken ct )
    {
        if ( bytes.LongLength > MaxTotalSize )
        {
            throw new InvalidDataException( ErrorText.FileExceedsThe512MiBInputLimit );
        }

        var book = new Book
        {
            Name = name,
            SourcePath = sourcePath,
            IsEpub = name.EndsWith( ".epub", StringComparison.OrdinalIgnoreCase ),
            OriginalBytes = bytes
        };
        if ( book.IsEpub )
        {
            using var archive = new ZipArchive( new MemoryStream( Storage( book.OriginalContent ), writable: false ), ZipArchiveMode.Read );
            long total = 0;
            foreach ( var entry in archive.Entries )
            {
                ct.ThrowIfCancellationRequested();
                if ( entry.FullName.EndsWith( '/' ) )
                    continue;
                if ( entry.Length > MaxFileSize || ( total += entry.Length ) > MaxTotalSize )
                {
                    throw new InvalidDataException( ErrorText.EPUBExceedsTheDecompressedSizeLimit );
                }

                var key = NormalizePath( entry.FullName );
                if ( book.Resources.ContainsKey( key ) )
                {
                    throw new InvalidDataException( ErrorText.Format( ErrorText.DuplicateEPUBResource, key ) );
                }

                await using var input = entry.Open();
                using var memory = new MemoryStream();
                await input.CopyToAsync( memory, ct );
                book.Resources[ key ] = ImmutableCollectionsMarshal.AsImmutableArray( memory.ToArray() );
            }
            if ( !book.Resources.TryGetValue( "META-INF/container.xml", out var container ) )
            {
                throw new InvalidDataException( ErrorText.EPUBIsMissingMETAINFContainerXml );
            }

            var containerXml = ReadXml( container );
            book.PackagePath = NormalizePath( containerXml.Descendants().FirstOrDefault( x => x.Name.LocalName == EpubElements.Rootfile )?.Attribute( MarkupAttributes.FullPath )?.Value
                ?? throw new InvalidDataException( ErrorText.EPUBPackagePathIsMissing ) );
            if ( !book.Resources.TryGetValue( book.PackagePath, out var opf ) )
            {
                throw new InvalidDataException( ErrorText.EPUBPackageFileIsMissing );
            }

            var package = ReadXml( opf );
            var manifest = package.Descendants().Where( x => x.Name.LocalName == EpubElements.Manifest ).Elements().ToDictionary( x => ( string? ) x.Attribute( MarkupAttributes.Id ) ?? Guid.NewGuid().ToString() );
            foreach ( var item in package.Descendants().Where( x => x.Name.LocalName == EpubElements.Metadata ).Elements() )
            {
                book.Metadata.Add( new MetadataItem( item.Name.LocalName,
                    item.Value.Trim(),
                    string.Join( "; ", item.Attributes().Select( x => $"{x.Name.LocalName}={x.Value}" ) ),
                    ( string? ) item.Attribute( MarkupAttributes.Property ) ?? ( string? ) item.Attribute( MarkupAttributes.Name ) ) );
            }

            var seen = new HashSet<string>();
            foreach ( var item in package.Descendants().Where( x => x.Name.LocalName == EpubElements.Spine ).Elements() )
            {
                if ( !manifest.TryGetValue( ( string? ) item.Attribute( MarkupAttributes.Idref ) ?? "", out var resource ) )
                    continue;
                var path = ResolvePath( book.PackagePath, ( string? ) resource.Attribute( MarkupAttributes.Href ) ?? "" );
                if ( !seen.Add( path ) )
                    continue;
                if ( !book.Resources.TryGetValue( path, out var content ) )
                {
                    book.ImportWarnings.Add( ErrorText.Format( ErrorText.MissingSpineDocument, path ) );
                    continue;
                }
                if ( ( ( string? ) resource.Attribute( MarkupAttributes.MediaType ) ) is not ( "application/xhtml+xml" or "text/html" ) )
                    continue;
                await book.AddDocumentAsync( path, Decode( content ), ct );
            }
            if ( book.Documents.Count == 0 )
            {
                throw new InvalidDataException( ErrorText.EPUBHasNoReadableXHTMLDocumentsInItsSpine );
            }

            foreach ( var item in manifest.Values )
            {
                if ( ( ( string? ) item.Attribute( MarkupAttributes.MediaType ) ) is not ( "application/xhtml+xml" or "text/html" ) )
                    continue;
                var path = ResolvePath( book.PackagePath, ( string? ) item.Attribute( MarkupAttributes.Href ) ?? "" );
                if ( !seen.Add( path ) || !book.Resources.TryGetValue( path, out var content ) )
                    continue;
                await book.AddDocumentAsync( path, Decode( content ), ct, false );
            }
        }
        else
        {
            if ( !new[] { ".html", ".htm", ".xhtml" }.Contains( System.IO.Path.GetExtension( name ).ToLowerInvariant() ) )
            {
                throw new InvalidDataException( ErrorText.ChooseAnEPUBHTMLOrXHTMLFile );
            }

            book.Resources[ name ] = book.OriginalContent;
            await book.AddDocumentAsync( name, Decode( book.OriginalContent ), ct );
            if ( loadLocalAssets && sourcePath is not null )
            {
                await book.LoadHtmlAssetsAsync( sourcePath, ct );
            }

            var title = book.Documents[ 0 ].Dom.Title;
            if ( !string.IsNullOrWhiteSpace( title ) )
            {
                book.Metadata.Add( new MetadataItem( "title", title, "HTML title" ) );
            }

            foreach ( var meta in book.Documents[ 0 ].Dom.QuerySelectorAll( "meta[name]" ) )
            {
                book.Metadata.Add( new MetadataItem( meta.GetAttribute( MarkupAttributes.Name )!, meta.GetAttribute( MarkupAttributes.Content ) ?? "", "HTML meta" ) );
            }
        }
        book.AttachStyles( ct );
        return book;
    }

    private async Task AddDocumentAsync( string path, string html, CancellationToken ct, bool inSpine = true )
    {
        var context = BrowsingContext.New( Configuration.Default.WithCss() ); // No loader: never performs network requests.
        var dom = await context.OpenAsync( r => r.Content( html ).Header( "Content-Type", "text/html; charset=utf-8" ).Address( "https://bookproof.invalid/" + path ), ct );
        ( inSpine ? Documents : AuxiliaryDocuments ).Add( new ContentDocument
        {
            Path = path,
            OriginalHtml = html,
            Dom = dom
        } );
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
        foreach ( var link in document.Dom.QuerySelectorAll( "link[rel~='stylesheet'][href]" ) )
        {
            ct.ThrowIfCancellationRequested();
            var href = link.GetAttribute( MarkupAttributes.Href )!;
            if ( IsRemote( href ) )
                continue;
            var path = ResolvePath( document.Path, href );
            if ( !resources.TryGetValue( path, out var bytes ) )
                continue;
            if ( document.Dom.QuerySelectorAll( "style[data-bookproof-injected]" ).Any( element => element.GetAttribute( MarkupAttributes.DataBookproofInjected ) == path ) )
                continue;
            var style = document.Dom.CreateElement( HtmlTags.Style );
            style.SetAttribute( MarkupAttributes.DataBookproofInjected, path );
            style.TextContent = Decode( bytes );
            document.Dom.Head?.AppendChild( style );
        }
    }

    private async Task LoadHtmlAssetsAsync( string sourcePath, CancellationToken ct )
    {
        var root = System.IO.Path.GetDirectoryName( System.IO.Path.GetFullPath( sourcePath ) )!;
        foreach ( var element in Documents[ 0 ].Dom.QuerySelectorAll( "link[href],img[src]" ) )
        {
            var href = element.GetAttribute( element.LocalName == HtmlTags.Link ? "href" : "src" ) ?? "";
            if ( IsRemote( href ) || href.StartsWith( "data:", StringComparison.OrdinalIgnoreCase ) )
                continue;
            var key = ResolvePath( Name, href );
            var full = System.IO.Path.GetFullPath( System.IO.Path.Combine( root, key.Replace( '/', System.IO.Path.DirectorySeparatorChar ) ) );
            if ( !full.StartsWith( root + System.IO.Path.DirectorySeparatorChar, StringComparison.Ordinal ) )
                continue;
            if ( File.Exists( full ) && new FileInfo( full ).Length < MaxFileSize )
            {
                Resources[ key ] = ImmutableCollectionsMarshal.AsImmutableArray( await File.ReadAllBytesAsync( full, ct ) );
            }
        }
    }

    public Task<byte[]> ExportBytesAsync( CancellationToken ct = default ) => BookSnapshot.Capture( this, ct: ct ).ExportAsync( ct );

    // These readers never expose or mutate immutable backing storage.
    private static byte[] Storage( ImmutableArray<byte> bytes ) => ImmutableCollectionsMarshal.AsArray( bytes )
        ?? throw new ArgumentException( ErrorText.ResourceContentMustBeInitialized, nameof( bytes ) );

    public static XDocument ReadXml( ImmutableArray<byte> bytes ) => ReadXml( Storage( bytes ) );

    public static string Decode( ImmutableArray<byte> bytes ) => Decode( Storage( bytes ) );

    public static string SourceEncodingName( ImmutableArray<byte> bytes ) => SourceEncodingName( Storage( bytes ) );

    public static XDocument ReadXml( byte[] bytes )
    {
        using var reader = XmlReader.Create( new MemoryStream( bytes ), new XmlReaderSettings
        {
            DtdProcessing = DtdProcessing.Prohibit,
            XmlResolver = null
        } );
        return XDocument.Load( reader, LoadOptions.PreserveWhitespace );
    }

    public static string Decode( byte[] bytes )
    {
        using var reader = SourceReader( bytes );
        return reader.ReadToEnd();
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
        var header = Encoding.Latin1.GetString( bytes.AsSpan( 0, Math.Min( 4096, bytes.Length ) ) );
        var declaration = Regex.Match( header, "(?:encoding\\s*=\\s*['\"]|charset\\s*=\\s*['\"]?)([a-zA-Z0-9_-]+)", RegexOptions.IgnoreCase );
        var encoding = declaration.Success ? Encoding.GetEncoding( declaration.Groups[ 1 ].Value, EncoderFallback.ExceptionFallback, DecoderFallback.ExceptionFallback ) : new UTF8Encoding( false, true );
        return new StreamReader( new MemoryStream( bytes ), encoding, true );
    }

    public static bool IsRemote( string value ) => value.StartsWith( "//" ) || ( Uri.TryCreate( value, UriKind.Absolute, out var uri ) && uri.Scheme is not "data" );

    public static string ResolvePath( string from, string href )
    {
        var path = Uri.UnescapeDataString( href.Split( '#' )[ 0 ].Split( '?' )[ 0 ] );
        return NormalizePath( ( from.Contains( '/' ) ? from[ .. ( from.LastIndexOf( '/' ) + 1 ) ] : "" ) + path );
    }

    public static string NormalizePath( string path )
    {
        if ( path.Contains( '\\' ) || path.StartsWith( '/' ) )
        {
            throw new InvalidDataException( ErrorText.InvalidAbsoluteEPUBPath );
        }

        var parts = new List<string>();
        foreach ( var part in path.Split( '/' ) )
        {
            if ( part is "" or "." )
                continue;
            if ( part == ".." )
            {
                if ( parts.Count == 0 )
                {
                    throw new InvalidDataException( ErrorText.ResourcePathEscapesTheBook );
                }

                parts.RemoveAt( parts.Count - 1 );
            }
            else
            {
                parts.Add( part );
            }
        }
        return string.Join( '/', parts );
    }
}

public sealed record MetadataItem( string Name, string Value, string Attributes, string? Property = null )
{
    public string Key => Property is null ? Name : Name + ":" + Property;
}
