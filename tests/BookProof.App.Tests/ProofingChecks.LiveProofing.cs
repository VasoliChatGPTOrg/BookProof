using Vipl.BookProof.Proofing.Localization;

namespace Vipl.BookProof.App.Tests;

public sealed partial class ProofingChecks
{
    [ AvaloniaFact( DisplayName = "Live proofing debounces draft changes without moving the caret and cancels for invalid, disabled or closed sources" ) ]
    public void CheckLiveProofing()
    {
        const string source = "<html xmlns='http://www.w3.org/1999/xhtml' lang='en'><head><title>Live</title></head><body>"
            + "<p>An office.</p><p>Untouched ﬀ.</p></body></html>";
        var studio = OpenRevisionSource( source );
        var code = PlaceCodeCaret( studio, BookSide.Revision, "book.xhtml", "office", 1 );
        var message = Find<TextBlock>( studio, "StudioLiveProofingStatus" );
        Execute( studio, "proof-live" );
        var updated = source.Replace( "office", "oﬃce", StringComparison.Ordinal );
        code.Text = updated;
        var caret = code.CaretOffset;
        Pump( studio.WhenSettledAsync() );
        Assert.True( code.CaretOffset == caret && message.Text == UiText.Format( ProofingText.ProofingRunCount, 1 ) );
        Assert.Equal( "ﬃ", ReadProofingCandidates( studio, "issue-navigation" ).Single().MatchText );

        code.Text = "<html";
        Pump( studio.WhenSettledAsync() );
        Assert.True( message.Text == ProofingText.LiveProofingInvalidDraft );
        code.Text = updated;
        var superseded = studio.LiveProofingTask;
        Execute( studio, "proof-live" );
        Pump( superseded );
        Assert.False( message.IsVisible );
        Execute( studio, "proof-live" );
        studio.Answers.CloseDocument = _ => Task.FromResult( ConfirmationChoice.Discard );
        var closing = studio.LiveProofingTask;
        Pump( studio.CloseDocumentTabAsync( new( BookSide.Revision, "book.xhtml" ) ) );
        Pump( closing );
        Execute( studio, "issue-navigation" );
        Assert.True( studio.GlobalStatus.Text == ProofingText.ProofingQueueRequiresCheck );
        Assert.True( studio.Session.Project.After!.GetDocumentSource( "book.xhtml" ) == source );
    }
}
