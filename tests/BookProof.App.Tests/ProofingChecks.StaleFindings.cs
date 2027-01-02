using Vipl.BookProof.Proofing.Localization;
using TextEditor = AvaloniaEdit.TextEditor;

namespace Vipl.BookProof.App.Tests;

public sealed partial class ProofingChecks
{
    // #756: "Jump from each profile to its file and range. ... Stop and rerun after an edit. Mark stale findings and confirm the
    // corrected issue disappears." Before, the proofing findings left the table with the first edit, unlike those of the audit.
    [ AvaloniaFact( DisplayName = "Proofing and accessibility findings lead to their ranges, stay listed as stale after an edit and lose the corrected one in the next check" ) ]
    [ Trait( "Category", "WindowsAcceptance" ) ]
    public void StaleFindingsStayUntilTheNextCheck()
    {
        const string head = "<html xmlns='http://www.w3.org/1999/xhtml' lang='en'><head><title>Findings</title></head><body>";
        const string first = head + "<p>A picture <img src='a.png'/> here.</p></body></html>";
        const string second = head + "<p>One ﬀ and one ﬃ.</p></body></html>";
        var studio = OpenTwoChapterRevision( first, second );
        studio.DialogAnswers.AccessibilityFindings = _ => Task.FromResult<AccessibilityAuditFinding?>( null );
        Execute( studio, "workspace-review", "accessibility-audit", "focus-validation" );
        SelectAccessibilityProblemCategory( studio );
        Assert.Equal( 2, ReadProofingCandidates( studio, "proof-typography" ).Length );
        if ( studio.ToolDock!.IsHidden( "issues" ) )
        {
            Execute( studio, "panel-issues" );
        }
        var problems = Find<ListBox>( studio, "StudioProblems" );
        var proofing = Find<ListBox>( studio, "StudioProofingIssues" );
        var basis = Find<TextBlock>( studio, "StudioProofingIssueBasis" );
        var counter = Find<TextBlock>( studio, "StudioProofingIssueCount" );

        proofing.SelectedIndex = 0;
        Execute( studio, "proof-issue-reveal" );
        Assert.Equal( ( "second.xhtml", "ﬀ" ), Revealed() );
        problems.SelectedItem = problems.Items.OfType<AccessibilityAuditFinding>().Single();
        Find<Button>( studio, "StudioProblemOpenSource" ).RaiseEvent( new RoutedEventArgs( Button.ClickEvent ) );
        Pump( studio.WhenIdleAsync() );
        Assert.Equal( ( "book.xhtml", "<img src='a.png'/>" ), Revealed() );

        // The first ligature and the picture are corrected in drafts.
        Draft( "book.xhtml", first.Replace( "<img ", "<img alt='A tree' ", StringComparison.Ordinal ) );
        Draft( "second.xhtml", second.Replace( "ﬀ", "ff", StringComparison.Ordinal ) );
        Pump( studio.WhenIdleAsync() );
        Assert.Equal( [ "ﬀ True", "ﬃ True" ], Listed() );
        Assert.True( basis.Text == ProofingText.ProofingFindingsStale && counter.Text == UiText.Format( ReviewText.ChangeIndexTotal, 1, 2 ), basis.Text + " " + counter.Text );
        SaveCapture( studio, "win19-756-stale-findings.png" );
        Assert.Contains( FindingsText.FindingStatusStale, proofing.Items[ 0 ]!.ToString(), StringComparison.Ordinal );
        proofing.SelectedIndex = 1;
        Assert.False( Find<ListBox>( studio, "StudioProofingSuggestions" ).IsVisible );
        Assert.All( [ "proof-issue-reveal", "replace-proof-issue", "ignore-once", "ignore-all" ],
            command => Assert.Equal( ProofingText.ProofingQueueRequiresCheck, studio.CommandUnavailable( command ) ) );
        Assert.Single( problems.Items );
        Assert.Equal( FindingsText.AccessibilityFindingsStale, studio.CommandUnavailable( "problem-next" ) );

        Assert.Single( ReadProofingCandidates( studio, "proof-typography" ) );
        Assert.Equal( [ "ﬃ False" ], Listed() );
        Assert.NotEqual( ProofingText.ProofingFindingsStale, basis.Text );
        Execute( studio, "accessibility-audit" );
        Assert.Empty( problems.Items );
        CheckTwoChapterSources( studio, first, second );
        return;

        ( string? Path, string Selection ) Revealed() => ( studio.State.ActivePath, CurrentEditor().SelectedText );

        TextEditor CurrentEditor() => studio.Views[ BookSide.Revision ].Editors[ studio.State.ActivePath! ];

        void Draft( string path, string text ) => studio.Session.UpdateDraft( studio.Session.Open( BookSide.Revision, path ), text );

        string[] Listed() => [ .. proofing.Items.OfType<ViewChoice<ProofingFindingRow>>().Select( row => $"{row.Value.Finding.MatchText} {row.Value.Stale}" ) ];
    }
}
