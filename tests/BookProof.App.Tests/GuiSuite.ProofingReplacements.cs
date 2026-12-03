using Vipl.BookProof.App.Dialogs.Proofing;

namespace Vipl.BookProof.App.Tests;

internal sealed partial class GuiSuite
{
    private void CheckBatchProofingReplacement()
    {
        const string chapter = "<html xmlns='http://www.w3.org/1999/xhtml' lang='en'><head><title>Proofing</title></head><body>";
        const string first = chapter + "<p><em>ﬀ</em> first</p></body></html>";
        const string second = chapter + "<p>Then ﬀ and ﬀ.</p></body></html>";
        var studio = OpenTwoChapterRevision( first, second );
        SelectFirst();
        var ( stale, pending ) = OpenTextDialog<ProofingReplacementSelectionDialog>( studio, "replace-all-proof" );
        var buffer = studio.Session.Open( BookSide.Revision, "second.xhtml" );
        var draft = second + "<!-- edited after the preview -->";
        studio.Session.UpdateDraft( buffer, draft );
        InvokeTextDialogButton( stale, UiText.Apply, pending );
        Check( buffer.Draft == draft && studio.GlobalStatus.Text == UiText.ProofingQueueRequiresCheck );
        CheckTwoChapterSources( studio, first, second );
        studio.Session.UpdateDraft( buffer, second );

        SelectFirst();
        var ( confirmed, applying ) = OpenTextDialog<ProofingReplacementSelectionDialog>( studio, "replace-all-proof" );
        var list = Find<ListBox>( confirmed, "ProofingReplacementChoices" );
        Check( list.SelectedItems?.Count == 3 );
        list.SelectedItems!.Remove( list.Items[ 2 ] );
        InvokeTextDialogButton( confirmed, UiText.Apply, applying );
        CheckTwoChapterSources( studio, first.Replace( "ﬀ", "ff", StringComparison.Ordinal ), second.Replace( "Then ﬀ", "Then ff", StringComparison.Ordinal ) );
        Check( ReadProofingCandidates( studio, "issue-navigation" ).Single().Path == "second.xhtml" );
        Execute( studio, "undo" );
        CheckTwoChapterSources( studio, first, second );
        studio.CloseTestSession();

        void SelectFirst()
        {
            Check( ReadProofingCandidates( studio ).Length == 3 );
            Execute( studio, "proof-issue-next" );
        }
    }
}
