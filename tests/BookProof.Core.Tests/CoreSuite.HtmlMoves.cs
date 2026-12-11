using Vipl.BookProof.Core.Localization;

namespace Vipl.BookProof.Tests;

// Element moves within documents (#601, follow-up to #586 and #456): a separate operation kind with a source selector, a
// destination selector and a position; ambiguous targets, cycles, invalid structures and cross-document moves are refused
// explicitly; ids move with their elements so references keep resolving; one transaction with a stale-plan guard.
internal sealed partial class CoreSuite
{
    private const string MoveChapter = "<section id='s1'><h2 id='t'>Title</h2></section>\n<aside id='n'><p id='a'>Alpha</p><p id='b'>Beta <a href='#t'>back</a></p></aside>";

    private async Task HtmlMoveChecks()
    {
        // Issue #601 (source and destination selectors, insertion position; preview both locations and the ids that move):
        // the chosen elements leave their place and stand together at the destination in document order, nested chosen
        // elements move with their ancestor, every other text keeps its exact bytes, and the given source is not changed.
        await Test( "A move takes the chosen elements to the destination in document order, keeps nested elements with their ancestor and changes nothing else",
            () =>
            {
                var source = HtmlChapter( MoveChapter );
                var preview = HtmlMovePipeline.Preview( new( "Notes into the section", "aside p", "section#s1", HtmlMovePosition.LastChild ), [ new( "a.xhtml", source ) ] );
                var finding = preview.Findings.Single();
                var after = preview.Changes.Single().After;
                Check( preview.CanApply && finding is { Refusal: HtmlMoveRefusal.None, Destination: "section#s1" } && finding.Moved.SequenceEqual( [ "p#a", "p#b" ] )
                    && finding.MovedIds.SequenceEqual( [ "a", "b" ] ),
                    "The finding does not name the moved elements, their ids and the destination" );
                Check( after.Contains( "<section id='s1'><h2 id='t'>Title</h2><p id='a'>Alpha</p><p id='b'>Beta <a href='#t'>back</a></p></section>", StringComparison.Ordinal )
                    && after.Contains( "<aside id='n'></aside>", StringComparison.Ordinal ) && after.Length == source.Length,
                    "The elements did not move to the end of the section with every other text kept: " + after );

                var nested = HtmlMovePipeline.Preview( new( "Aside first", "aside, aside p", "section#s1", HtmlMovePosition.Before ), [ new( "a.xhtml", source ) ] );
                Check( nested.Findings.Single().Moved.SequenceEqual( [ "aside#n" ] )
                    && nested.Changes.Single().After.IndexOf( "<aside id='n'><p id='a'>", StringComparison.Ordinal ) < nested.Changes.Single().After.IndexOf( "<section", StringComparison.Ordinal ),
                    "A chosen element inside another chosen element did not move with it" );
                return Task.CompletedTask;
            } );

        // Issue #601 (refuse ambiguous targets, cycles, invalid XHTML structures and unsupported cross-resource moves explicitly):
        // each refusal is named per document and leaves the plan unwritable.
        await Test( "A move names an ambiguous destination, a cycle, a refused structure and a destination in another document, and cannot be written then",
            () =>
            {
                var source = HtmlChapter( MoveChapter );
                ( HtmlMoveRule Rule, HtmlMoveRefusal Refusal )[] refused =
                [
                    ( new( "Ambiguous", "h2", "p", HtmlMovePosition.Before ), HtmlMoveRefusal.AmbiguousDestination ),
                    ( new( "Into itself", "section", "h2", HtmlMovePosition.LastChild ), HtmlMoveRefusal.DestinationInsideMovedElement ),
                    ( new( "Block in a paragraph", "section", "p#a", HtmlMovePosition.LastChild ), HtmlMoveRefusal.StructureNotAllowed ),
                    ( new( "Beside the body", "aside", "body", HtmlMovePosition.Before ), HtmlMoveRefusal.StructureNotAllowed ),
                    ( new( "Paragraph inside a paragraph", "p#a", "a", HtmlMovePosition.Before ), HtmlMoveRefusal.StructureNotAllowed )
                ];
                foreach ( var ( rule, refusal ) in refused )
                {
                    var preview = HtmlMovePipeline.Preview( rule, [ new( "a.xhtml", source ) ] );
                    Check( preview is { CanApply: false, Changes.IsEmpty: true } && preview.Findings.Single().Refusal == refusal,
                        $"{rule.Name} was not refused as {refusal}: {preview.Findings.Single().Refusal}" );
                }

                // The destination exists only in the other document: moves stay within a document.
                var across = HtmlMovePipeline.Preview( new( "Across documents", "aside", "#elsewhere", HtmlMovePosition.Before ),
                    [ new( "a.xhtml", source ), new( "b.xhtml", HtmlChapter( "<div id='elsewhere'>Other</div>" ) ) ] );
                Check( across.Findings.Single() is { Path: "a.xhtml", Refusal: HtmlMoveRefusal.NoDestinationInDocument } && !across.CanApply, "A move to another document was not refused" );
                Check( TransformRefused( () => HtmlMovePipeline.Preview( new( "Unreadable", "p[", "section", HtmlMovePosition.Before ), [ new( "a.xhtml", source ) ] ) ),
                    "An unreadable selector was not refused" );
                return Task.CompletedTask;
            } );

        // Issue #601 (preview all changes to references, identifiers and citation/annotation/reading anchors; duplicate IDs;
        // failure atomicity): a reader's annotation on moved text is found again at its new place, a move keeps duplicate ids as
        // they were without making new ones, and a refusal in one document leaves every document of the plan unwritten.
        await Test( "A move keeps annotations findable at the moved text, creates no duplicate id, and a refusal in one document writes no document",
            () =>
            {
                var source = HtmlChapter( MoveChapter );
                var annotation = ReadingAnnotations.Create( AnnotationKind.Highlight,
                    "yellow",
                    BookSide.Revision,
                    "a.xhtml",
                    source,
                    source.IndexOf( "Beta", StringComparison.Ordinal ),
                    source.IndexOf( "Beta", StringComparison.Ordinal ) + "Beta".Length,
                    null,
                    null );
                var after = HtmlMovePipeline.Preview( new( "Notes first", "aside p", "section#s1", HtmlMovePosition.FirstChild ), [ new( "a.xhtml", source ) ] ).Changes.Single().After;
                var place = ReadingAnnotations.Resolve( annotation, after );
                Check( place.State != BookmarkState.Missing && after.Substring( place.Offset, place.Length ) == "Beta" && place.Offset < after.IndexOf( "Title", StringComparison.Ordinal ),
                    "The annotation was not found again at the moved text" );

                var duplicated = HtmlChapter( "<section id='s1'></section><p id='d'>One</p><p id='d'>Two</p>" );
                var moved = HtmlMovePipeline.Preview( new( "First twin", "p:first-of-type", "section#s1", HtmlMovePosition.LastChild ), [ new( "a.xhtml", duplicated ) ] );
                Check( moved.Findings.Single().MovedIds.SequenceEqual( [ "d" ] ) && CountOf( moved.Changes.Single().After, "id='d'" ) == CountOf( duplicated, "id='d'" ),
                    "A move changed how many elements share an id" );

                var refused = HtmlMovePipeline.Preview( new( "Asides in", "aside", "section", HtmlMovePosition.LastChild ),
                    [ new( "a.xhtml", source ), new( "b.xhtml", HtmlChapter( "<section>One</section><section>Two</section><aside>Note</aside>" ) ) ] );
                Check( !refused.CanApply && refused.Findings.Any( finding => finding.Refusal == HtmlMoveRefusal.AmbiguousDestination )
                       && refused.Findings.Any( finding => finding.Refusal == HtmlMoveRefusal.None ),
                    "A plan with one refusing document could still be written" );
                return Task.CompletedTask;

                static int CountOf( string text, string value ) => ( text.Length - text.Replace( value, "", StringComparison.Ordinal ).Length ) / value.Length;
            } );

        // Issue #601 (one transaction/Undo, stale-plan guard, cancellation; references outside the scope preserved; save/reopen):
        // the session plan changes nothing, the apply is one undoable step, a link from another document to a moved id still
        // resolves, a refused, stale, foreign or cancelled plan writes nothing, and the moved structure survives an export.
        await Test( "A session move plan changes nothing, applies as one undoable step that keeps references, and a refused, stale, foreign or cancelled plan writes nothing",
            async () =>
            {
                var session = await ChapterSession( ( "a.xhtml", "<p>Original</p>" ), ( "a.xhtml", MoveChapter ), ( "b.xhtml", "<p><a href='a.xhtml#b'>to Beta</a></p>" ) );
                var ( original, revision ) = BookSnapshots( session );
                var rule = new HtmlMoveRule( "Notes first", "aside p", "section#s1", HtmlMovePosition.FirstChild );
                var preview = await session.PreviewHtmlMoveAsync( rule );
                Check( preview.CanApply && SameBooks( session, original, revision ) && !session.CanUndo, "The plan changed a book or the history" );

                var refused = await session.PreviewHtmlMoveAsync( rule with
                {
                    Destination = "p"
                } );
                var foreign = await ( await ChapterSession( ( "a.xhtml", "<p>Original</p>" ), ( "a.xhtml", MoveChapter ) ) ).PreviewHtmlMoveAsync( rule );
                using var cancellation = new CancellationTokenSource();
                await cancellation.CancelAsync();
                Check( await TransformRefusal( () => session.ApplyHtmlMoveAsync( refused, CancellationToken.None ) ) == ErrorText.HtmlMoveRefused
                    && await TransformRefusal( () => session.ApplyHtmlMoveAsync( foreign, CancellationToken.None ) ) == ErrorText.SourceTransformationChanged
                    && await TransformCanceled( () => session.PreviewHtmlMoveAsync( rule, cancellation.Token ) )
                    && SameBooks( session, original, revision ) && !session.CanUndo,
                    "A refused, foreign or cancelled plan wrote something" );

                await session.ApplyHtmlMoveAsync( preview, CancellationToken.None );
                Check( RevisionHolds( session, "a.xhtml", "<section id='s1'><p id='a'>Alpha</p><p id='b'>Beta <a href='#t'>back</a></p><h2 id='t'>Title</h2></section>" )
                    && RevisionHolds( session, "b.xhtml", "href='a.xhtml#b'" ) && OriginalKeptAfter( session, original, 1 ),
                    "The move was not written as one step that keeps the other document's link and the Original" );
                var reopened = await Book.LoadBytesAsync( "moved.epub", await session.Project.After!.ExportBytesAsync( CancellationToken.None ), ct: CancellationToken.None );
                Check( reopened.GetDocumentSource( "a.xhtml" ).Contains( "<section id='s1'><p id='a'>Alpha</p>", StringComparison.Ordinal ), "The moved structure did not survive an export" );
                await CheckStaleThenUndone( session, () => session.ApplyHtmlMoveAsync( preview, CancellationToken.None ), revision );
            } );
    }

    private static bool TransformRefused( Action plan )
    {
        try
        {
            plan();
            return false;
        }
        catch ( BookOperationRefusedException )
        {
            return true;
        }
    }
}
