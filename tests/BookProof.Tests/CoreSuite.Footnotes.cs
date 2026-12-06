namespace Vipl.BookProof.Tests;

internal sealed partial class CoreSuite
{
    private const string FirstNote = "The first note explains the power of judgement in detail and at length.";
    private const string SecondNote = "The second note concerns taste, beauty and the sublime in nature.";

    private static string Reference( string id, string target, string label ) => $"<a id='{id}' role='doc-noteref' href='{target}'>{label}</a>";

    private static string Note( string id, string text ) => $"<aside id='{id}' role='doc-footnote'><p>{text}</p></aside>";

    /// <summary>Compares two books of one chapter each.</summary>
    private static async Task<Comparison> CompareChapters( string before, string after ) =>
        ComparisonEngine.Compare( await ChapterBook( ( "one.xhtml", before ) ).ConfigureAwait( false ), await ChapterBook( ( "one.xhtml", after ) ).ConfigureAwait( false ), new() );

    private async Task FootnoteComparison()
    {
        // Issue #227 (compare footnotes that moved): notes pair by their text and references, never by position, so a note
        // moved to the chapter end, into another file or renumbered is one moved note.
        await Test( "Footnotes pair by their text and references, so a note moved to the chapter end, into another file or renumbered is one moved note",
            async () =>
            {
                var before = await ChapterBook( ( "one.xhtml",
                    $"<p>Kant begins{Reference( "r1", "#n1", "1" )} the critique.</p>{Note( "n1", FirstNote )}<p>He continues{Reference( "r2", "#n2", "2" )} with taste.</p>{Note( "n2", SecondNote )}<p>Closing words of the chapter here.</p>" ) ).ConfigureAwait( false );
                var after = await ChapterBook( ( "one.xhtml",
                        $"<p>Kant begins{Reference( "r1", "#n1", "1" )} the critique.</p><p>He continues{Reference( "r2", "notes.xhtml#n2", "3" )} with taste.</p><p>Closing words of the chapter here.</p>{Note( "n1", FirstNote.Replace( "judgement", "judgment" ) )}" ),
                    ( "notes.xhtml", Note( "n2", SecondNote ) ) ).ConfigureAwait( false );
                var comparison = ComparisonEngine.Compare( before, after, new() );
                Check( comparison.Changes.Count == 0, "Moved or renumbered footnotes changed the running text" );
                var pairs = FootnotePairing.Of( comparison );
                Check( pairs.Count == 2 && pairs.All( pair => pair.Original is not null && pair.Revision is not null ),
                    "The moved notes were not paired: " + string.Join( "; ", pairs.Select( pair => $"{pair.Original?.Body.Id}/{pair.Revision?.Body.Id} {pair.Changes}" ) ) );
                Check( pairs[ 0 ].Changes == ( FootnoteChange.Moved | FootnoteChange.TextChanged ) && pairs[ 1 ].Changes == ( FootnoteChange.Moved | FootnoteChange.Renumbered ),
                    $"The moved notes did not report their own changes: {pairs[ 0 ].Changes}, {pairs[ 1 ].Changes}" );

                var findings = Inspector.CompareSemantics( before, after ).Select( row => row.Name ).ToArray();
                Check( findings.Count( name => name == "Footnote moved" ) == 2 && findings.Count( name => name == "Footnote label changed" ) == 1
                                                                               && findings.Count( name => name == "Footnote text changed" ) == 1 && !findings.Any( name => name is "Footnote removed" or "Footnote added" ),
                    "The semantic audit did not report the moved notes once each: " + string.Join( ", ", findings ) );

                var notes = ComparisonClassifier.Classify( comparison ).Observations.Where( row => row.Aspect == ChangeAspect.Footnote ).ToArray();
                var moved = notes.Where( row => row.Evidence == ChangeEvidence.FootnoteMoved ).ToArray();
                Check( moved.Length == 2 && notes.Count( row => row.Evidence == ChangeEvidence.FootnoteRenumbered ) == 1 && notes.All( row => row.Evidence != ChangeEvidence.FootnoteTextChanged )
                       && moved.All( row => row.Original is not null && row.Revision is not null && row.OriginalReference is not null && row.RevisionReference is not null ),
                    "A moved note was not one change reaching both its references and notes: " + string.Join( "; ", notes.Select( row => $"{row.Evidence} {row.Excerpt}" ) ) );
                Check( moved[ 0 ].Excerpt.Contains( "judgement" ) && moved[ 0 ].Excerpt.Contains( "judgment" ), "The moved note did not show the text change inside it: " + moved[ 0 ].Excerpt );
                Check( moved[ 1 ].Revision!.Path == "notes.xhtml" && moved[ 1 ].RevisionReference!.Path == "one.xhtml", "The moved note's sources did not reach its new file and its reference" );
            } ).ConfigureAwait( false );

        // Issue #227 (compare footnotes that moved): a note that an unmarked edition keeps in its running text is found
        // there, so that running-text change is one moved footnote instead of missing words.
        await Test( "A note that an unmarked edition keeps in its running text is found there and that running-text change is a moved footnote",
            async () =>
            {
                var marked = $"<p>Kant begins{Reference( "r1", "#n1", "1" )} the critique.</p><p>He continues with taste.</p>{Note( "n1", FirstNote )}";
                var comparison = await CompareChapters( $"<p>Kant begins the critique.</p><p>1 {FirstNote}</p><p>He continues with taste.</p><p>A removed note: {SecondNote}</p>", marked ).ConfigureAwait( false );
                var pair = FootnotePairing.Of( comparison ).Single();
                Check( pair is { Original: null, Revision: not null, OriginalPassage: not null, Changes: FootnoteChange.OutOfText },
                    $"The note kept in running text was not found there: {pair.Changes} at {pair.OriginalPassage}" );
                var assessments = comparison.Changes.Select( change => ( Change: change, Assessment: comparison.AssessmentOf( change ) ) ).ToArray();
                var noteChange = assessments.Single( entry => entry.Change.BeforeText.Contains( "explains" ) );
                Check( noteChange.Assessment is { Aspect: ChangeAspect.Footnote, Evidence: ChangeEvidence.FootnoteMovedOutOfText, Suggested: true },
                    $"The running-text note was assessed as {noteChange.Assessment}" );
                Check( assessments.Single( entry => entry.Change.BeforeText.Contains( "sublime" ) ).Assessment.Aspect == ChangeAspect.MissingWords,
                    "Running text that no note holds was assessed as a moved footnote" );
                var rows = ComparisonClassifier.Classify( comparison ).Observations;
                Check( rows.Count( row => row.Evidence == ChangeEvidence.FootnoteMovedOutOfText ) >= 2 && rows.All( row => row.Excerpt.Contains( "explains" ) == false || row.Aspect == ChangeAspect.Footnote ),
                    "The running-text note was not described as a moved footnote" );

                var unmatched = await CompareChapters( "<p>Kant begins the critique.</p><p>He continues with taste.</p>", marked ).ConfigureAwait( false );
                Check( FootnotePairing.Of( unmatched ).Single().Changes == FootnoteChange.Added,
                    "A note missing from the other book's running text was not reported as added" );
            } ).ConfigureAwait( false );

        // Issue #500 (TD-53): a note keeps its words and place in immutable arrays, whose own equality compares array identity.
        // The note compares and hashes them by content, so two pairings of one comparison, which read every note's words into
        // new arrays, give equal notes and pairs, while the notes of different bodies stay different.
        await Test( "Pairing the same comparison twice gives equal notes and pairs, and notes of different bodies differ",
            async () =>
            {
                var chapter = $"<p>Kant begins{Reference( "r1", "#n1", "1" )} the critique.</p>{Note( "n1", FirstNote )}<p>He continues{Reference( "r2", "#n2", "2" )} with taste.</p>{Note( "n2", SecondNote )}";
                var comparison = await CompareChapters( chapter, chapter ).ConfigureAwait( false );
                var first = FootnotePairing.Pair( comparison.Before, comparison.After );
                var second = FootnotePairing.Pair( comparison.Before, comparison.After );
                Check( first.Count == 2 && first.SequenceEqual( second ) && first.Select( pair => pair.GetHashCode() ).SequenceEqual( second.Select( pair => pair.GetHashCode() ) ),
                    "Two pairings of one comparison gave different notes" );
                Check( first[ 0 ].Original != first[ 1 ].Original && first[ 0 ].Original != first[ 0 ].Revision, "Notes of different bodies compared equal" );
            } ).ConfigureAwait( false );
    }
}
