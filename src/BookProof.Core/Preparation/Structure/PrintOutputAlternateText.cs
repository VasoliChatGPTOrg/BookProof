namespace Vipl.BookProof.Core;

/// <summary>
/// Gives images without alternate text in the output copy the description their own file states (#690, transferred from
/// #453 <c>altFromMetadata</c>: "no fabricated alt text"). An image whose file states nothing keeps its empty or missing
/// <c>alt</c>; the book itself stays as it is.
/// </summary>
public static class PrintOutputAlternateText
{
    /// <summary>The profile setting that asks for it.</summary>
    public const string SettingKey = "altFromMetadata";

    /// <summary>The output copy with stated descriptions as alternate text, and how many images received one.</summary>
    public static ( BookSnapshot Book, int Changed ) Apply( BookSnapshot book, PrintProfile profile, CancellationToken ct = default )
    {
        ArgumentNullException.ThrowIfNull( book );
        ArgumentNullException.ThrowIfNull( profile );
        if ( !PrintProfiles.Value( profile, SettingKey ).Flag )
            return ( book, 0 );

        var descriptions = new Dictionary<string, string?>( StringComparer.Ordinal );
        var written = new Dictionary<string, string>( StringComparer.Ordinal );
        var count = 0;
        foreach ( var path in book.ReadingOrder.Distinct( StringComparer.Ordinal ) )
        {
            ct.ThrowIfCancellationRequested();
            if ( !book.TryGetResource( path, out var bytes ) || PrintOutputStructure.Decoded( bytes ) is not { } source )
                continue;
            var edits = SourceXml.Read( source, ct )
                .Where( element => element.Local == HtmlTags.Image && element.Namespace == XmlNamespaces.Xhtml
                    && string.IsNullOrWhiteSpace( element.Attribute( MarkupAttributes.Alt, "" ) ) )
                .Select( element => ( element, Description: Description( book, path, element, descriptions ) ) )
                .Where( image => image.Description is not null )
                .Select( image => SourceAttributes.Set( source, image.element, MarkupAttributes.Alt, image.Description, "" ) )
                .OfType<SourceCleanupChange>()
                .Select( change => ( change.Start, change.Length, change.After ) )
                .ToList();
            if ( edits.Count == 0 )
                continue;
            count += edits.Count;
            written[ path ] = SourceText.ApplyEdits( source, edits, ct );
        }

        return ( written.Count == 0 ? book : book.WithDocuments( written ), count );
    }

    // Each image file is read once however often the book shows it.
    private static string? Description( BookSnapshot book, string document, SourceElement image, Dictionary<string, string?> read )
    {
        var source = image.Attribute( MarkupAttributes.Src, "" );
        if ( string.IsNullOrWhiteSpace( source ) || Book.IsRemote( source ) || source.StartsWith( "data:", StringComparison.OrdinalIgnoreCase ) )
            return null;
        string path;
        try
        {
            path = Book.ResolvePath( document, source );
        }
        catch ( InvalidDataException )
        {
            return null;
        }

        if ( !read.TryGetValue( path, out var description ) )
        {
            description = book.TryGetResource( path, out var bytes ) ? ImageDescription.Read( bytes.AsSpan() ) : null;
            read[ path ] = description;
        }

        return description;
    }
}
