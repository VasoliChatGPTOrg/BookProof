internal sealed partial class CoreSuite
{
    private async Task StyleUsageChecks()
    {
        await Test( "Style usage counts every element carrying a style's class, inline and multiple classes included, and locates each use",
            async () =>
        {
            var book = await ChapterBook(
                ( "one.xhtml", "<p class='prose lead'>First <span class='prose'>inline</span> words.</p><p>Plain body text.</p>" ),
                ( "two.xhtml", "<h1>Heading</h1><p class='prose'>Second chapter prose.</p>" ) );
            var catalog = BookStyles.Catalog( book );
            var counts = StyleUsage.Counts( book, catalog );
            Check( counts[ "class:prose" ] == 3 && counts[ "class:lead" ] == 1 && counts[ BookStyles.BodyId ] == 1 && counts[ BookStyles.HeadingId( 1 ) ] == 1 && counts[ BookStyles.QuoteId ] == 0,
                "Style usage miscounted: " + string.Join( ", ", counts.Where( pair => pair.Value > 0 ).Select( pair => $"{pair.Key}={pair.Value}" ) ) );

            var usage = StyleUsage.Locate( book, catalog );
            Check( usage.Select( entry => entry.Style.Id ).SequenceEqual( catalog.Select( style => style.Id ) )
                && usage.All( entry => entry.Uses.Length == counts[ entry.Style.Id ] ),
                "Located uses did not match the counts" );
            var prose = usage.Single( entry => entry.Style.Id == "class:prose" ).Uses;
            var source = book.GetDocumentSource( "two.xhtml" );
            Check( prose.Select( use => ( use.Path, use.BlockIndex, use.Tag ) ).SequenceEqual( [ ( "one.xhtml", 0, "p" ), ( "one.xhtml", 0, "span" ), ( "two.xhtml", 1, "p" ) ] )
                && prose[ 1 ].Excerpt == "inline" && prose[ 2 ].SourceOffset is { } offset && source[ offset .. ].StartsWith( "<p class='prose'>", StringComparison.Ordinal ),
                "Style uses were not located at their elements: " + string.Join( "; ", prose ) );
        } );
    }
}
