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

        await Test( "Removing unused styles refuses a damaged named stylesheet and leaves every resource unchanged",
            async () =>
        {
            var book = await ChapterBook( ( "one.xhtml", "<p>Body text.</p>" ) );
            var spare = BookStyles.CreateUserStyle( BookStyles.Defaults[ 0 ], "Spare" );
            BookStyles.Save( book, spare );
            Check( BookStyles.FindUnused( book ).Styles.Single().Id == spare.Id, "The saved spare style was not unused" );
            var path = book.StylesheetPaths.Single( candidate => System.Text.Encoding.UTF8.GetString( book.Resources[ candidate ].AsSpan() ).StartsWith( "/* BookProof named styles", StringComparison.Ordinal ) );
            book.Resources[ path ] = [ .. book.Resources[ path ], .. System.Text.Encoding.UTF8.GetBytes( "\n.broken { color: red; " ) ];
            var resources = book.Resources.ToDictionary( pair => pair.Key, pair => pair.Value.ToArray() );
            var refused = false;
            try
            {
                BookStyles.RemoveUnused( book, [ spare.Id ], false );
            }
            catch ( InvalidDataException )
            {
                refused = true;
            }

            Check( refused && resources.All( pair => book.Resources[ pair.Key ].SequenceEqual( pair.Value ) ), "A damaged named stylesheet was rewritten by the removal" );
        } );

        await Test( "A style library keeps selectors, units and CSS values through a round trip and refuses other versions and repeated identities",
            () =>
        {
            var lead = BookStyles.Validate( BookStyles.CreateUserStyle( BookStyles.Defaults[ 0 ], "Lead" ) with
            {
                Properties = new()
                {
                    [ CssProperties.FontSize ] = "1.2em",
                    [ CssProperties.TextIndent ] = "1.5rem"
                }
            } );
            var heading = BookStyles.Copy( BookStyles.Defaults.Single( style => style.Id == BookStyles.HeadingId( 2 ) ) );
            var read = StyleLibrary.Parse( StyleLibrary.Serialize( [ lead, heading ] ) );
            Check( read.Version == StyleLibrary.CurrentVersion && read.Styles.Select( style => ( style.Id, style.Selector, style.Css ) ).SequenceEqual( new[] { lead, heading }.Select( style => ( style.Id, style.Selector, style.Css ) ) ),
                "The style library changed a definition: " + string.Join( "; ", read.Styles.Select( style => style.Css ) ) );
            foreach ( var invalid in new[]
            {
                StyleLibrary.Serialize( [ lead ] ).Replace( "\"version\": 1", "\"version\": 2" ),
                StyleLibrary.Serialize( [ lead ] ).Replace( lead.ClassName, heading.ClassName ).Replace( "\"styles\": [", "\"styles\": [ " + System.Text.Json.JsonSerializer.Serialize( heading, new System.Text.Json.JsonSerializerOptions( System.Text.Json.JsonSerializerDefaults.Web ) ) + "," ),
                "{ not json"
            } )
            {
                var refused = false;
                try
                {
                    StyleLibrary.Parse( invalid );
                }
                catch ( InvalidDataException )
                {
                    refused = true;
                }

                Check( refused, "An invalid style library was accepted: " + invalid );
            }

            return Task.CompletedTask;
        } );
    }
}
