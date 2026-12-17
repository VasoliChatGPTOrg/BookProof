namespace Vipl.BookProof.RichContent;

public static class BookImages
{
    private const string ImportedDirectory = "images/";
    private const string ManifestIdStem = "bookproof-image";

    public static bool IsRegistered( Book book, string path ) => BookAssets.IsRegistered( book, path );

    internal static string Import( Book book, ImageAsset asset )
    {
        var directory = book.PackagePath is { } package && package.Contains( '/' ) ? package[ .. ( package.LastIndexOf( '/' ) + 1 ) ] : "";
        var basename = Path.GetFileNameWithoutExtension( asset.Name );
        var extension = Path.GetExtension( asset.Name );
        var path = directory + ImportedDirectory + asset.Name;
        var suffix = 2;
        while ( book.Resources.Keys.Contains( path, StringComparer.OrdinalIgnoreCase ) || BookAssets.IsRegistered( book, path ) )
        {
            path = directory + ImportedDirectory + basename + "-" + suffix ++ + extension;
        }
        path = Book.NormalizePath( path );
        book.Resources[ path ] = asset.Bytes;
        BookAssets.Register( book, path, asset.MediaType, ManifestIdStem );
        return path;
    }

    internal static BookResource Register( Book book, string path )
    {
        var resource = book.FindResource( path );
        if ( resource is not { Group: ResourceGroup.Images } || Book.NormalizePath( path ) != path )
        {
            throw new InvalidDataException( RichContentText.ChooseAnImageInThisBook );
        }
        BookAssets.Register( book, path, resource.MediaType, ManifestIdStem );
        return resource;
    }
}
