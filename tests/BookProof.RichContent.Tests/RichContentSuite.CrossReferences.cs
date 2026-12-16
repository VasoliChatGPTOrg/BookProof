using Vipl.BookProof.Core;
using Vipl.BookProof.BlockEditing;

namespace Vipl.BookProof.RichContent.Tests;

// #650 and #667. Preserve the original CoreSuite.CrossReferenceChecks cases and assertions with their owner.
internal sealed partial class RichContentSuite
{
    private async Task CrossReferenceChecks()
    {
        await Test( "Cross-reference targets list unique headings, captioned figures and tables and anchors across files with escaped relative links",
            async () =>
            {
                var ( session, chapter, _, _, _ ) = await NotesSession( "<h1 id='intro'>Intro <em>text</em></h1><p id='dup'>a</p><p id='dup'>b</p><p>Link me</p>",
                    "<figure id='fig-1'><img src='x.png' alt=''/><figcaption>Figure &amp; caption</figcaption></figure><table id='t'><caption>Data</caption><tr><td>1</td></tr></table><a id='spot'>Spot</a>" );
                var targets = LinkTargets.Capture( session );
                var found = targets.CrossReferences( "notes.xhtml" );
                Check( found.Select( target => ( target.Href, target.Label, target.Kind ) ).SequenceEqual( [
                    ( "chapter.xhtml#intro", "Intro text", CrossReferenceKind.Heading ),
                    ( "#fig-1", "Figure & caption", CrossReferenceKind.Figure ),
                    ( "#t", "Data", CrossReferenceKind.Table ),
                    ( "#spot", "Spot", CrossReferenceKind.Anchor ) ] ),
                    "Targets were wrong: " + string.Join( " | ", found ) );

                var source = chapter.Draft;
                var start = source.IndexOf( "Link me", StringComparison.Ordinal );
                var linked = SourceLinks.Apply( source, start, start + "Link me".Length, new( "notes.xhtml#t" ), new(), targets, "chapter.xhtml" );
                Check( linked.Text.Contains( "<a href=\"notes.xhtml#t\">Link me</a>" ), "The cross-reference was not inserted around the text: " + linked.Text );
                var refused = false;
                try
                {
                    SourceLinks.Apply( source, start, start + 4, new( "#dup" ), new(), targets, "chapter.xhtml" );
                }
                catch ( InvalidDataException )
                {
                    refused = true;
                }

                Check( refused, "A duplicate ID was accepted as a target" );
                var spaced = LinkTargets.Capture( await RevisionSession( ( "part one.xhtml", "<h1 id='h'>Heading</h1>" ), ( "other.xhtml", "<p>x</p>" ) ) );
                Check( spaced.CrossReferences( "other.xhtml" ).Single().Href == "part%20one.xhtml#h", "A path with a space was not escaped" );
            } );
    }
}
