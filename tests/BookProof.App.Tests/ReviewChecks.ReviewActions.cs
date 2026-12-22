using Avalonia.Automation;
using Vipl.BookProof.Core.Localization;
using Vipl.BookProof.Projects.Localization;

namespace Vipl.BookProof.App.Tests;

public sealed partial class ReviewChecks
{
    /// <summary>Writes the correction of the selected change and applies it with Apply plus Next.</summary>
    private static void ApplyCorrectionAndNext( StudioWindow studio, string? correction )
    {
        Find<TextBox>( studio, "StudioAfterChange" ).Text = correction;
        Execute( studio, "apply-next" );
    }

    [ AvaloniaFact( DisplayName = "Accept Revision keeps book bytes and ignores the unapplied correction field while recording the selected decision" ) ]
    public void AcceptRevisionKeepsBookBytes()
    {
        var ( studio, original, revision ) = OpenReviewComparison();
        var originalBytes = Snapshot( original );
        var revisionBytes = Snapshot( revision );
        var list = Find<ListBox>( studio, "StudioChanges" );
        var selected = ( TextChange ) list.SelectedItem!;
        Find<TextBox>( studio, "StudioAfterChange" ).Text = "unapplied correction";
        Execute( studio, "accept" );
        Assert.True( studio.Session.Project.Reviewed.Contains( selected.Fingerprint ), "Accept did not record the decision" );
        Assert.True( Preserved( original, originalBytes ) && Preserved( revision, revisionBytes ), "Accept changed book bytes" );
        Assert.True( ReferenceEquals( revision, studio.Session.Project.After ) && !studio.Session.HasDrafts, "Accept applied content or created drafts" );
        var labels = studio.Commands[ "accept" ].OfType<Button>().Select( button => button.Content ).OfType<Panel>()
            .SelectMany( panel => panel.Children.OfType<TextBlock>() );
        Assert.True( labels.Any( label => label.Text == ReviewText.RibbonConfirmChange ), "The visible review action did not identify confirmation" );
        Assert.Contains( studio.Commands[ "accept" ].OfType<Button>(), button => AutomationProperties.GetHelpText( button ) == ReviewText.AcceptKeepsTheRevision );
    }

    [ AvaloniaFact( DisplayName = "Apply plus Next commits a correction before advancing even when that hunk still differs from Original" ) ]
    public void ApplyPlusNextCommitsCorrection()
    {
        var ( studio, _, revision ) = OpenReviewComparison();
        var list = Find<ListBox>( studio, "StudioChanges" );
        Assert.True( list.ItemCount == 2, "The review fixture did not contain two hunks" );
        var following = list.Items.OfType<TextChange>().Last().Fingerprint;
        list.SelectedIndex = 0;
        Pump( studio.WhenIdleAsync() );
        ApplyCorrectionAndNext( studio, "final wording" );
        Assert.True( studio.Session.Project.After!.GetDocumentSource( "book.xhtml" ).Contains( "final wording", StringComparison.Ordinal ), "Selection advanced before correction was committed" );
        Assert.True( ( list.SelectedItem as TextChange )?.Fingerprint == following, "Apply plus Next retained the corrected hunk" );
        Assert.True( list.Items.OfType<TextChange>().Any( change => change.AfterText.Contains( "final", StringComparison.Ordinal ) ), "The remaining difference was silently accepted" );
        Execute( studio, "undo" );
        Assert.True( studio.Session.Project.After.GetDocumentSource( "book.xhtml" ) == revision.GetDocumentSource( "book.xhtml" ), "One Undo did not restore the preceding Revision" );
    }

    [ AvaloniaFact( DisplayName = "Apply plus Next follows the displayed file groups and never selects a change hidden by the text filter" ) ]
    public void ApplyPlusNextFollowsDisplayedFileGroups()
    {
        var ( original, revision ) = ReviewBooks( "OCR error addedword", "Paragraph :" );
        var studio = OpenComparison( original, revision );
        Execute( studio, "group-changes-file" );
        var list = Find<ListBox>( studio, "StudioChanges" );
        var visible = list.Items.OfType<TextChange>().ToArray();
        Assert.True( visible.Length == 2 && visible[ 0 ].BeforeStart > visible[ 1 ].BeforeStart, "The fixture did not reverse comparison order through grouping" );
        list.SelectedIndex = 0;
        Pump( studio.WhenIdleAsync() );
        ApplyCorrectionAndNext( studio, "changed" );
        Assert.True( ( list.SelectedItem as TextChange )?.Fingerprint == visible[ 1 ].Fingerprint, "Next ignored the displayed queue order" );
        Find<TextBox>( studio, "StudioChangeSearch" ).Text = "book.xhtml";
        Dispatcher.UIThread.RunJobs();
        var selected = ( TextChange ) list.SelectedItem!;
        var book = studio.Session.Project.After;
        Execute( studio, "apply-next" );
        Assert.True( list.ItemCount == 1 && ( list.SelectedItem as TextChange )?.Fingerprint == selected.Fingerprint, "An unchanged correction navigated to a hidden hunk" );
        Assert.True( ReferenceEquals( book, studio.Session.Project.After ), "An unchanged correction replaced the book" );
    }

    [ AvaloniaFact( DisplayName = "A failed correction retains its selection correction text drafts and history while Accept remains review-only" ) ]
    public void FailedCorrectionKeepsDrafts()
    {
        var ( studio, _, revision ) = OpenReviewComparison();
        var list = Find<ListBox>( studio, "StudioChanges" );
        var selected = ( TextChange ) list.SelectedItem!;
        var correction = Find<TextBox>( studio, "StudioAfterChange" );
        correction.Text = "\0";
        Execute( studio, "apply-next" );
        Assert.True( ( list.SelectedItem as TextChange )?.Fingerprint == selected.Fingerprint && correction.Text == "\0", "A rejected correction lost the current edit or selection" );
        Assert.True( ReferenceEquals( revision, studio.Session.Project.After ) && !studio.Session.CanUndo, "A rejected correction changed source or history" );
        var buffer = AppendToDraft( studio, "book.xhtml", "<broken>" );
        var draft = buffer.Draft;
        Execute( studio, "restore" );
        Assert.True( studio.GlobalStatus.Text == ErrorText.Format( ProjectsErrors.FixOrDiscardTheInvalidDraftOf, "book.xhtml" ), "The blocked correction did not explain the pending draft policy" );
        Assert.True( buffer.Draft == draft && ( list.SelectedItem as TextChange )?.Fingerprint == selected.Fingerprint, "A blocked Restore lost the source draft or current hunk" );
        Execute( studio, "accept" );
        Assert.True( buffer.Draft == draft && studio.Session.Project.Reviewed.Contains( selected.Fingerprint ), "Accept did not retain the unapplied source draft" );
    }
}
