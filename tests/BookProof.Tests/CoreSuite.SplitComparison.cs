using System.IO.Compression;
using System.Text;

namespace Vipl.BookProof.Tests;

internal sealed partial class CoreSuite
{
    /// <summary>An EPUB whose spine holds the given chapters, each an XHTML body.</summary>
    private static async Task<Book> ChapterBook( params ( string Path, string Body )[] chapters )
    {
        using var memory = new MemoryStream();
        using ( var zip = new ZipArchive( memory, ZipArchiveMode.Create, true ) )
        {
            var items = string.Concat( chapters.Select( ( chapter, index ) => $"<item id='c{index}' href='{chapter.Path}' media-type='application/xhtml+xml'/>" ) );
            var spine = string.Concat( chapters.Select( ( _, index ) => $"<itemref idref='c{index}'/>" ) );
            var files = new Dictionary<string, string>
            {
                [ "mimetype" ] = "application/epub+zip",
                [ "META-INF/container.xml" ] = "<container><rootfiles><rootfile full-path='package.opf'/></rootfiles></container>",
                [ "package.opf" ] = $"<package xmlns='http://www.idpf.org/2007/opf' version='3.0'><metadata/><manifest>{items}</manifest><spine>{spine}</spine></package>"
            };
            foreach ( var ( path, body ) in chapters )
            {
                files[ path ] = $"<html xmlns='http://www.w3.org/1999/xhtml'><head><title>{path}</title></head><body>\n{body}\n</body></html>";
            }

            foreach ( var ( path, text ) in files )
            {
                using var output = zip.CreateEntry( path ).Open();
                output.Write( Encoding.UTF8.GetBytes( text ) );
            }
        }

        return await Book.LoadBytesAsync( "chapters.epub", memory.ToArray() );
    }

    private async Task SplitComparison()
    {
        await Test( "Differently named and split chapters keep the semantic comparison exact while the source comparison lists each file in reading order",
            async () =>
        {
            var whole = await ChapterBook( ( "one.xhtml", "<h1>Title</h1>\n<p>First paragraph.</p>\n<p>Second paragraph.</p>" ) );
            var split = await ChapterBook( ( "part-1.xhtml", "<h1>Title</h1>\n<p>First paragraph.</p>" ), ( "part-2.xhtml", "<p>Second paragraph.</p>" ) );
            Check( Compare( whole, split ).Changes.Count == 0, "Splitting and renaming a chapter created semantic changes" );

            var edited = await ChapterBook( ( "part-1.xhtml", "<h1>Title</h1>\n<p>First paragraph.</p>" ), ( "part-2.xhtml", "<p>Second paragraf.</p>" ) );
            var comparison = Compare( whole, edited );
            Check( comparison.Changes.Count == 1 && comparison.After.BlockAt( comparison.Changes[ 0 ].AfterStart )?.Document == "part-2.xhtml",
                "A change in a split chapter was not found once, in its own file" );

            var files = SourceComparison.Compare( whole, edited );
            Check( files.Select( file => ( file.BeforePath, file.AfterPath ) ).SequenceEqual( new ( string?, string? )[] { ( "one.xhtml", "part-1.xhtml" ), ( null, "part-2.xhtml" ) } ),
                "The source comparison did not list the split files by reading order: " + string.Join( ", ", files.Select( file => file.Path ) ) );
        } );
    }
}
