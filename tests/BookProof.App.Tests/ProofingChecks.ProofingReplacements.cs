using Vipl.BookProof.Proofing.Localization;

namespace Vipl.BookProof.App.Tests;

public sealed partial class ProofingChecks
{
    [ AvaloniaFact( DisplayName = "Batch proofing rejects a changed draft, then commits the selected cross-chapter matches together" ) ]
    public void CheckBatchProofingReplacement()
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
        Assert.True( buffer.Draft == draft && studio.GlobalStatus.Text == ProofingText.ProofingQueueRequiresCheck );
        CheckTwoChapterSources( studio, first, second );
        studio.Session.UpdateDraft( buffer, second );

        SelectFirst();
        var ( confirmed, applying ) = OpenViewDialog<ProofingReplacementSelectionDialog>( studio, "replace-all-proof" );
        var list = Find<ListBox>( confirmed, "ProofingReplacementChoices" );
        Assert.Equal( 3, list.SelectedItems?.Count );
        list.SelectedItems!.Remove( list.Items[ 2 ] );
        InvokeTextDialogButton( confirmed, ControlsText.Apply, applying );
        CheckTwoChapterSources( studio, first.Replace( "ﬀ", "ff", StringComparison.Ordinal ), second.Replace( "Then ﬀ", "Then ff", StringComparison.Ordinal ) );
        Assert.Equal( "second.xhtml", ReadProofingCandidates( studio, "issue-navigation" ).Single().Path );
        Execute( studio, "undo" );
        CheckTwoChapterSources( studio, first, second );
        studio.CloseTestSession();
        return;

        void SelectFirst()
        {
            Assert.Equal( 3, ReadProofingCandidates( studio ).Length );
            Execute( studio, "proof-issue-next" );
        }
    }

    // #464 and #646. Confirming the old list cannot authorize a different filter or edit hidden suggestions.
    [ AvaloniaFact( DisplayName = "A pending proofing list loses permission to replace when the visible findings change" ) ]
    public void CheckChangedProofingList()
    {
        const string first = "<html xmlns='http://www.w3.org/1999/xhtml' lang='en'><head><title>One</title></head><body><p>First ﬀ.</p></body></html>";
        var second = first.Replace( "First", "Second", StringComparison.Ordinal );
        var studio = OpenTwoChapterRevision( first, second );
        Assert.Equal( 2, ReadProofingCandidates( studio ).Length );
        Execute( studio, "panel-issues" );
        var history = studio.Session.HistoryCount;
        var ( pending, applying ) = OpenViewDialog<ProofingReplacementSelectionDialog>( studio, "replace-listed-proof" );
        Assert.Equal( 2, Find<ListBox>( pending, "ProofingReplacementChoices" ).ItemCount );
        Find<TextBox>( studio, "StudioProofingIssueSearch" ).Text = "second.xhtml";
        Assert.Equal( 1, Find<ListBox>( studio, "StudioProofingIssues" ).ItemCount );
        InvokeTextDialogButton( pending, ControlsText.Apply, applying );
        Assert.True( studio.Session.HistoryCount == history && studio.GlobalStatus.Text == ProofingText.ProofingQueueRequiresCheck );
        CheckTwoChapterSources( studio, first, second );
    }

    // Issue #464: accepting all suggestions has an explicit scope (the checked scope narrowed by the panel's filters, each
    // occurrence listed and selectable) and stays undoable as one change.
    [ AvaloniaFact( DisplayName = "Accepting the listed suggestions applies only the findings the filters list, in one undoable change" ) ]
    public void CheckListedProofingReplacement()
    {
        const string chapter = "<html xmlns='http://www.w3.org/1999/xhtml' lang='en'><head><title>Proofing</title></head><body>";
        const string first = chapter + "<p><em>ﬀ</em> first</p></body></html>";
        const string second = chapter + "<p>Then ﬀ and ﬀ.</p></body></html>";
        var studio = OpenTwoChapterRevision( first, second );
        Assert.Equal( 3, ReadProofingCandidates( studio ).Length );
        Execute( studio, "panel-issues" );
        Find<TextBox>( studio, "StudioProofingIssueSearch" ).Text = "second.xhtml";
        Assert.True( Find<ListBox>( studio, "StudioProofingIssues" ).ItemCount == 2 && studio.CommandUnavailable( "replace-listed-proof" ) is null,
            "The filtered findings could not be accepted together" );

        var ( dialog, applying ) = OpenViewDialog<ProofingReplacementSelectionDialog>( studio, "replace-listed-proof" );
        var list = Find<ListBox>( dialog, "ProofingReplacementChoices" );
        Assert.True( dialog.Title == ProofingText.RibbonAcceptListedSuggestions && list is { ItemCount: 2, SelectedItems.Count: 2 },
            "The dialog did not list exactly the filtered suggestions" );
        InvokeTextDialogButton( dialog, ControlsText.Apply, applying );
        CheckTwoChapterSources( studio, first, second.Replace( "ﬀ", "ff", StringComparison.Ordinal ) );
        Execute( studio, "undo" );
        CheckTwoChapterSources( studio, first, second );

        Find<TextBox>( studio, "StudioProofingIssueSearch" ).Text = "no such finding";
        Assert.True( studio.CommandUnavailable( "replace-listed-proof" ) is not null, "Accepting was offered with nothing listed" );
    }
}
