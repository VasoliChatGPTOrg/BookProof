using Vipl.BookProof.Proofing.Localization;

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
        var ( stale, pending ) = OpenViewDialog<ProofingReplacementSelectionDialog>( studio, "replace-all-proof" );
        var buffer = studio.Session.Open( BookSide.Revision, "second.xhtml" );
        const string draft = second + "<!-- edited after the preview -->";
        studio.Session.UpdateDraft( buffer, draft );
        InvokeTextDialogButton( stale, ControlsText.Apply, pending );
        Check( buffer.Draft == draft && studio.GlobalStatus.Text == ProofingText.ProofingQueueRequiresCheck );
        CheckTwoChapterSources( studio, first, second );
        studio.Session.UpdateDraft( buffer, second );

        SelectFirst();
        var ( confirmed, applying ) = OpenViewDialog<ProofingReplacementSelectionDialog>( studio, "replace-all-proof" );
        var list = Find<ListBox>( confirmed, "ProofingReplacementChoices" );
        Check( list.SelectedItems?.Count == 3 );
        list.SelectedItems!.Remove( list.Items[ 2 ] );
        InvokeTextDialogButton( confirmed, ControlsText.Apply, applying );
        CheckTwoChapterSources( studio, first.Replace( "ﬀ", "ff", StringComparison.Ordinal ), second.Replace( "Then ﬀ", "Then ff", StringComparison.Ordinal ) );
        Check( ReadProofingCandidates( studio, "issue-navigation" ).Single().Path == "second.xhtml" );
        Execute( studio, "undo" );
        CheckTwoChapterSources( studio, first, second );
        studio.CloseTestSession();
        return;

        void SelectFirst()
        {
            Check( ReadProofingCandidates( studio ).Length == 3 );
            Execute( studio, "proof-issue-next" );
        }
    }

    private void CheckChangedProofingList()
    {
        const string first = "<html xmlns='http://www.w3.org/1999/xhtml' lang='en'><head><title>One</title></head><body><p>First ﬀ.</p></body></html>";
        var second = first.Replace( "First", "Second", StringComparison.Ordinal );
        var studio = OpenTwoChapterRevision( first, second );
        Check( ReadProofingCandidates( studio ).Length == 2 );
        Execute( studio, "panel-issues" );
        var history = studio.Session.HistoryCount;
        var ( pending, applying ) = OpenViewDialog<ProofingReplacementSelectionDialog>( studio, "replace-listed-proof" );
        Check( Find<ListBox>( pending, "ProofingReplacementChoices" ).ItemCount == 2 );
        Find<TextBox>( studio, "StudioProofingIssueSearch" ).Text = "second.xhtml";
        Check( Find<ListBox>( studio, "StudioProofingIssues" ).ItemCount == 1 );
        InvokeTextDialogButton( pending, ControlsText.Apply, applying );
        Check( studio.Session.HistoryCount == history && studio.GlobalStatus.Text == ProofingText.ProofingQueueRequiresCheck );
        CheckTwoChapterSources( studio, first, second );
        studio.CloseTestSession();
    }

    // Issue #464: accepting all suggestions has an explicit scope (the checked scope narrowed by the panel's filters, each
    // occurrence listed and selectable) and stays undoable as one change.
    private void CheckListedProofingReplacement()
    {
        const string chapter = "<html xmlns='http://www.w3.org/1999/xhtml' lang='en'><head><title>Proofing</title></head><body>";
        const string first = chapter + "<p><em>ﬀ</em> first</p></body></html>";
        const string second = chapter + "<p>Then ﬀ and ﬀ.</p></body></html>";
        var studio = OpenTwoChapterRevision( first, second );
        Check( ReadProofingCandidates( studio ).Length == 3 );
        Execute( studio, "panel-issues" );
        Find<TextBox>( studio, "StudioProofingIssueSearch" ).Text = "second.xhtml";
        Check( Find<ListBox>( studio, "StudioProofingIssues" ).ItemCount == 2 && studio.CommandUnavailable( "replace-listed-proof" ) is null,
            "The filtered findings could not be accepted together" );

        var ( dialog, applying ) = OpenViewDialog<ProofingReplacementSelectionDialog>( studio, "replace-listed-proof" );
        var list = Find<ListBox>( dialog, "ProofingReplacementChoices" );
        Check( dialog.Title == ProofingText.RibbonAcceptListedSuggestions && list is { ItemCount: 2, SelectedItems.Count: 2 },
            "The dialog did not list exactly the filtered suggestions" );
        InvokeTextDialogButton( dialog, ControlsText.Apply, applying );
        CheckTwoChapterSources( studio, first, second.Replace( "ﬀ", "ff", StringComparison.Ordinal ) );
        Execute( studio, "undo" );
        CheckTwoChapterSources( studio, first, second );

        Find<TextBox>( studio, "StudioProofingIssueSearch" ).Text = "no such finding";
        Check( studio.CommandUnavailable( "replace-listed-proof" ) is not null, "Accepting was offered with nothing listed" );
        studio.CloseTestSession();
    }
}
