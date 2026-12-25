using System.Text.Json;
using Xunit;

namespace Vipl.BookProof.Formatting.Tests;

// Style usage, the style library file and the removal of unused styles. The checks moved here from the Core suite
// (CoreSuite.StyleUsage.cs) with the code they protect when the Formatting module took over the style library domain
// (#677); their assertions are unchanged.
public sealed partial class FormattingSuite
{
    // #675. Renaming a saved style returns its persisted name without breaking class references in the book.
    [ Fact ]
    public async Task RenamePreservesStyleIdentity()
    {
        var book = await ChapterBook( ( "one.xhtml", "<p>Body text.</p>" ) );
        var original = BookStyles.CreateUserStyle( BookStyles.Defaults[ 0 ], "Original" );
        BookStyles.Save( book, original );
        var renamed = StyleCatalogMaintenance.Rename( book, original.Id, "  Revised  " );
        var saved = Assert.Single( BookStyles.SavedCatalog( book ), item => item.Id == original.Id );
        Assert.Equal( ( original.Id, original.ClassName, "Revised" ), ( renamed.Id, renamed.ClassName, renamed.Name ) );
        Assert.Equal( ( renamed.ClassName, renamed.Name ), ( saved.ClassName, saved.Name ) );
    }

    // Issue #252 ("usage count per style" and "find instances", introduced with c7d01f66): every element that
    // carries a style's class counts, inline elements and elements with several classes included, and each use is
    // located by document, block, tag and source offset.
    [ Fact( DisplayName = "Style usage counts every element carrying a style's class, inline and multiple classes included, and locates each use" ) ]
    public async Task UsageCounts()
    {
        var book = await ChapterBook( ( "one.xhtml", "<p class='prose lead prose'>First <span class='prose'>inline</span> words.</p><p>Plain body text.</p>" ), ( "two.xhtml", "<h1>Heading</h1><p class='prose'>Second chapter prose.</p>" ) );
        var catalog = BookStyles.Catalog( book );
        var counts = StyleUsage.Counts( book, catalog );
        Assert.True( counts[ "class:prose" ] == 3
            && counts[ "class:lead" ] == 1
            && counts[ BookStyles.BodyId ] == 1
            && counts[ BookStyles.HeadingId( 1 ) ] == 1
            && counts[ BookStyles.QuoteId ] == 0,
            "Style usage miscounted: " + string.Join( ", ", counts.Where( pair => pair.Value > 0 ).Select( pair => $"{pair.Key}={pair.Value}" ) ) );
        var usage = StyleUsage.Locate( book, catalog );
        Assert.True( usage.Select( entry => entry.Style.Id ).SequenceEqual( catalog.Select( style => style.Id ) )
            && usage.All( entry => entry.Uses.Length == counts[ entry.Style.Id ] ),
            "Located uses did not match the counts" );
        var prose = usage.Single( entry => entry.Style.Id == "class:prose" ).Uses;
        var source = book.GetDocumentSource( "two.xhtml" );
        Assert.True( prose.Select( use => ( use.Path, use.BlockIndex, use.Tag ) ).SequenceEqual( [ ( "one.xhtml", 0, "p" ), ( "one.xhtml", 0, "span" ), ( "two.xhtml", 1, "p" ) ] )
            && prose[ 1 ].Excerpt == "inline"
            && prose[ 2 ].SourceOffset is { } offset
            && source[ offset .. ].StartsWith( "<p class='prose'>", StringComparison.Ordinal ),
            "Style uses were not located at their elements: " + string.Join( "; ", prose ) );
    }

    // Issue #254 ("export chosen style definitions as a versioned library", introduced with 6b04d412): the library
    // file keeps each definition exactly and refuses another version, a repeated identity and damaged JSON.
    [ Fact( DisplayName = "A style library keeps selectors, units and CSS values through a round trip and refuses other versions and repeated identities" ) ]
    public void RetainedSelectors()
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
        Assert.True( read.Version == StyleLibrary.CurrentVersion
            && read.Styles.Select( style => ( style.Id, style.Selector, style.Css ) ).SequenceEqual( new[] { lead, heading }.Select( style => ( style.Id, style.Selector, style.Css ) ) ),
            "The style library changed a definition: " + string.Join( "; ", read.Styles.Select( style => style.Css ) ) );
        foreach ( var invalid in new[]
        {
            StyleLibrary.Serialize( [ lead ] ).Replace( "\"version\": 1", "\"version\": 2" ),
            StyleLibrary.Serialize( [ lead ] ).Replace( lead.ClassName, heading.ClassName ).Replace( "\"styles\": [", "\"styles\": [ " + JsonSerializer.Serialize( heading, WebFixtureJson.Default.NamedStyle ) + "," ),
            "{ not json"
        }

        )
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

            Assert.True( refused, "An invalid style library was accepted: " + invalid );
        }
    }

    // Issue #251 ("Remove approved unused styles in one undoable step", introduced with 5dacd0ec): the removal validates the named stylesheet
    // before it writes, so a damaged one is refused with every resource unchanged.
    [ Fact( DisplayName = "Removing unused styles refuses a damaged named stylesheet and leaves every resource unchanged" ) ]
    public async Task DamagedStylesheet()
    {
        var book = await ChapterBook( ( "one.xhtml", "<p>Body text.</p>" ) );
        var spare = BookStyles.CreateUserStyle( BookStyles.Defaults[ 0 ], "Spare" );
        BookStyles.Save( book, spare );
        Assert.True( StyleCatalogMaintenance.FindUnused( book ).Styles.Single().Id == spare.Id, "The saved spare style was not unused" );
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

        Assert.True( refused
            && resources.All( pair => book.Resources[ pair.Key ].SequenceEqual( pair.Value ) ), "A damaged named stylesheet was rewritten by the removal" );
    }
}
