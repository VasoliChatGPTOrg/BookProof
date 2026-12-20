using Avalonia.Automation;

namespace Vipl.BookProof.App.Tests;

internal sealed partial class GuiSuite
{
    // Shared by the pending overview checks: the first document and the stylesheet opened in that order, with the document's draft
    // extended. One owner for the three steps, required by the duplicate-code gate (CodeMetrics clones); owner request
    // 2026-12-06 to refactor instead of extending the test clone list.
    private static ( SourceBuffer First, SourceBuffer Stylesheet ) OpenBookAndStylesheetDrafts( StudioWindow studio, string suffix )
    {
        var first = studio.Session.Open( BookSide.Revision, "book.xhtml" );
        var css = studio.Session.Open( BookSide.Revision, DraftStylesheet );
        studio.Session.UpdateDraft( first, first.Draft + suffix );
        return ( first, css );
    }

    // #651. Keep the project status checks against the same localized keys now owned by Shell.
    // #649: host the same dialog in the shared view adapter and retain the original interaction and layout checks.
    private void PendingChangeStates()
    {
        Test( "Applying selected drafts leaves unselected invalid drafts intact through Cancel, Apply and Undo", ApplySelectedPendingDrafts );
        Test( "Code Design tab badges and source headers agree on pending drafts while Apply and Save remain separate states",
            () =>
        {
            var studio = OpenRevision( StylesheetNavigationBook() );
            studio.Session.MarkSaved();
            Execute( studio, "view-code" );
            var buffer = studio.Session.Open( BookSide.Revision, "book.xhtml" );
            studio.Views[ BookSide.Revision ].Editors[ buffer.Path ].Text += "<!-- Code draft -->";
            Check( studio.Views[ BookSide.Revision ].Header!.Role.Text == ControlsText.Draft && PendingTab( studio, buffer.Path ).Classes.Contains( "studio-draft" ) );
            Execute( studio, "view-design" );
            var paragraph = ( EditableDesignParagraph ) studio.Views[ BookSide.Revision ].DesignBlocks
                .First( item => item.Key.Path == buffer.Path && item.Value is EditableDesignParagraph ).Value;
            paragraph.OpenEditor( 0, 0 );
            paragraph.Editor.Text += " Design draft";
            var draft = buffer.Draft;
            Execute( studio, "view-code" );
            Check( studio.Views[ BookSide.Revision ].Editors[ buffer.Path ].Text == draft && studio.Views[ BookSide.Revision ].Header!.Role.Text == ControlsText.Draft );
            Execute( studio, "apply-drafts" );
            Check( !buffer.Modified && !PendingTab( studio, buffer.Path ).Classes.Contains( "studio-draft" )
                && studio.Views[ BookSide.Revision ].Header!.Role.Text == ControlsText.Editable );
            Check( studio.Session.Dirty && studio.SaveLabel.Text == ShellText.Unsaved && studio.Session.CaptureChanges().Drafts.IsEmpty );
            Pump( studio.SaveProjectToAsync( Path.Combine( TempDirectory, "source-states.bookproof" ) ) );
            Check( !studio.Session.CaptureChanges().RequiresSave && studio.SaveLabel.Text == ShellText.Saved
                && studio.Session.Project.After!.GetDocumentSource( buffer.Path ) == draft );
        } );

        Test( "Pending drafts lists inactive XHTML and CSS and opens an exact syntax error without applying any source",
            () =>
        {
            var studio = OpenStudio( "edit" );
            var book = StylesheetNavigationBook();
            var baseline = Snapshot( book );
            Pump( studio.LoadBookAsync( BookSide.Revision, book ) );
            var first = studio.Session.Open( BookSide.Revision, "book.xhtml" );
            var second = studio.Session.Open( BookSide.Revision, "second.xhtml" );
            var css = studio.Session.Open( BookSide.Revision, DraftStylesheet );
            studio.Session.UpdateDraft( first, first.Draft + "<!-- active -->" );
            studio.Session.UpdateDraft( second, second.Draft + "<!-- inactive -->" );
            studio.Session.UpdateDraft( css, "p {\ncontent: \"unfinished\n}" );
            studio.DialogAnswers.PendingDrafts = ( changes, active ) =>
            {
                Check( changes.Drafts.Length == 3 && changes.InvalidDrafts == 1 && active == first.Path );
                return Task.FromResult<PendingDraftChoice?>( new( PendingDraftAction.Open, css.Path ) );
            };
            Execute( studio, "drafts" );
            Check( studio.State.ActivePath == css.Path && studio.State.Editor == EditorView.Code );
            var editor = studio.Views[ BookSide.Revision ].Editors[ css.Path ];
            Check( editor.CaretOffset == css.Diagnostic!.Offset + css.Diagnostic.Length && css is { Modified: true, Error: not null } );
            Check( studio.Views[ BookSide.Revision ].Header!.Role.Text == DocumentSurfacesText.InvalidDraft && Preserved( book, baseline ) );
            var help = UiText.Format( ShellText.ProjectHasPendingDraftsHelp, 3, 1 );
            Check( Equals( ToolTip.GetTip( studio.SaveLabel ), help ) && AutomationProperties.GetHelpText( studio.SaveLabel ) == help );
        } );

        Test( "Apply from the pending overview commits one global transaction keeps Original intact and still requires project Save",
            () =>
        {
            var studio = OpenStudio( "edit" );
            var original = Sample( "original.html" );
            var originalBytes = Snapshot( original );
            Pump( studio.LoadBookAsync( BookSide.Original, original ) );
            Pump( studio.LoadBookAsync( BookSide.Revision, StylesheetNavigationBook() ) );
            var baseline = Snapshot( studio.Session.Project.After! );
            var ( first, css ) = OpenBookAndStylesheetDrafts( studio, "<!-- XHTML draft -->" );
            studio.Session.UpdateDraft( css, css.Draft + " /* CSS draft */" );
            var sourceDraft = first.Draft;
            var styleDraft = css.Draft;
            studio.DialogAnswers.PendingDrafts = ( changes, _ ) =>
            {
                Check( changes.Drafts.Length == 2 && changes.InvalidDrafts == 0 );
                return Task.FromResult<PendingDraftChoice?>( new( PendingDraftAction.ApplyAll ) );
            };
            Execute( studio, "drafts" );
            Check( studio.Session is { HasDrafts: false, Dirty: true } && studio.SaveLabel.Text == ShellText.Unsaved );
            Check( studio.Session.Project.After!.GetResourceSource( first.Path ) == sourceDraft
                && studio.Session.Project.After.GetResourceSource( css.Path ) == styleDraft && Preserved( original, originalBytes ) );
            Execute( studio, "undo" );
            Check( Preserved( studio.Session.Project.After!, baseline ) && !studio.Session.HasDrafts );
            Execute( studio, "redo" );
            Check( first.Draft == sourceDraft && css.Draft == styleDraft && Preserved( original, originalBytes ) );
        } );

        Test( "A changed or cancelled pending overview cannot apply newer drafts",
            () =>
        {
            var studio = OpenRevision( StylesheetNavigationBook() );
            var buffer = AppendToDraft( studio, "book.xhtml", "<!-- pending -->" );
            var source = buffer.Draft;
            var version = studio.Session.ChangeVersion;
            studio.DialogAnswers.PendingDrafts = ( _, _ ) => Task.FromResult<PendingDraftChoice?>( null );
            Execute( studio, "drafts" );
            Check( buffer.Draft == source && studio.Session.ChangeVersion == version );
            var entered = new TaskCompletionSource();
            var answer = new TaskCompletionSource<PendingDraftChoice?>();
            studio.DialogAnswers.PendingDrafts = ( _, _ ) =>
            {
                entered.SetResult();
                return answer.Task;
            };
            var showing = studio.ExecuteAsync( "drafts" );
            Pump( entered.Task );
            studio.Session.UpdateDraft( buffer, source + "<!-- newer -->" );
            var newer = buffer.Draft;
            answer.SetResult( new( PendingDraftAction.ApplyAll ) );
            Pump( showing );
            Check( buffer.Draft == newer && buffer.Modified && studio.GlobalStatus.Text == UiText.PendingDraftListChanged );
        } );

        Test( "The native pending overview explains Apply separately from Save disables invalid bulk application and exposes accessible themed rows",
            () =>
        {
            var studio = OpenRevision( StylesheetNavigationBook() );
            var ( first, css ) = OpenBookAndStylesheetDrafts( studio, "<!-- pending -->" );
            studio.Session.UpdateDraft( css, "p {\ncontent: \"unfinished\n}" );
            var dialog = Track( new DialogViewWindow( new PendingDraftsDialog( studio.Session.CaptureChanges(), first.Path ) ) );
            var shown = dialog.ShowDialog<PendingDraftChoice?>( studio );
            Dispatcher.UIThread.RunJobs();
            var list = Find<ListBox>( dialog, "PendingDrafts" );
            Check( list.ItemCount == 2 && !Find<Button>( dialog, "PendingDraftApply" ).IsEnabled
                && Find<TextBlock>( dialog, "PendingDraftDetail" ).Text == ShellText.NoSyntaxErrorsDraftStillRequiresApply );
            Check( AutomationProperties.GetName( list ) == ShellText.PendingDrafts );
            Check( dialog.Width == ( double ) dialog.FindResource( "Studio.Layout.PendingDraftsDialog.Width" )!
                && list.Height == ( double ) dialog.FindResource( "Studio.Layout.PendingDraftsDialog.ListHeight" )! );
            list.SelectedItem = list.Items.Cast<object>().Single( item => item.ToString()!.Contains( css.Path, StringComparison.Ordinal ) );
            Check( Find<TextBlock>( dialog, "PendingDraftDetail" ).Text == css.Error );
            Find<Button>( dialog, "PendingDraftOpen" ).RaiseEvent( new RoutedEventArgs( Button.ClickEvent ) );
            Pump( shown );
            Check( shown.GetAwaiter().GetResult() is { Action: PendingDraftAction.Open, Path: DraftStylesheet } && css.Modified && first.Modified );
        } );
    }

