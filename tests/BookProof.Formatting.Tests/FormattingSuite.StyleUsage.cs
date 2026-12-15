using System.Text.Json;

namespace Vipl.BookProof.Formatting.Tests;

// Style usage, the style library file and the removal of unused styles. The checks moved here from the Core suite
// (CoreSuite.StyleUsage.cs) with the code they protect when the Formatting module took over the style library domain
// (#677); their assertions are unchanged.
internal sealed partial class FormattingSuite
{
    private async Task StyleUsageChecks()
    {
        // Issue #252 ("usage count per style" and "find instances", introduced with c7d01f66): every element that
        // carries a style's class counts, inline elements and elements with several classes included, and each use is
        // located by document, block, tag and source offset.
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

        // Issue #254 ("export chosen style definitions as a versioned library", introduced with 6b04d412): the library
        // file keeps each definition exactly and refuses another version, a repeated identity and damaged JSON.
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
                             StyleLibrary.Serialize( [ lead ] ).Replace( lead.ClassName, heading.ClassName ).Replace( "\"styles\": [", "\"styles\": [ " + JsonSerializer.Serialize( heading, WebFixtureJson.Default.NamedStyle ) + "," ),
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

        // Issue #251 ("Remove approved unused styles in one undoable step", introduced with 5dacd0ec): the removal validates the named stylesheet
        // before it writes, so a damaged one is refused with every resource unchanged.
        await Test( "Removing unused styles refuses a damaged named stylesheet and leaves every resource unchanged",
            async () =>
            {
                var book = await ChapterBook( ( "one.xhtml", "<p>Body text.</p>" ) );
                var spare = BookStyles.CreateUserStyle( BookStyles.Defaults[ 0 ], "Spare" );
                BookStyles.Save( book, spare );
                Check( StyleCatalogMaintenance.FindUnused( book ).Styles.Single().Id == spare.Id, "The saved spare style was not unused" );
                var path = book.StylesheetPaths.Single( candidate => Encoding.UTF8.GetString( book.Resources[ candidate ].AsSpan() ).StartsWith( "/* BookProof named styles", StringComparison.Ordinal ) );
                book.Resources[ path ] = [ .. book.Resources[ path ], .. "\n.broken { color: red; "u8 ];
                var resources = book.Resources.ToDictionary( pair => pair.Key, pair => pair.Value.ToArray() );
                var refused = false;
                try
                {
                    StyleCatalogMaintenance.RemoveUnused( book, [ spare.Id ], false );
                }
                catch ( InvalidDataException )
                {
                    refused = true;
                }

                Check( refused && resources.All( pair => book.Resources[ pair.Key ].SequenceEqual( pair.Value ) ), "A damaged named stylesheet was rewritten by the removal" );
            } );
    }
}
