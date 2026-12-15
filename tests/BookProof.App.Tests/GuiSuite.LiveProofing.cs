using Vipl.BookProof.Proofing.Localization;

namespace Vipl.BookProof.App.Tests;

internal sealed partial class GuiSuite
{
    private void CheckLiveProofing()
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
        Pump( () => studio.LiveProofingTask );
        Check( code.CaretOffset == caret && message.Text == UiText.Format( ProofingText.ProofingRunCount, 1 ) );
        Check( ReadProofingCandidates( studio, "issue-navigation" ).Single().MatchText == "ﬃ" );

        code.Text = "<html";
        Pump( () => studio.LiveProofingTask );
        Check( message.Text == UiText.LiveProofingInvalidDraft );
        code.Text = updated;
        var superseded = studio.LiveProofingTask;
        Execute( studio, "proof-live" );
        Pump( superseded );
        Check( !message.IsVisible );
        Execute( studio, "proof-live" );
        studio.Answers.CloseDocument = _ => Task.FromResult( ConfirmationChoice.Discard );
        var closing = studio.LiveProofingTask;
        Pump( studio.CloseDocumentTabAsync( new( BookSide.Revision, "book.xhtml" ) ) );
        Pump( closing );
        Execute( studio, "issue-navigation" );
        Check( studio.GlobalStatus.Text == ProofingText.ProofingQueueRequiresCheck );
        Check( studio.Session.Project.After!.GetDocumentSource( "book.xhtml" ) == source );
        studio.CloseTestSession();
    }
}
