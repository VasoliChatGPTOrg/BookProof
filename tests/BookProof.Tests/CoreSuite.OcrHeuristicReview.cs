using Vipl.BookProof.Core.Localization;

namespace Vipl.BookProof.Tests;

// The OCR heuristics review over the Revision (#452): the Core heuristics as a reviewed preparation of an editing session, with
// its preview over the staged Revision, its findings per rule and the explicit apply of the accepted proposals.
internal sealed partial class CoreSuite
{
    // OCR damage in English and Serbian Cyrillic: a paragraph split mid-sentence, an ornament between scenes, an unmarked chapter
    // line and an empty paragraph between two paragraphs of text.
    private const string FirstHeuristicChapter = "<p>The night was dark and the road ran on toward the old</p>\n<p>village where nobody waited for him any more.</p>\n"
        + "<p>* * *</p>\n<p>Ноћ је била тамна, а пут је водио према старом</p>\n<p>селу у којем га нико више није чекао.</p>";
    private const string SecondHeuristicChapter = "<p>CHAPTER 3</p>\n<p>It was a cold morning when the story began.</p>\n<p></p>\n<p>The second paragraph of the morning.</p>";

    private static readonly OcrHeuristicOptions ReviewedHeuristics = new( Unwrap: true, BlankParagraphs: true, SceneBreaks: true, DetectHeadings: true );

    private async Task OcrHeuristicReviewChecks()
    {
        // Issue #452 (off by default; each rule reports locations/confidence and before/after; no hidden mutation): a review of the
        // Revision reads its valid drafts, proposes nothing while every rule is off, lists each proposal with its rule, confidence and
        // exact source and counts them per rule, and changes neither book, the drafts nor the history; the accepted proposals are
        // written as one undo step while the Original keeps its bytes.
        await Test( "An OCR heuristics review of the Revision is off by default, lists each proposal with its rule and counts, and applies the accepted ones as one undo step",
            CheckRevisionHeuristics ).ConfigureAwait( false );
        // Issue #452 (allow acceptance/rejection; scope/rollback): an invalid draft and options that cannot run refuse the preview
        // unchanged, a document the heuristics cannot read is listed as left as written, and a preview of another session, of a
        // document changed since or a cancelled apply writes nothing.
        await Test( "An OCR heuristics review refuses an invalid draft, invalid options, a stale or foreign preview and a cancelled apply, and lists an unreadable document",
            CheckRevisionHeuristicRefusals ).ConfigureAwait( false );
    }

    private static Task<EditingSession> HeuristicSession() =>
        ChapterSession( ( "a.xhtml", "<p>Original</p>" ), ( "a.xhtml", FirstHeuristicChapter ), ( "b.xhtml", SecondHeuristicChapter ) );

    private async Task CheckRevisionHeuristics()
    {
        var drafted = await WithRevisionDraft( HeuristicSession(), "b.xhtml", "began.", "began at dawn." ).ConfigureAwait( false );
        var session = drafted.Session;
        var off = await session.PreviewOcrHeuristicsAsync( OcrHeuristicOptions.Disabled ).ConfigureAwait( false );
        Check( off.Changes.IsEmpty && off.Notes.IsEmpty && OcrHeuristicReview.FindingsByRule( off ).IsEmpty && drafted.Unchanged, "A review with every rule off proposed something" );

        var preview = await session.PreviewOcrHeuristicsAsync( ReviewedHeuristics ).ConfigureAwait( false );
        var listed = preview.Changes.Select( change => ( change.Path, change.Finding.Rule, change.Finding.Confidence ) ).ToArray();
        Check( listed.SequenceEqual( [ ( "a.xhtml", HeuristicRule.Unwrap, HeuristicConfidence.High ),
            ( "a.xhtml", HeuristicRule.SceneBreaks, HeuristicConfidence.High ),
            ( "a.xhtml", HeuristicRule.Unwrap, HeuristicConfidence.High ),
            ( "b.xhtml", HeuristicRule.Headings, HeuristicConfidence.High ),
            ( "b.xhtml", HeuristicRule.BlankParagraphs, HeuristicConfidence.High ) ] ),
            "The review did not list each proposal of both documents in source order: " + string.Join( " | ", listed ) );
        Check( preview.Changes.All( change => change.Before == change.Finding.Before && change.Edits is [ { } edit ] && edit.Start == change.Finding.Offset && change.After == change.Finding.After )
            && preview.Documents[ 1 ].Before == drafted.Draft && preview.Changes[ 3 ].After.Contains( "CHAPTER 3", StringComparison.Ordinal ),
            "A change did not keep its proposal's exact source, or the valid draft was not read" );
        Check( OcrHeuristicReview.FindingsByRule( preview ).SequenceEqual( [ ( HeuristicRule.SceneBreaks, 1 ), ( HeuristicRule.BlankParagraphs, 1 ), ( HeuristicRule.Headings, 1 ),
            ( HeuristicRule.Unwrap, 2 ) ] ),
            "The findings per rule were wrong: " + string.Join( " | ", OcrHeuristicReview.FindingsByRule( preview ) ) );
        Check( drafted.Unchanged, "The preview changed a book, a draft or the history" );

        // The thematic break the scene break rule writes carries a class the session's validation profile does not approve, so
        // applying it is refused with that reason before anything is written, as for any other edit that introduces a finding.
        var refused = await TransformRefusal( () => session.ApplyPreparationAsync( preview, [ 2 ] ) ).ConfigureAwait( false );
        Check( refused.Contains( ".scene-break", StringComparison.Ordinal ) && drafted.Unchanged, "A scene break the validation profile refuses was written: " + refused );

        var selection = PreparationSelection<OcrHeuristicOptions, HeuristicProposal>.All( preview ).Reject( 2 ).Reject( 3 );
        await CheckPreparationApplied( drafted, preview, selection.Accepted, ( "a.xhtml", "toward the old village" ), ( "a.xhtml", "према старом</p>\n<p>селу" ),
            ( "a.xhtml", "<p>* * *</p>" ), ( "b.xhtml", "<h1>CHAPTER 3</h1>" ), ( "b.xhtml", "began at dawn.</p>\n<p>The second" ) ).ConfigureAwait( false );
    }

