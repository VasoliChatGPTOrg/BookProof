using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using AngleSharp;
using AngleSharp.Html.Parser;

namespace BookProof.Core;

public enum SourceLandmarkKind
{
    Element, Heading, PrintedPage
}
public sealed record SourceLandmark( string Label, string? Id, int Offset, int Line )
{
    public SourceLandmarkKind Kind
    {
        get; init;
    }
    public string? PrintedLabel
    {
        get; init;
    }
}

public sealed partial class Book
{
    public string GetDocumentSource( string path )=>AllDocuments.FirstOrDefault( x=>x.Path == path )?.Serialize( )
        ?? throw new InvalidOperationException( "Select an HTML/XHTML content document." );

    /// <summary>Replace one document only after parsing succeeds. Other archive resources stay byte-identical.</summary>
    public async Task ReplaceDocumentSourceAsync( string path, string source, CancellationToken ct = default )
    {
        var previous = AllDocuments.FirstOrDefault( x=>x.Path == path )
            ?? throw new InvalidOperationException( "Only HTML/XHTML content documents can be edited." );
        if ( Encoding.UTF8.GetByteCount( source ) > MaxFileSize )
        {
            throw new InvalidDataException( "Document exceeds the 64 MiB limit." );
        }

        if ( IsEpub )
        {
            // Ignore external DTDs without fetching them, but require well-formed XHTML.
            using var reader = SourceText.ReadXml( source );
            var xml = XDocument.Load( reader );
            if ( xml.Root?.Name != XName.Get( "html", "http://www.w3.org/1999/xhtml" ) )
            {
                throw new InvalidDataException( "An EPUB content document must have an html root in the XHTML namespace." );
            }
        }
        // The editor buffer is Unicode; its exported bytes are always UTF-8.
        source = Regex.Replace( source, @"(<\?xml\b[^>]*\bencoding\s*=\s*['""])[^'""]+", "${1}utf-8", RegexOptions.IgnoreCase );
        source = Regex.Replace( source, @"(<meta\b[^>]*\bcharset\s*=\s*['""]?)[a-zA-Z0-9_-]+", "${1}utf-8", RegexOptions.IgnoreCase );
        var context = BrowsingContext.New( Configuration.Default.WithCss( ) );
        var dom = await context.OpenAsync( r=>r.Content( source ).Header( "Content-Type", "text/html; charset=utf-8" ).Address( "https://bookproof.invalid/" + path ), ct );
        var replacement = new ContentDocument
        {
            Path = path,
            OriginalHtml = source,
            Dom = dom
        };
        // Attach styles on a staging book, so cancellation or parse failure cannot partially change the book.
        var staging = new Book
        {
            Name = Name,
            IsEpub = IsEpub,
            OriginalBytes = [ ]
        };
        foreach ( var pair in Resources )
        {
            staging.Resources.Add( pair.Key, pair.Value );
        }

        staging.Documents.Add( replacement );
        await staging.AttachStylesAsync( ct );
        ct.ThrowIfCancellationRequested( );
        var documents = Documents.Contains( previous ) ? Documents:AuxiliaryDocuments;
        documents[ documents.IndexOf( previous ) ] = replacement;
        Resources[ path ] = Encoding.UTF8.GetBytes( source );
    }

    /// <summary>Parse source references rather than searching for heading text or duplicate identifiers.</summary>
    public static IReadOnlyList<SourceLandmark> GetSourceOutline( string source )
    {
        using var dom = new HtmlParser( new HtmlParserOptions
        {
            IsKeepingSourceReferences = true
        } ).ParseDocument( source );
        return dom.All.Where( e=>e.SourceReference != null && ( ! string.IsNullOrEmpty( e.Id ) || Semantics.IsPage( e ) || Regex.IsMatch( e.LocalName, "^h[1-6]$" ) ) )
            .Select( e=>
            {
                var text = Regex.Replace( e.TextContent, @"\s+", " " ).Trim( );
                if ( Semantics.IsPage( e ) )
                    return new SourceLandmark( "EPUB page " + Semantics.PageLabel( e ) + ( ! string.IsNullOrEmpty( e.Id ) ? " · #" + e.Id:"" ),
string.IsNullOrEmpty( e.Id ) ? null:e.Id,
e.SourceReference !.Position.Index,
e.SourceReference.Position.Line )
                    {
                        Kind = SourceLandmarkKind.PrintedPage,
                        PrintedLabel = Semantics.PageLabel( e )
                    };
                return new SourceLandmark( e.LocalName + ( ! string.IsNullOrEmpty( e.Id ) ? " #" + e.Id:"" ) + " · " + text[ .. Math.Min( 80, text.Length ) ],
                    string.IsNullOrEmpty( e.Id ) ? null:e.Id,
e.SourceReference !.Position.Index,
e.SourceReference.Position.Line )
                {
                    Kind = Regex.IsMatch( e.LocalName, "^h[1-6]$" ) ? SourceLandmarkKind.Heading:SourceLandmarkKind.Element
                };
            } )
            .ToList( );
    }
}
