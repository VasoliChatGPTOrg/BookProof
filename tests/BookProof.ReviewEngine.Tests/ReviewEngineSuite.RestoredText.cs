using Xunit;

namespace Vipl.BookProof.ReviewEngine.Tests;

public sealed partial class ReviewEngineSuite
{
    /// <summary>One case on each line: two texts with an arrow between them. ⏎ stands for a line end of the source.</summary>
    private static TheoryData<string, string> Cases( string lines )
    {
        TheoryData<string, string> cases = [];
        foreach ( var line in lines.Split( '\n' ) )
        {
            var texts = line.TrimEnd().Replace( '⏎', '\n' ).Split( "  =>  " );
            cases.Add( texts[ 0 ], texts[ 1 ] );
        }

        return cases;
    }

    private static async Task<string> RestoredAsync( string original, string revision, CompareOptions options )
    {
        var ( before, after ) = await ChapterPair( original, revision );
        var session = ReviewSession( before, after, options );
        for ( var comparison = Fresh(); comparison.Changes.Count > 0; comparison = Fresh() )
        {
            var remaining = comparison.Changes.Count;
            await session.ReviewChangeAsync( comparison, comparison.Changes[ 0 ], ChangeReviewAction.RestoreOriginal, ct: TestContext.Current.CancellationToken );
            Assert.True( Fresh().Changes.Count < remaining, "Restoring a difference left it in the comparison: " + Body() );
        }

        return Body();

        Comparison Fresh() => ComparisonEngine.Compare( session.Project.Before!, session.Project.After!, options, ct: TestContext.Current.CancellationToken );

        string Body() => session.Project.After!.Documents.Single().Dom.Body!.InnerHtml.Trim();
    }

    // Issue #34 (REVIEW-05): "Reject/Restore original restores the exact baseline hunk." A comma that recognition had lost came back
    // as "Alpha ,beta", the end of a paragraph came back at the beginning of the next one, and a lost paragraph was joined to its
    // neighbor. The comparison, which ignores white space, then reported equal books.
    public static TheoryData<string, string> RestoredWordsCases => Cases(
        """
        <p>Alpha, beta gamma.</p>  =>  <p>Alpha beta gamma.</p>
        <p>Alpha “beta” gamma.</p>  =>  <p>Alpha “beta gamma.</p>
        <p>Alpha (beta) gamma.</p>  =>  <p>Alpha beta) gamma.</p>
        <p>Alpha — beta gamma.</p>  =>  <p>Alpha beta gamma.</p>
        <p>1,000 men</p>  =>  <p>1 000 men</p>
        <p>Alpha beta gamma.</p>  =>  <p>Alpha beta gamma</p>
        <p>Alpha beta gamma.</p><p>Next.</p>  =>  <p>Alpha beta gamma</p><p>Next.</p>
        <p>Alpha beta gamma</p><p>Next one.</p>  =>  <p>Alpha beta</p><p>Next one.</p>
        <h1>Title here</h1><p>Alpha beta.</p>  =>  <h1>Title</h1><p>Alpha beta.</p>
        <p>Alpha beta<br>gamma.</p>  =>  <p>Alpha<br>gamma.</p>
        <p>Alpha<br>beta<br>gamma.</p>  =>  <p>Alpha<br>gamma.</p>
        <p>Alpha <i>beta gamma</i> delta.</p>  =>  <p>Alpha <i>beta</i> delta.</p>
        <p>Alpha <i>beta gamma</i> delta.</p>  =>  <p>Alpha <i>gamma</i> delta.</p>
        """ );

    [ Theory( DisplayName = "Restore Original puts lost text back into its paragraph with its spacing" ) ]
    [ MemberData( nameof( RestoredWordsCases ) ) ]
    public async Task RestoredWords( string original, string revision ) => Assert.Equal( original, await RestoredAsync( original, revision, new() ) );

    // Issue #34 (REVIEW-05), as above: the baseline of a lost paragraph is a paragraph, also inside a list, beside a quotation, and
    // when the revision has joined its neighbors.
    public static TheoryData<string, string> RestoredParagraphsCases => Cases(
        """
        <p>One two.</p><p>Lost here.</p><p>Three four.</p>  =>  <p>One two.</p><p>Three four.</p>
        <p>One two.</p>⏎<p>Lost here.</p>⏎<p>Three four.</p>  =>  <p>One two.</p>⏎<p>Three four.</p>
        <p>One two.</p><p>Lost here.</p><p>Three four.</p>  =>  <p>One two. Three four.</p>
        <p>One two</p><p>three four.</p><p>Five six.</p>  =>  <p>One</p><p>four.</p><p>Five six.</p>
        <ul><li>One two.</li><li>Lost here.</li></ul><p>Three.</p>  =>  <ul><li>One two.</li></ul><p>Three.</p>
        <blockquote><p>One two.</p></blockquote><p>Lost here.</p><blockquote><p>Three.</p></blockquote>  =>  <blockquote><p>One two.</p></blockquote><blockquote><p>Three.</p></blockquote>
        <p class="text">One two.</p><p class="text">Lost here.</p><p class="text">End.</p>  =>  <p class="text">One two.</p><p class="text">End.</p>
        """ );

    [ Theory( DisplayName = "Restore Original returns a lost paragraph as a paragraph" ) ]
    [ MemberData( nameof( RestoredParagraphsCases ) ) ]
    public async Task RestoredParagraphs( string original, string revision ) => Assert.Equal( original, await RestoredAsync( original, revision, new() ) );