    private async Task CheckRevisionHeuristicRefusals()
    {
        var session = await HeuristicSession().ConfigureAwait( false );
        var ( original, revision ) = BookSnapshots( session );
        var tooLong = ReviewedHeuristics with
        {
            SceneReplacement = new string( '*', OcrHeuristicOptions.MaximumSceneReplacementLength + 1 )
        };
        Check( await TransformRefusal( () => session.PreviewOcrHeuristicsAsync( tooLong ) ).ConfigureAwait( false )
                == ErrorText.Format( ErrorText.HeuristicSceneReplacementInvalid, OcrHeuristicOptions.MaximumSceneReplacementLength ) && SameBooks( session, original, revision ),
            "A scene break replacement that cannot run did not refuse the preview with its reason" );
        var invalid = ReplaceRevisionDraftText( session, "a.xhtml", "</html>", "</html><broken>" );
        var broken = invalid.Draft;
        Check( await TransformRefusal( () => session.PreviewOcrHeuristicsAsync( ReviewedHeuristics ) ).ConfigureAwait( false ) == ErrorText.Format( ErrorText.FixOrDiscardTheInvalidDraftOf, "a.xhtml" )
                && invalid.Draft == broken && SameBooks( session, original, revision ),
            "An invalid draft did not refuse the preview, or it was changed" );
        invalid.Discard();

        var unreadable = OcrHeuristicReview.Preview( new( [ new( "a.xhtml", XhtmlSource( FirstHeuristicChapter ) ), new( "b.xhtml", "<p>broken" ) ], [] ), ReviewedHeuristics );
        Check( unreadable.Notes is [ { Path: "b.xhtml", Text: "" } note ] && note.Reason == ErrorText.HeuristicDocumentUnreadable
            && unreadable.Changes.All( change => change.Path == "a.xhtml" ) && unreadable.Changes.Length == 3,
            "A document the heuristics cannot read was not listed as left as written" );

        var preview = await session.PreviewOcrHeuristicsAsync( ReviewedHeuristics ).ConfigureAwait( false );
        var foreign = await ( await HeuristicSession().ConfigureAwait( false ) ).PreviewOcrHeuristicsAsync( ReviewedHeuristics ).ConfigureAwait( false );
        Check( await TransformRefusal( () => session.ApplyPreparationAsync( foreign, [ 1 ] ) ).ConfigureAwait( false ) == ErrorText.SourceTransformationChanged
            && await TransformRefusal( () => session.ApplyPreparationAsync( unreadable, [ 1 ] ) ).ConfigureAwait( false ) == ErrorText.SourceTransformationChanged && !session.CanUndo,
            "Another session's preview, or a preview of loose sources, was applied" );
        Check( await TransformCanceled( () => session.ApplyPreparationAsync( preview, [ 1 ], new CancellationToken( true ) ) ).ConfigureAwait( false ) && !session.CanUndo,
            "A cancelled apply ran to its end" );

        await CheckStalePreparationRefused( session, preview, [ 1, 4 ], ( "a.xhtml", "dark", "black" ), original, revision ).ConfigureAwait( false );
    }
}
