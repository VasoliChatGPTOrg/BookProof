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
        foreach ( var item in clone.QuerySelectorAll( HtmlGrammar.InjectedDecoration ) )
        {
            item.Remove();
        }

        foreach ( var meta in clone.QuerySelectorAll( HtmlGrammar.CharsetMetadata ) )
        {
            meta.SetAttribute( MarkupAttributes.Charset, "utf-8" );
        }

        foreach ( var meta in clone.QuerySelectorAll( HtmlGrammar.HttpEquivMetadata ) )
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

    public byte[] OriginalBytes
    {
        get => OriginalContent.ToArray();
        init => OriginalContent = [ .. value ];
    }

    public ImmutableArray<byte> OriginalContent { get; private init; } = [];
    public ResourceMap Resources { get; private init; } = new();
    public List<ContentDocument> Documents { get; } = [];
    public List<ContentDocument> AuxiliaryDocuments { get; } = [];

    public IEnumerable<ContentDocument> AllDocuments => Documents.Concat( AuxiliaryDocuments );

    public List<MetadataItem> Metadata { get; } = [];
    public List<string> ImportWarnings { get; } = [];

    public string Title => Metadata.FirstOrDefault( x => x.Name == "title" )?.Value ?? Documents.FirstOrDefault()?.Title ?? Name;

    public string? PackagePath { get; private set; }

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
        foreach ( var link in document.Dom.QuerySelectorAll( HtmlGrammar.StylesheetLinks ) )
        {
            ct.ThrowIfCancellationRequested();
            var href = link.GetAttribute( MarkupAttributes.Href )!;
            if ( IsRemote( href ) )
                continue;
            var path = ResolvePath( document.Path, href );
            if ( !resources.TryGetValue( path, out var bytes ) )
                continue;
            if ( document.Dom.QuerySelectorAll( HtmlGrammar.InjectedStyles ).Any( element => element.GetAttribute( MarkupAttributes.DataBookproofInjected ) == path ) )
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
        foreach ( var element in Documents[ 0 ].Dom.QuerySelectorAll( HtmlGrammar.StandaloneAssets ) )
        {
            var href = element.GetAttribute( element.LocalName == HtmlTags.Link ? MarkupAttributes.Href : MarkupAttributes.Src ) ?? "";
            if ( IsRemote( href ) || href.StartsWith( "data:", StringComparison.OrdinalIgnoreCase ) )
                continue;
            var key = ResolvePath( Name, href );
            var full = System.IO.Path.GetFullPath( System.IO.Path.Combine( root, key.Replace( '/', System.IO.Path.DirectorySeparatorChar ) ) );
            if ( !full.StartsWith( root + System.IO.Path.DirectorySeparatorChar, StringComparison.Ordinal ) )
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