    // Issue #34 (REVIEW-05), as above: a running head that the original does not have leaves no doubled space and no empty paragraph,
    // which the comparison cannot show.
    public static TheoryData<string, string> RemovedStrayTextCases => Cases(
        """
        <p>Alpha beta gamma.</p>  =>  <p>Alpha beta stray gamma.</p>
        <p>Alpha beta gamma.</p>  =>  <p>Alpha beta gamma. stray</p>
        <p>Alpha beta gamma.</p>  =>  <p>stray Alpha beta gamma.</p>
        <p>Alpha beta gamma.</p>  =>  <p>Alpha beta <i>stray</i> gamma.</p>
        <p>One two.</p><p>Three four.</p>  =>  <p>One two.</p><p>Running head 12</p><p>Three four.</p>
        <p>One two.</p>⏎<p>Three four.</p>  =>  <p>One two.</p>⏎<p>Running head 12</p>⏎<p>Three four.</p>
        <p>Alpha<br>gamma.</p>  =>  <p>Alpha<br>stray<br>gamma.</p>
        """ );

    [ Theory( DisplayName = "Restore Original takes stray text out with the paragraph and the space that only it had" ) ]
    [ MemberData( nameof( RemovedStrayTextCases ) ) ]
    public async Task RemovedStrayText( string original, string revision ) => Assert.Equal( original, await RestoredAsync( original, revision, new() ) );

    // Issue #34 (REVIEW-05): an empty paragraph that is the target of a link, or that holds a picture, is no leftover of the text.
    public static TheoryData<string, string> KeptParagraphsCases => Cases(
        """
        <p id="target">stray</p>  =>  <p id="target"></p>
        <p>stray<img src="a.png" alt=""></p>  =>  <p><img src="a.png" alt=""></p>
        """ );

    [ Theory( DisplayName = "Taking stray text out keeps a paragraph that is a target or holds a picture" ) ]
    [ MemberData( nameof( KeptParagraphsCases ) ) ]
    public async Task KeptParagraphs( string stray, string kept ) =>
        Assert.Equal( "<p>One.</p>" + kept + "<p>Two.</p>", await RestoredAsync( "<p>One.</p><p>Two.</p>", "<p>One.</p>" + stray + "<p>Two.</p>", new() ) );

    // Issue #34 (REVIEW-05): a missing note has no paragraph of its own in the revision. Its text used to become the beginning of the next note.
    [ Fact( DisplayName = "Restore Original refuses a note that is missing as a whole and leaves the other notes alone" ) ]
    public async Task MissingNote()
    {
        const string first = "<p>Text.</p><aside id=\"a\" epub:type=\"footnote\"><p>First note.</p></aside>";
        var ( before, after ) = await ChapterPair( first + "<aside id=\"b\" epub:type=\"footnote\"><p>Second one.</p></aside><aside id=\"c\" epub:type=\"footnote\"><p>Third.</p></aside>",
            first + "<aside id=\"c\" epub:type=\"footnote\"><p>Third.</p></aside>" );
        var options = new CompareOptions( Scope: TextScope.Footnotes );
        var session = ReviewSession( before, after, options );
        var source = after.GetDocumentSource( "chapter.xhtml" );
        var comparison = ComparisonEngine.Compare( before, after, options, ct: TestContext.Current.CancellationToken );
        await Assert.ThrowsAnyAsync<InvalidOperationException>( () =>
            session.ReviewChangeAsync( comparison, comparison.Changes.Single(), ChangeReviewAction.RestoreOriginal, ct: TestContext.Current.CancellationToken ) );
        Assert.Equal( source, session.Project.After!.GetDocumentSource( "chapter.xhtml" ) );
    }

    // Issue #37 (REVIEW-10) keeps decisions with unchanged content. A lost sentence can be cut out with the full stop before it or with its
    // own; the diff changed the cut when another difference went away, and the accepted sentence was asked again.
    [ Fact( DisplayName = "A lost paragraph is one whole difference and keeps its decision when another difference is corrected" ) ]
    public async Task StableCut()
    {
        var ( before, after ) = await ChapterPair( "<p>Alpha beta.</p><p>Lost one here.</p><p>Gamma delta.</p><p>End.</p>", "<p>Alpho beta.</p><p>Gamma delta.</p><p>End.</p>" );
        var session = ReviewSession( before, after, new() );
        var comparison = ComparisonEngine.Compare( before, after, new(), ct: TestContext.Current.CancellationToken );
        var lost = comparison.Changes.Single( change => change.AfterLength == 0 );
        Assert.Equal( "Lost one here.", lost.BeforeText );

        // A project that an earlier version saved names the cut that the diff made.
        Assert.NotNull( lost.FormerFingerprint );
        session.ReplaceReviewDecisions( [ lost.FormerFingerprint ] );
        Assert.True( session.RetainReviewed( comparison, BookRevision.Capture( before ), BookRevision.Capture( after ) ) );
        Assert.Equal( [ lost.Fingerprint ], session.Project.Reviewed );

        await session.ReviewChangeAsync( comparison, comparison.Changes.Single( change => change != lost ), ChangeReviewAction.RestoreOriginal, ct: TestContext.Current.CancellationToken );
        Assert.Equal( [ lost.Fingerprint ], session.Project.Reviewed );
    }
}
