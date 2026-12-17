using Vipl.BookProof.Core;
using Vipl.BookProof.ReviewEngine;
using Xunit;

namespace Vipl.BookProof.Review.Tests;

// #650 and #667. Preserve the original CoreSuite.FootnoteComparison cases and assertions with their owner.
public sealed partial class ReviewSuite
{
    private const string FirstNote = "The first note explains the power of judgement in detail and at length.";
    private const string SecondNote = "The second note concerns taste, beauty and the sublime in nature.";

    private static string Reference( string id, string target, string label ) => $"<a id='{id}' role='doc-noteref' href='{target}'>{label}</a>";

    private static string Note( string id, string text ) => $"<aside id='{id}' role='doc-footnote'><p>{text}</p></aside>";
    /// <summary>Compares two books of one chapter each.</summary>
    private static async Task<Comparison> CompareChapters( string before, string after ) => ComparisonEngine.Compare( await ChapterBook( ( "one.xhtml", before ) ), await ChapterBook( ( "one.xhtml", after ) ), new(), ct: TestContext.Current.CancellationToken );
    // Issue #227 (compare footnotes that moved): notes pair by their text and references, never by position, so a note
    // moved to the chapter end, into another file or renumbered is one moved note.
    [ Fact( DisplayName = "Footnotes pair by their text and references, so a note moved to the chapter end, into another file or renumbered is one moved note" ) ]
    public async Task PairsMovedNotes()
    {
        var before = await ChapterBook( ( "one.xhtml", $"<p>Kant begins{Reference( "r1", "#n1", "1" )} the critique.</p>{Note( "n1", FirstNote )}<p>He continues{Reference( "r2", "#n2", "2" )} with taste.</p>{Note( "n2", SecondNote )}<p>Closing words of the chapter here.</p>" ) );
        var after = await ChapterBook( ( "one.xhtml", $"<p>Kant begins{Reference( "r1", "#n1", "1" )} the critique.</p><p>He continues{Reference( "r2", "notes.xhtml#n2", "3" )} with taste.</p><p>Closing words of the chapter here.</p>{Note( "n1", FirstNote.Replace( "judgement", "judgment" ) )}" ),
            ( "notes.xhtml", Note( "n2", SecondNote ) ) );
        var comparison = ComparisonEngine.Compare( before, after, new(), ct: TestContext.Current.CancellationToken );
        Assert.True( comparison.Changes.Count == 0, "Moved or renumbered footnotes changed the running text" );
        var pairs = FootnotePairing.Of( comparison, ct: TestContext.Current.CancellationToken );
        Assert.True( pairs.Count == 2
            && pairs.All( pair => pair.Original is not null
            && pair.Revision is not null ),
            "The moved notes were not paired: " + string.Join( "; ", pairs.Select( pair => $"{pair.Original?.Body.Id}/{pair.Revision?.Body.Id} {pair.Changes}" ) ) );
        Assert.True( pairs[ 0 ].Changes == ( FootnoteChange.Moved | FootnoteChange.TextChanged )
            && pairs[ 1 ].Changes == ( FootnoteChange.Moved | FootnoteChange.Renumbered ),
            $"The moved notes did not report their own changes: {pairs[ 0 ].Changes}, {pairs[ 1 ].Changes}" );
        var findings = SemanticInspector.CompareSemantics( before, after, cancellationToken: TestContext.Current.CancellationToken ).Select( row => row.Name ).ToArray();
        Assert.True( findings.Count( name => name == "Footnote moved" ) == 2
            && findings.Count( name => name == "Footnote label changed" ) == 1
            && findings.Count( name => name == "Footnote text changed" ) == 1
            && !findings.Any( name => name is "Footnote removed" or "Footnote added" ),
            "The semantic audit did not report the moved notes once each: " + string.Join( ", ", findings ) );
        var notes = ComparisonClassifier.Classify( comparison, ct: TestContext.Current.CancellationToken ).Observations.Where( row => row.Aspect == ChangeAspect.Footnote ).ToArray();
        var moved = notes.Where( row => row.Evidence == ChangeEvidence.FootnoteMoved ).ToArray();
        Assert.True( moved.Length == 2
            && notes.Count( row => row.Evidence == ChangeEvidence.FootnoteRenumbered ) == 1
            && notes.All( row => row.Evidence != ChangeEvidence.FootnoteTextChanged )
            && moved.All( row => row.Original is not null
            && row.Revision is not null
            && row.OriginalReference is not null
            && row.RevisionReference is not null ),
            "A moved note was not one change reaching both its references and notes: " + string.Join( "; ", notes.Select( row => $"{row.Evidence} {row.Excerpt}" ) ) );
        Assert.True( moved[ 0 ].Excerpt.Contains( "judgement" )
            && moved[ 0 ].Excerpt.Contains( "judgment" ), "The moved note did not show the text change inside it: " + moved[ 0 ].Excerpt );
        Assert.True( moved[ 1 ].Revision!.Path == "notes.xhtml"
            && moved[ 1 ].RevisionReference!.Path == "one.xhtml", "The moved note's sources did not reach its new file and its reference" );
    }

    // Issue #227 (compare footnotes that moved): a note that an unmarked edition keeps in its running text is found
    // there, so that running-text change is one moved footnote instead of missing words.
    [ Fact( DisplayName = "A note that an unmarked edition keeps in its running text is found there and that running-text change is a moved footnote" ) ]
    public async Task TracksInlineNotes()
    {
        var marked = $"<p>Kant begins{Reference( "r1", "#n1", "1" )} the critique.</p><p>He continues with taste.</p>{Note( "n1", FirstNote )}";
        var comparison = await CompareChapters( $"<p>Kant begins the critique.</p><p>1 {FirstNote}</p><p>He continues with taste.</p><p>A removed note: {SecondNote}</p>", marked );
        var pair = FootnotePairing.Of( comparison, ct: TestContext.Current.CancellationToken ).Single();
        Assert.True( pair is { Original: null, Revision: not null, OriginalPassage: not null, Changes: FootnoteChange.OutOfText }, $"The note kept in running text was not found there: {pair.Changes} at {pair.OriginalPassage}" );
        var assessments = comparison.Changes.Select( change => ( Change: change, Assessment: comparison.AssessmentOf( change ) ) ).ToArray();
        var noteChange = assessments.Single( entry => entry.Change.BeforeText.Contains( "explains" ) );
        Assert.True( noteChange.Assessment is { Aspect: ChangeAspect.Footnote, Evidence: ChangeEvidence.FootnoteMovedOutOfText, Suggested: true }, $"The running-text note was assessed as {noteChange.Assessment}" );
        Assert.True( assessments.Single( entry => entry.Change.BeforeText.Contains( "sublime" ) ).Assessment.Aspect == ChangeAspect.MissingWords, "Running text that no note holds was assessed as a moved footnote" );
        var rows = ComparisonClassifier.Classify( comparison, ct: TestContext.Current.CancellationToken ).Observations;
        Assert.True( rows.Count( row => row.Evidence == ChangeEvidence.FootnoteMovedOutOfText ) >= 2
            && rows.All( row => !row.Excerpt.Contains( "explains" )
            || row.Aspect == ChangeAspect.Footnote ),
            "The running-text note was not described as a moved footnote" );
        var unmatched = await CompareChapters( "<p>Kant begins the critique.</p><p>He continues with taste.</p>", marked );
        Assert.True( FootnotePairing.Of( unmatched, ct: TestContext.Current.CancellationToken ).Single().Changes == FootnoteChange.Added, "A note missing from the other book's running text was not reported as added" );
    }

    // Issue #500 (TD-53): a note keeps its words and place in immutable arrays, whose own equality compares array identity.
    // The note compares and hashes them by content, so two pairings of one comparison, which read every note's words into
    // new arrays, give equal notes and pairs, while the notes of different bodies stay different.
    [ Fact( DisplayName = "Pairing the same comparison twice gives equal notes and pairs, and notes of different bodies differ" ) ]
    public async Task PairsNotesDeterministically()
    {
        var chapter = $"<p>Kant begins{Reference( "r1", "#n1", "1" )} the critique.</p>{Note( "n1", FirstNote )}<p>He continues{Reference( "r2", "#n2", "2" )} with taste.</p>{Note( "n2", SecondNote )}";
        var comparison = await CompareChapters( chapter, chapter );
        var first = FootnotePairing.Pair( comparison.Before, comparison.After, ct: TestContext.Current.CancellationToken );
        var second = FootnotePairing.Pair( comparison.Before, comparison.After, ct: TestContext.Current.CancellationToken );
        Assert.True( first.Count == 2
            && first.SequenceEqual( second )
            && first.Select( pair => pair.GetHashCode() ).SequenceEqual( second.Select( pair => pair.GetHashCode() ) ),
            "Two pairings of one comparison gave different notes" );
        Assert.True( first[ 0 ].Original != first[ 1 ].Original && first[ 0 ].Original != first[ 0 ].Revision, "Notes of different bodies compared equal" );
    }
}
