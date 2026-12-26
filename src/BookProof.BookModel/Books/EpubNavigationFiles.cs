namespace Vipl.BookProof.BookModel;

/// <summary>Locates package navigation files for snapshots, protected-resource checks and optional editors.</summary>
public static class EpubNavigationFiles
{
    private const string NavigationProperty = "nav";
    private const string NcxSpineAttribute = "toc";

    /// <summary>The navigation document named by the package manifest, or null when the book has none.</summary>
    public static string? NavigationPath( Book book )
    {
        if ( !book.IsEpub || book.PackagePath is not { } package )
            return null;
        var item = EpubFormat.PackageChildren( Book.ReadXml( book.Resources[ package ] ), EpubElements.Manifest )
            .FirstOrDefault( entry => NoteSemantics.HasType( ( string? ) entry.Attribute( MarkupAttributes.Properties ), NavigationProperty ) );
        if ( ( string? ) item?.Attribute( MarkupAttributes.Href ) is not { Length: > 0 } href || Book.IsRemote( href ) )
            return null;
        var path = Book.ResolvePath( package, href );
        return book.FindDocument( path ) is null ? null : path;
    }

    /// <summary>
    /// The EPUB 2 NCX the package names (#589): the manifest item the spine's <c>toc</c> attribute names, or else the one
    /// manifest item of the NCX media type; null when the book has none or it is not in the book.
    /// </summary>
    public static string? NcxPath( Book book )
    {
        if ( !book.IsEpub || book.PackagePath is not { } package )
            return null;

        var document = Book.ReadXml( book.Resources[ package ] );
        var manifest = EpubFormat.PackageChildren( document, EpubElements.Manifest ).ToArray();
        var named = ( string? ) document.Descendants().FirstOrDefault( element => element.Name.LocalName == EpubElements.Spine )?.Attribute( NcxSpineAttribute );
        var mediaType = EpubFormat.MediaTypeFor( EpubFormat.NcxExtension );
        var item = manifest.FirstOrDefault( entry => named is not null && ( string? ) entry.Attribute( MarkupAttributes.Id ) == named )
                   ?? manifest.FirstOrDefault( entry => ( string? ) entry.Attribute( MarkupAttributes.MediaType ) == mediaType );
        if ( ( string? ) item?.Attribute( MarkupAttributes.Href ) is not { Length: > 0 } href || Book.IsRemote( href ) )
            return null;

        try
        {
            var path = Book.ResolvePath( package, href );
            return book.Resources.ContainsKey( path ) ? path : null;
        }
        catch ( InvalidDataException )
        {
            return null;
        }
    }
}
