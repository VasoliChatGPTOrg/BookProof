using Vipl.BookProof.Core.Localization;

namespace Vipl.BookProof.App.Tests;

internal sealed partial class GuiSuite
{
    private ( Book Original, Book Revision ) ReviewBooks( string first = "OCR mistake", string second = "Paragraph twenty:" )
    {
        var original = NavigationBook();
        var revision = Task.Run( async () =>
        {
            var book = NavigationBook();
            await book.ReplaceDocumentSourceAsync( "book.xhtml", book.GetDocumentSource( "book.xhtml" ).Replace( "OCR error", first, StringComparison.Ordinal ) );
            await book.ReplaceDocumentSourceAsync( "second.xhtml", book.GetDocumentSource( "second.xhtml" ).Replace( "Paragraph 20:", second, StringComparison.Ordinal ) );
            return book;
        } ).GetAwaiter().GetResult();
        return ( original, revision );
    }

    private void ReviewActionChecks()
    {
        Test( "Accept Revision keeps book bytes and ignores the unapplied correction field while recording the selected decision",
            () =>
        {
            var ( original, revision ) = ReviewBooks();
            var studio = OpenComparison( original, revision );
            var originalBytes = Snapshot( original );
            var revisionBytes = Snapshot( revision );
            var list = Find<ListBox>( studio, "StudioChanges" );
            var selected = ( TextChange ) list.SelectedItem!;
            Find<TextBox>( studio, "StudioAfterChange" ).Text = "unapplied correction";
            Execute( studio, "accept" );
            Check( studio.Session.Project.Reviewed.Contains( selected.Fingerprint ), "Accept did not record the decision" );
            Check( Preserved( original, originalBytes ) && Preserved( revision, revisionBytes ), "Accept changed book bytes" );
            Check( ReferenceEquals( revision, studio.Session.Project.After ) && !studio.Session.HasDrafts, "Accept applied content or created drafts" );
            var labels = studio.Commands[ "accept" ].OfType<Button>().Select( button => button.Content ).OfType<Panel>()
                .SelectMany( panel => panel.Children.OfType<TextBlock>() );
            Check( labels.Any( label => label.Text == UiText.RibbonConfirmChange ), "The visible review action did not identify confirmation" );
            Check( studio.Commands[ "accept" ].OfType<Button>().Any( button => Avalonia.Automation.AutomationProperties.GetHelpText( button ) == UiText.AcceptKeepsTheRevision ) );
            studio.CloseTestSession();
        } );

        Test( "Apply plus Next commits a correction before advancing even when that hunk still differs from Original",
            () =>
        {
            var ( original, revision ) = ReviewBooks();
            var studio = OpenComparison( original, revision );
            var list = Find<ListBox>( studio, "StudioChanges" );
            Check( list.ItemCount == 2, "The review fixture did not contain two hunks" );
            var following = list.Items.OfType<TextChange>().Last().Fingerprint;
            list.SelectedIndex = 0;
            Pump( studio.SelectedChangeTask );
            Find<TextBox>( studio, "StudioAfterChange" ).Text = "final wording";
            Execute( studio, "apply-next" );
            Check( studio.Session.Project.After!.GetDocumentSource( "book.xhtml" ).Contains( "final wording", StringComparison.Ordinal ), "Selection advanced before correction was committed" );
            Check( ( list.SelectedItem as TextChange )?.Fingerprint == following, "Apply plus Next retained the corrected hunk" );
            Check( list.Items.OfType<TextChange>().Any( change => change.AfterText.Contains( "final", StringComparison.Ordinal ) ), "The remaining difference was silently accepted" );
            Execute( studio, "undo" );
            Check( studio.Session.Project.After.GetDocumentSource( "book.xhtml" ) == revision.GetDocumentSource( "book.xhtml" ), "One Undo did not restore the preceding Revision" );
            studio.CloseTestSession();
        } );

        Test( "Apply plus Next follows the displayed file groups and never selects a change hidden by the text filter",
            () =>
        {
            var ( original, revision ) = ReviewBooks( "OCR error addedword", "Paragraph :" );
            var studio = OpenComparison( original, revision );
            Execute( studio, "group-changes-file" );
            var list = Find<ListBox>( studio, "StudioChanges" );
            var visible = list.Items.OfType<TextChange>().ToArray();
            Check( visible.Length == 2 && visible[ 0 ].BeforeStart > visible[ 1 ].BeforeStart, "The fixture did not reverse comparison order through grouping" );
            list.SelectedIndex = 0;
            Pump( studio.SelectedChangeTask );
            Find<TextBox>( studio, "StudioAfterChange" ).Text = "changed";
            Execute( studio, "apply-next" );
            Check( ( list.SelectedItem as TextChange )?.Fingerprint == visible[ 1 ].Fingerprint, "Next ignored the displayed queue order" );
            Find<TextBox>( studio, "StudioChangeSearch" ).Text = "book.xhtml";
            Dispatcher.UIThread.RunJobs();
            var selected = ( TextChange ) list.SelectedItem!;
            var book = studio.Session.Project.After;
            Execute( studio, "apply-next" );
            Check( list.ItemCount == 1 && ( list.SelectedItem as TextChange )?.Fingerprint == selected.Fingerprint, "An unchanged correction navigated to a hidden hunk" );
            Check( ReferenceEquals( book, studio.Session.Project.After ), "An unchanged correction replaced the book" );
            studio.CloseTestSession();
        } );

        Test( "A failed correction retains its selection correction text drafts and history while Accept remains review-only",
            () =>
        {
            var ( original, revision ) = ReviewBooks();
            var studio = OpenComparison( original, revision );
            var list = Find<ListBox>( studio, "StudioChanges" );
            var selected = ( TextChange ) list.SelectedItem!;
            var correction = Find<TextBox>( studio, "StudioAfterChange" );
            correction.Text = "\0";
            Execute( studio, "apply-next" );
            Check( ( list.SelectedItem as TextChange )?.Fingerprint == selected.Fingerprint && correction.Text == "\0", "A rejected correction lost the current edit or selection" );
            Check( ReferenceEquals( revision, studio.Session.Project.After ) && !studio.Session.CanUndo, "A rejected correction changed source or history" );
            var buffer = studio.Session.Open( BookSide.Revision, "book.xhtml" );
            studio.Session.UpdateDraft( buffer, buffer.Draft + "<broken>" );
            var draft = buffer.Draft;
            Execute( studio, "restore" );
            Check( studio.GlobalStatus.Text == ErrorText.Format( ErrorText.FixOrDiscardTheInvalidDraftOf, "book.xhtml" ), "The blocked correction did not explain the pending draft policy" );
            Check( buffer.Draft == draft && ( list.SelectedItem as TextChange )?.Fingerprint == selected.Fingerprint, "A blocked Restore lost the source draft or current hunk" );
            Execute( studio, "accept" );
            Check( buffer.Draft == draft && studio.Session.Project.Reviewed.Contains( selected.Fingerprint ), "Accept did not retain the unapplied source draft" );
            studio.CloseTestSession();
        } );
    }
}
