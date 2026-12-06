namespace Vipl.BookProof.Tests;

internal sealed partial class CoreSuite
{
    private async Task StyleUsageChecks()
    {
        await Test( "Style usage counts every element carrying a style's class, inline and multiple classes included, and locates each use",
            async () =>
            {
                var book = await ChapterBook(
                    ( "one.xhtml", "<p class='prose lead'>First <span class='prose'>inline</span> words.</p><p>Plain body text.</p>" ),
                    ( "two.xhtml", "<h1>Heading</h1><p class='prose'>Second chapter prose.</p>" ) ).ConfigureAwait( false );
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
            } ).ConfigureAwait( false );

        await Test( "Removing unused styles refuses a damaged named stylesheet and leaves every resource unchanged",
            async () =>
            {
                var book = await ChapterBook( ( "one.xhtml", "<p>Body text.</p>" ) ).ConfigureAwait( false );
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
            } ).ConfigureAwait( false );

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
            } ).ConfigureAwait( false );

        // Issue #268: Insert offers a thematic break at a block boundary; this protects splitting paragraph text with
        // attributes and IDs kept on one side and the refusal inside headings, lists and inline formatting.
        await Test( "A thematic break splits paragraph text keeping attributes and IDs on one side, goes between blocks and refuses headings, lists and inline formatting",
            () =>
            {
                const string head = "<html xmlns='http://www.w3.org/1999/xhtml'><head><title>Breaks</title></head><body>";
                const string source = head + "<p id='first' class='prose'>Before break after.</p><h1>Title</h1><ul><li>Item</li></ul><p>A <em>marked</em> word.</p></body></html>";
                var caret = source.IndexOf( " after", StringComparison.Ordinal );
                var split = SourceBreaks.InsertThematicBreak( source, caret, caret );
                Check( split.Text.Contains( "<p id='first' class='prose'>Before break</p><hr/><p class='prose'> after.</p>", StringComparison.Ordinal ) && split.Text[ split.Active .. ].StartsWith( "<p class='prose'> after", StringComparison.Ordinal ),
                    "The paragraph was not split around the break: " + split.Text );
                var start = source.IndexOf( "Before", StringComparison.Ordinal );
                Check( SourceBreaks.InsertThematicBreak( source, start, start ).Text.Contains( "<hr/><p id='first'", StringComparison.Ordinal ), "A caret at the paragraph start did not put the break before it" );
                var between = source.IndexOf( "<h1>", StringComparison.Ordinal );
                Check( SourceBreaks.InsertThematicBreak( source, between, between ).Text.Contains( "</p><hr/><h1>", StringComparison.Ordinal ), "A caret between blocks did not insert the break there" );
                foreach ( var refused in new[]
                         {
                             source.IndexOf( "Title", StringComparison.Ordinal ) + 2, source.IndexOf( "Item", StringComparison.Ordinal ) + 2, source.IndexOf( "marked", StringComparison.Ordinal ) + 2
                         } )
                {
                    var threw = false;
                    try
                    {
                        SourceBreaks.InsertThematicBreak( source, refused, refused );
                    }
                    catch ( InvalidDataException )
                    {
                        threw = true;
                    }

                    Check( threw, "A thematic break was inserted in a prohibited container at " + refused );
                }

                return Task.CompletedTask;
            } ).ConfigureAwait( false );

        await Test( "An anchor inserts an empty target with a unique ID at the caret, keeps existing IDs and becomes a link picker target",
            async () =>
            {
                var book = await ChapterBook( ( "one.xhtml", "<p id='first'>Before after.</p><ul><li id='item'>Item</li></ul>" ) ).ConfigureAwait( false );
                var source = book.GetDocumentSource( "one.xhtml" );
                var caret = source.IndexOf( " after", StringComparison.Ordinal );
                Check( SourceAnchors.UsedIds( source ).SetEquals( [ "first", "item" ] ), "The used IDs were not read" );
                var inserted = SourceAnchors.Insert( source, caret, caret, "mark" );
                Check( inserted.Text.Contains( "<p id='first'>Before<span id=\"mark\"></span> after.</p>", StringComparison.Ordinal ), "The anchor was not inserted at the caret: " + inserted.Text );
                foreach ( var ( id, offset ) in new[]
                         {
                             ( "first", caret ), ( "1bad", caret ), ( "mark", source.IndexOf( "<ul>", StringComparison.Ordinal ) )
                         } )
                {
                    var refused = false;
                    try
                    {
                        SourceAnchors.Insert( source, offset, offset, id );
                    }
                    catch ( InvalidDataException )
                    {
                        refused = true;
                    }

                    Check( refused, $"The anchor {id} at {offset} was not refused" );
                }

                await book.ReplaceDocumentSourceAsync( "one.xhtml", inserted.Text ).ConfigureAwait( false );
                var targets = LinkTargets.Capture( new EditingSession( new ReviewProject
                {
                    After = book
                } ) );
                Check( targets.Suggestions( "one.xhtml" ).Contains( "#mark" ), "The link picker did not offer the anchor" );
            } ).ConfigureAwait( false );

        // Issue #271: a new page marker proposes the next printed page label; this protects Arabic width, Roman case
        // and labels for which nothing is proposed.
        await Test( "The next printed page label follows the preceding marker: Arabic keeps its width, Roman its case, other labels propose nothing",
            () =>
            {
                Check( PageLabels.Next( "9" ) == "10" && PageLabels.Next( "009" ) == "010" && PageLabels.Next( "xiv" ) == "xv" && PageLabels.Next( "IX" ) == "X"
                       && PageLabels.Next( "Plate" ) is null && PageLabels.Next( "iiii" ) is null && PageLabels.Next( "Xi" ) is null,
                    "A next page label was wrong" );
                const string head = "<html xmlns='http://www.w3.org/1999/xhtml' xmlns:epub='http://www.idpf.org/2007/ops'><head><title>P</title></head><body>";
                const string earlier = head + "<p><span epub:type='pagebreak' role='doc-pagebreak' id='p1' aria-label='xii'></span>Earlier.</p></body></html>";
                const string current = head + "<p>Start <span epub:type='pagebreak' role='doc-pagebreak' id='p2' aria-label='41'></span>then.</p></body></html>";
                var caret = current.IndexOf( "Start", StringComparison.Ordinal );
                var fromEarlier = PageLabels.Suggest( [ earlier ], current, caret );
                var fromCurrent = PageLabels.Suggest( [ earlier ], current, current.IndexOf( "then", StringComparison.Ordinal ) );
                var first = PageLabels.Suggest( [], head + "<p>None.</p></body></html>", 0 );
                Check( fromEarlier == new PageLabelSuggestion( "xii", "xiii" ) && fromCurrent == new PageLabelSuggestion( "41", "42" ) && first == new PageLabelSuggestion( null, "1" ),
                    $"The preceding marker was not found in reading order: {fromEarlier} / {fromCurrent} / {first}" );
                return Task.CompletedTask;
            } ).ConfigureAwait( false );

        await Test( "A section break splits a spine document between top-level blocks, places the new document after it and repoints moved targets and backlinks",
            async () =>
            {
                var book = await ChapterBook(
                    ( "one.xhtml", "<p id='r'>Text<a id='ref1' href='#n1'>1</a></p><p id='second'>Second part.</p><aside id='n1'><a href='#ref1'>back</a> Note.</aside>" ),
                    ( "two.xhtml", "<p><a href='one.xhtml#second'>Jump</a> and <a href='one.xhtml#r'>stay</a></p>" ) ).ConfigureAwait( false );
                var session = new EditingSession( new ReviewProject
                {
                    After = book
                } );
                var source = book.GetDocumentSource( "one.xhtml" );
                var inside = source.IndexOf( "Second", StringComparison.Ordinal ) + 3;
                var refused = false;
                try
                {
                    await session.SplitDocumentAsync( "one.xhtml", source, inside, "one-2.xhtml" ).ConfigureAwait( false );
                }
                catch ( InvalidDataException )
                {
                    refused = true;
                }

                Check( refused && session.Project.After!.GetDocumentSource( "one.xhtml" ) == source && !session.CanUndo, "A split inside paragraph text was not refused" );
                var boundary = source.IndexOf( "<p id='second'>", StringComparison.Ordinal );
                var created = await session.SplitDocumentAsync( "one.xhtml", source, boundary, "one-2.xhtml" ).ConfigureAwait( false );
                book = session.Project.After!;
                var first = book.GetDocumentSource( "one.xhtml" );
                var second = book.GetDocumentSource( created );
                Check( created == "one-2.xhtml" && book.Documents.Select( document => document.Path ).SequenceEqual( [ "one.xhtml", "one-2.xhtml", "two.xhtml" ] ),
                    "The new document was not placed after the split one: " + string.Join( ", ", book.Documents.Select( document => document.Path ) ) );
                Check( first.Contains( "href='one-2.xhtml#n1'", StringComparison.Ordinal ) && !first.Contains( "Second part", StringComparison.Ordinal )
                    && second.Contains( "href='one.xhtml#ref1'", StringComparison.Ordinal ) && second.Contains( "Second part", StringComparison.Ordinal ) && !second.Contains( "id='r'", StringComparison.Ordinal ),
                    $"The halves or their note links were wrong: {first} / {second}" );
                var other = book.GetDocumentSource( "two.xhtml" );
                Check( other.Contains( "href='one-2.xhtml#second'", StringComparison.Ordinal ) && other.Contains( "href='one.xhtml#r'", StringComparison.Ordinal ), "A link to a moved ID was not repointed: " + other );
            } ).ConfigureAwait( false );
    }
}