    private void ApplySelectedPendingDrafts()
    {
        var studio = OpenRevision( StylesheetNavigationBook() );
        Execute( studio, "view-code" );
        var first = studio.Session.Open( BookSide.Revision, "book.xhtml" );
        var other = studio.Session.Open( BookSide.Revision, DraftStylesheet );
        var baseline = first.Draft;
        var edited = baseline + "<!-- selected draft -->";
        var editor = studio.Views[ BookSide.Revision ].Editors[ first.Path ];
        editor.Text = edited;
        studio.Session.UpdateDraft( other, "p {\ncontent: \"unfinished\n}" );
        var untouched = other.CaptureEditState();
        var invalid = other.Draft;
        var history = studio.Session.HistoryCount;
        var ( cancelled, preview ) = OpenViewDialog<PendingDraftsDialog>( studio, "apply-selected-drafts" );
        InvokeTextDialogButton( cancelled, ControlsText.Cancel, preview );
        Check( first.Draft == edited && studio.Session.HistoryCount == history && other.CaptureEditState() == untouched );

        var ( dialog, command ) = OpenViewDialog<PendingDraftsDialog>( studio, "apply-selected-drafts" );
        var drafts = Find<ListBox>( dialog, "PendingDrafts" );
        var apply = Find<Button>( dialog, "PendingDraftApply" );
        var invalidRow = drafts.Items.Cast<object>().Single( row => row.ToString()!.Contains( other.Path, StringComparison.Ordinal ) );
        Check( apply.IsEnabled && drafts.SelectedItems?.Count == 1 );
        drafts.SelectedItems!.Add( invalidRow );
        Check( !apply.IsEnabled );
        drafts.SelectedItems!.Remove( invalidRow );
        InvokeTextDialogButton( dialog, ShellText.RibbonApplySelectedDrafts, command );
        Check( !first.Modified && studio.Session.HistoryCount == history + 1 );
        CheckSources( edited );

        Execute( studio, "undo" );
        CheckSources( baseline );
        Execute( studio, "redo" );
        CheckSources( edited );
        studio.CloseTestSession();
        return;

        void CheckSources( string committed )
        {
            Check( studio.Session.Project.After!.GetDocumentSource( first.Path ) == committed );
            Check( other.Draft == invalid && other.CaptureEditState() == untouched );
        }
    }

    private static TabItem PendingTab( StudioWindow studio, string path ) => studio.DocumentTabs.Items.OfType<TabItem>()
        .Single( tab => tab.Tag is DocumentLocation { Side: BookSide.Revision } location && location.Path == path );
}
