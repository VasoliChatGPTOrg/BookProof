namespace Vipl.BookProof.Tests;

internal sealed partial class CoreSuite
{
    /// <summary>The book named <paramref name="name"/> loaded from an EPUB archive that holds <paramref name="files"/> as UTF-8 text, in order.</summary>
    private static async Task<Book> ArchiveBook( string name, IEnumerable<KeyValuePair<string, string>> files )
    {
        using var memory = new MemoryStream();
        using ( var zip = new ZipArchive( memory, ZipArchiveMode.Create, true ) )
        {
            foreach ( var ( path, text ) in files )
            {
                using var output = zip.CreateEntry( path ).Open();
                output.Write( Encoding.UTF8.GetBytes( text ) );
            }
        }

        return await Book.LoadBytesAsync( name, memory.ToArray() );
    }

    /// <summary>
    /// A book whose spine lists the <paramref name="spine"/> content documents in that order. The manifest also lists the
    /// <paramref name="outside"/> documents, which the spine leaves out, each with its manifest properties, such as
    /// <c>nav</c> for the navigation document.
    /// </summary>
    private static Task<Book> SpineBook( string name, IReadOnlyList<( string Path, string Source )> spine, params ( string Path, string Source, string? Properties )[] outside )
    {
        var items = spine.Select( ( document, index ) => $"<item id='c{index}' href='{document.Path}' media-type='application/xhtml+xml'/>" )
            .Concat( outside.Select( ( document, index ) => $"<item id='o{index}' href='{document.Path}' media-type='application/xhtml+xml'{( document.Properties is null ? "" : $" properties='{document.Properties}'" )}/>" ) );
        var order = spine.Select( ( _, index ) => $"<itemref idref='c{index}'/>" );
        var files = new Dictionary<string, string>
        {
            [ "mimetype" ] = "application/epub+zip",
            [ "META-INF/container.xml" ] = "<container><rootfiles><rootfile full-path='package.opf'/></rootfiles></container>",
            [ "package.opf" ] = $"<package xmlns='http://www.idpf.org/2007/opf' version='3.0'><metadata/><manifest>{string.Concat( items )}</manifest><spine>{string.Concat( order )}</spine></package>"
        };
        foreach ( var ( path, source ) in spine.Concat( outside.Select( document => ( document.Path, document.Source ) ) ) )
        {
            files[ path ] = source;
        }

        return ArchiveBook( name, files );
    }
}
