using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using AngleSharp.Html.Parser;

namespace Vipl.BookProof.Core;

public enum SourceLandmarkKind
{
    Element, Heading, PrintedPage
}

public sealed record SourceLandmark( string Label, string? Id, int Offset, int Line )
{
    public SourceLandmarkKind Kind { get; init; }
    public string? PrintedLabel { get; init; }
}

public sealed partial class Book
{
    [ GeneratedRegex( @"(<meta\b[^>]*\bcharset\s*=\s*['""]?)[a-zA-Z0-9_-]+", RegexOptions.IgnoreCase ) ]
    private static partial Regex MetaCharset();

    [ GeneratedRegex( @"\s+" ) ]
    private static partial Regex LandmarkWhitespace();

    public string GetDocumentSource( string path ) => FindDocument( path )?.Serialize()
        ?? throw new BookOperationRefusedException( ErrorText.SelectAnHTMLXHTMLContentDocument );

    public string GetResourceSource( string path ) => FindDocument( path )?.Serialize() ?? Decode( Resources[ path ] );

    internal async Task<Book> ApplyTextSourcesAsync( IEnumerable<TextResourceEdit> edits, CancellationToken ct )
    {
        var reload = false;
        var reloadMetadata = false;
        foreach ( var edit in edits )
        {
            ct.ThrowIfCancellationRequested();
            try
            {
                if ( FindDocument( edit.Path ) is not null )
                {
                    await ReplaceDocumentSourceAsync( edit.Path, edit.Source, ct ).ConfigureAwait( false );
                    continue;
                }
                var resource = GetResource( edit.Path );
                if ( !IsEpub || !resource.IsText )
                {
                    throw new InvalidDataException( ErrorText.Format( ErrorText.ThisResourceIsReadOnly, edit.Path ) );
                }
                var syntax = ResourceSource.SyntaxFor( resource );
                if ( ResourceSource.Diagnose( edit.Source, syntax ) is { } diagnostic )
                {
                    throw new InvalidDataException( ErrorText.Format( ErrorText.LineColumn, diagnostic.Line, diagnostic.Column, diagnostic.Message ) );
                }
                var source = syntax == ResourceSyntax.Xml ? XmlSyntax.NormalizeEncoding( edit.Source ) : edit.Source;
                if ( Encoding.UTF8.GetByteCount( source ) > MaximumResourceBytes )
                {
                    throw new InvalidDataException( ErrorText.DocumentExceedsThe64MiBLimit );
                }
                Resources[ edit.Path ] = [ .. Encoding.UTF8.GetBytes( source ) ];
                reload = true;
                reloadMetadata |= edit.Path == PackagePath || edit.Path == EpubFormat.ContainerPath;
            }
            catch ( Exception error ) when ( error is System.Xml.XmlException or InvalidDataException )
            {
                throw new InvalidDataException( ErrorText.Format( ErrorText.Message, edit.Path, error.Message ), error );
            }
        }
        return reload ? await BookSnapshot.Capture( this, ct ).RestoreAsync( preserveMetadata: !reloadMetadata, ct ).ConfigureAwait( false ) : this;
    }

    /// <summary>Replace one document only after parsing succeeds. Other archive resources stay byte-identical.</summary>
    public async Task ReplaceDocumentSourceAsync( string path, string source, CancellationToken ct = default )
    {
        var previous = FindDocument( path )
            ?? throw new BookOperationRefusedException( ErrorText.OnlyHTMLXHTMLContentDocumentsCanBeEdited );
        if ( Encoding.UTF8.GetByteCount( source ) > MaximumResourceBytes )
        {
            throw new InvalidDataException( ErrorText.DocumentExceedsThe64MiBLimit );
        }

        if ( IsEpub )
        {
            // Ignore external DTDs without fetching them, but require well-formed XHTML.
            using var reader = SourceText.ReadXml( source );
            var xml = XDocument.Load( reader );
            if ( xml.Root?.Name != XName.Get( HtmlTags.Html, XmlNamespaces.Xhtml ) )
            {
                throw new InvalidDataException( ErrorText.AnEPUBContentDocumentMustHaveAnHtmlRoot );
            }
        }
        // The editor buffer is Unicode; its exported bytes are always UTF-8.
        source = XmlSyntax.NormalizeEncoding( source );
        source = MetaCharset().Replace( source, "${1}utf-8" );
        var replacement = await ParseContentAsync( path, source, ct ).ConfigureAwait( false );
        AttachStyles( replacement, ct );
        ct.ThrowIfCancellationRequested();
        var documents = _documents.Contains( previous ) ? _documents : _auxiliaryDocuments;
        documents[ documents.IndexOf( previous ) ] = replacement;
        Resources[ path ] = [ .. Encoding.UTF8.GetBytes( source ) ];
    }

    private const int OutlineExcerptLength = 80;

    /// <summary>Parse source references rather than searching for heading text or duplicate identifiers.</summary>
    public static IReadOnlyList<SourceLandmark> GetSourceOutline( string source )
    {
        using var dom = new HtmlParser( new HtmlParserOptions
        {
            IsKeepingSourceReferences = true
        } ).ParseDocument( source );
        return dom.All
            .Where( e => e.SourceReference is not null && ( !string.IsNullOrEmpty( e.Id ) || Semantics.IsPage( e ) || HtmlGrammar.Headings.Contains( e.LocalName ) ) )
            .Select( e =>
            {
                var text = LandmarkWhitespace().Replace( e.TextContent, " " ).Trim();
                if ( Semantics.IsPage( e ) )
                {
                    return new SourceLandmark( ErrorText.Format( ErrorText.EpubPageLandmark, Semantics.PageLabel( e ) ) + ( !string.IsNullOrEmpty( e.Id ) ? ErrorText.Format( ErrorText.LandmarkIdSuffix, e.Id ) : "" ),
                        string.IsNullOrEmpty( e.Id ) ? null : e.Id,
                        e.SourceReference!.Position.Index,
                        e.SourceReference.Position.Line )
                    {
                        Kind = SourceLandmarkKind.PrintedPage,
                        PrintedLabel = Semantics.PageLabel( e )
                    };
                }

                return new SourceLandmark( e.LocalName + ( !string.IsNullOrEmpty( e.Id ) ? " #" + e.Id : "" ) + " · " + text[ .. Math.Min( OutlineExcerptLength, text.Length ) ],
                    string.IsNullOrEmpty( e.Id ) ? null : e.Id,
                    e.SourceReference!.Position.Index,
                    e.SourceReference.Position.Line )
                {
                    Kind = HtmlGrammar.Headings.Contains( e.LocalName ) ? SourceLandmarkKind.Heading : SourceLandmarkKind.Element
                };
            } )
            .ToList();
    }
}
