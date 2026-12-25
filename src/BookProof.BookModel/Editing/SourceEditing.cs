using System.Text;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;
using Vipl.BookProof.BookModel.Localization;

namespace Vipl.BookProof.BookModel;

public sealed partial class Book
{
    [ GeneratedRegex( @"(<meta\b[^>]*\bcharset\s*=\s*['""]?)[a-zA-Z0-9_-]+", RegexOptions.IgnoreCase ) ]
    private static partial Regex MetaCharset();

    public string GetDocumentSource( string path ) => FindDocument( path )?.Serialize()
        ?? throw new BookOperationRefusedException( BookModelErrors.SelectAnHTMLXHTMLContentDocument );

    public string GetResourceSource( string path ) => FindDocument( path )?.Serialize() ?? Decode( Resources[ path ] );

    public async Task<Book> ApplyTextSourcesAsync( IEnumerable<TextResourceEdit> edits, CancellationToken ct )
    {
        var fonts = ObfuscatedFontEdits.Capture( this );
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
                    throw new InvalidDataException( ErrorText.Format( BookModelErrors.ThisResourceIsReadOnly, edit.Path ) );
                }
                var syntax = ResourceSource.SyntaxFor( resource );
                if ( ResourceSource.Diagnose( edit.Source, syntax ) is { } diagnostic )
                {
                    throw new InvalidDataException( ErrorText.Format( BookModelErrors.LineColumn, diagnostic.Line, diagnostic.Column, diagnostic.Message ) );
                }
                var source = syntax == ResourceSyntax.Xml ? XmlSyntax.NormalizeEncoding( edit.Source ) : edit.Source;
                if ( Encoding.UTF8.GetByteCount( source ) > MaximumResourceBytes )
                {
                    throw new InvalidDataException( BookModelErrors.DocumentExceedsThe64MiBLimit );
                }
                Resources[ edit.Path ] = [ .. Encoding.UTF8.GetBytes( source ) ];
                reload = true;
                reloadMetadata |= edit.Path == PackagePath || edit.Path == EpubFormat.ContainerPath;
            }
            catch ( Exception error ) when ( error is XmlException or InvalidDataException )
            {
                throw new InvalidDataException( ErrorText.Format( BookModelErrors.Message, edit.Path, FailureReason.Of( error ) ), error );
            }
        }
        if ( !reload )
            return this;

        var restored = await BookSnapshot.Capture( this, ct ).RestoreAsync( preserveMetadata: !reloadMetadata, ct ).ConfigureAwait( false );
        fonts?.KeepIn( restored );
        return restored;
    }

    /// <summary>Replace one document only after parsing succeeds. Other archive resources stay byte-identical.</summary>
    public async Task ReplaceDocumentSourceAsync( string path, string source, CancellationToken ct = default )
    {
        var previous = FindDocument( path )
            ?? throw new BookOperationRefusedException( BookModelErrors.OnlyHTMLXHTMLContentDocumentsCanBeEdited );
        if ( Encoding.UTF8.GetByteCount( source ) > MaximumResourceBytes )
        {
            throw new InvalidDataException( BookModelErrors.DocumentExceedsThe64MiBLimit );
        }

        if ( IsEpub )
        {
            // Ignore external DTDs without fetching them, but require well-formed XHTML.
            using var reader = SourceText.ReadXml( source );
            var xml = XDocument.Load( reader );
            if ( xml.Root?.Name != XName.Get( HtmlTags.Html, XmlNamespaces.Xhtml ) )
            {
                throw new InvalidDataException( BookModelErrors.AnEPUBContentDocumentMustHaveAnHtmlRoot );
            }
        }
        // The editor buffer is Unicode; its exported bytes are always UTF-8.
        source = XmlSyntax.NormalizeEncoding( source );
        source = MetaCharset().Replace( source, "${1}utf-8" );
        var replacement = await ParseContentAsync( path, source, ct );
        AttachStyles( replacement, ct );
        ct.ThrowIfCancellationRequested();
        var documents = _documents.Contains( previous ) ? _documents : _auxiliaryDocuments;
        documents[ documents.IndexOf( previous ) ] = replacement;
        Resources[ path ] = [ .. Encoding.UTF8.GetBytes( source ) ];
    }
}
