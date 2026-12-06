namespace Vipl.BookProof.Tests;

internal sealed partial class CoreSuite
{
    /// <summary>An EPUB whose spine holds the given chapters, each an XHTML body.</summary>
    private static Task<Book> ChapterBook( params ( string Path, string Body )[] chapters ) => SpineBook( "chapters.epub",
        [ .. chapters.Select( chapter => ( chapter.Path, $"<html xmlns='http://www.w3.org/1999/xhtml'><head><title>{chapter.Path}</title></head><body>\n{chapter.Body}\n</body></html>" ) ) ] );

    private async Task SplitComparison()
    {
        await Test( "Differently named and split chapters keep the semantic comparison exact while the source comparison lists each file in reading order",
            async () =>
            {
                var whole = await ChapterBook( ( "one.xhtml", "<h1>Title</h1>\n<p>First paragraph.</p>\n<p>Second paragraph.</p>" ) ).ConfigureAwait( false );
                var split = await ChapterBook( ( "part-1.xhtml", "<h1>Title</h1>\n<p>First paragraph.</p>" ), ( "part-2.xhtml", "<p>Second paragraph.</p>" ) ).ConfigureAwait( false );
                Check( Compare( whole, split ).Changes.Count == 0, "Splitting and renaming a chapter created semantic changes" );

                var edited = await ChapterBook( ( "part-1.xhtml", "<h1>Title</h1>\n<p>First paragraph.</p>" ), ( "part-2.xhtml", "<p>Second paragraf.</p>" ) ).ConfigureAwait( false );
                var comparison = Compare( whole, edited );
                Check( comparison.Changes.Count == 1 && comparison.After.BlockAt( comparison.Changes[ 0 ].AfterStart )?.Document == "part-2.xhtml",
                    "A change in a split chapter was not found once, in its own file" );

                var files = SourceComparison.Compare( whole, edited );
                Check( files.Select( file => ( file.BeforePath, file.AfterPath ) ).SequenceEqual( new ( string?, string? )[] { ( "one.xhtml", "part-1.xhtml" ), ( null, "part-2.xhtml" ) } ),
                    "The source comparison did not list the split files by reading order: " + string.Join( ", ", files.Select( file => file.Path ) ) );
            } ).ConfigureAwait( false );
    }
}
