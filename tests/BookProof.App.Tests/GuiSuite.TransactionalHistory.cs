using Avalonia.Automation;

internal sealed partial class GuiSuite
{
    private void TransactionalHistory()
    {
        Test( "The history overview steps the same active draft and committed transaction history as the toolbar",
            () =>
        {
            var studio = OpenStudio( "edit" );
            Pump( studio.LoadBookAsync( BookSide.Revision, LinkBook() ) );
            Execute( studio, "view-code" );
            var buffer = studio.Session.Open( BookSide.Revision, "book.xhtml" );
            var code = studio.Views[ BookSide.Revision ].Editors[ buffer.Path ];
            var source = buffer.Draft;
            code.Text += "<!-- history edit -->";
            var draft = buffer.Draft;
            studio.DialogAnswers.History = overview =>
            {
                Check( overview.Undo.Scope == HistoryScope.Draft && overview.Undo.Path == buffer.Path && overview.UndoTransactions == 0 );
                return Task.FromResult<HistoryDirection?>( HistoryDirection.Undo );
            };
            Execute( studio, "history" );
            Check( buffer.Draft == source && studio.Session.Project.After!.GetDocumentSource( buffer.Path ) == source );
            studio.DialogAnswers.History = overview =>
            {
                Check( overview.Redo.Scope == HistoryScope.Draft );
                return Task.FromResult<HistoryDirection?>( HistoryDirection.Redo );
            };
            Execute( studio, "history", "apply-drafts" );
            Check( buffer.Draft == draft && !buffer.Modified );
            studio.DialogAnswers.History = overview =>
            {
                Check( overview.Undo.Scope == HistoryScope.Revision && overview.UndoTransactions == 1 );
                return Task.FromResult<HistoryDirection?>( HistoryDirection.Undo );
            };
            Execute( studio, "history" );
            Check( buffer.Draft == source && studio.Session.Project.After!.GetDocumentSource( buffer.Path ) == source );
            studio.DialogAnswers.History = _ => Task.FromResult<HistoryDirection?>( HistoryDirection.Redo );
            Execute( studio, "history" );
            Check( buffer.Draft == draft && studio.Session.Project.After!.GetDocumentSource( buffer.Path ) == draft );
            studio.CloseTestSession();
        } );

        Test( "A source context menu offers the same committed transaction step and explicitly names its Revision scope",
            () =>
        {
            var studio = OpenStudio( "edit" );
            Pump( studio.LoadBookAsync( BookSide.Revision, LinkBook() ) );
            Execute( studio, "view-code" );
            var buffer = studio.Session.Open( BookSide.Revision, "book.xhtml" );
            var source = buffer.Draft;
            studio.Session.UpdateDraft( buffer, source + "<!-- committed from source -->" );
            Execute( studio, "apply-drafts" );
            var menu = studio.Views[ BookSide.Revision ].Editors[ buffer.Path ].ContextMenu!;
            studio.Views[ BookSide.Revision ].Editors[ buffer.Path ].RaiseEvent( new ContextRequestedEventArgs() );
            Dispatcher.UIThread.RunJobs();
            var undo = menu.Items.OfType<MenuItem>().Single( item => Equals( item.Header, UiText.UndoRevisionTransaction ) );
            Check( undo.IsEnabled && studio.Commands[ "undo" ].All( command => command.IsEnabled ) );
            undo.RaiseEvent( new RoutedEventArgs( MenuItem.ClickEvent ) );
            Pump( studio.CommandTask );
            Check( buffer.Draft == source && studio.Session.Project.After!.GetDocumentSource( buffer.Path ) == source );
            menu.Close();
            Execute( studio, "redo" );
            Check( buffer.Draft == source + "<!-- committed from source -->" );
            studio.CloseTestSession();
        } );

        Test( "A cancelled or stale history overview cannot step newer drafts or a different active source",
            () =>
        {
            var studio = OpenStudio( "edit" );
            Pump( studio.LoadBookAsync( BookSide.Revision, LinkBook() ) );
            Execute( studio, "view-code" );
            var code = studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ];
            code.Text += "<!-- initial draft -->";
            var buffer = studio.Session.Open( BookSide.Revision, "book.xhtml" );
            var before = buffer.Draft;
            var version = studio.Session.ChangeVersion;
            studio.DialogAnswers.History = _ => Task.FromResult<HistoryDirection?>( null );
            Execute( studio, "history" );
            Check( before == buffer.Draft && version == studio.Session.ChangeVersion );
            var entered = new TaskCompletionSource();
            var answer = new TaskCompletionSource<HistoryDirection?>();
            studio.DialogAnswers.History = _ =>
            {
                entered.SetResult();
                return answer.Task;
            };
            var showing = studio.ExecuteAsync( "history" );
            Pump( entered.Task );
            code.Text += "<!-- newer draft -->";
            var newer = buffer.Draft;
            answer.SetResult( HistoryDirection.Undo );
            Pump( showing );
            Check( buffer.Draft == newer && studio.GlobalStatus.Text == UiText.HistoryContextChanged );
            entered = new TaskCompletionSource();
            answer = new TaskCompletionSource<HistoryDirection?>();
            showing = studio.ExecuteAsync( "history" );
            Pump( entered.Task );
            studio.ActivateBookSource( BookSide.Revision, "second.xhtml" );
            var other = studio.Session.Open( BookSide.Revision, "second.xhtml" );
            var unchanged = other.Draft;
            answer.SetResult( HistoryDirection.Undo );
            Pump( showing );
            Check( buffer.Draft == newer && other.Draft == unchanged && studio.GlobalStatus.Text == UiText.HistoryContextChanged );
            studio.CloseTestSession();
        } );

        Test( "The native history overview lists inactive invalid drafts and keeps committed steps disabled with accessible themed controls",
            () =>
        {
            var studio = OpenStudio( "edit" );
            Pump( studio.LoadBookAsync( BookSide.Revision, LinkBook() ) );
            var active = studio.Session.Open( BookSide.Revision, "book.xhtml" );
            studio.Session.UpdateDraft( active, active.Draft + "<!-- committed -->" );
            Execute( studio, "apply-drafts" );
            var other = studio.Session.Open( BookSide.Revision, "second.xhtml" );
            studio.Session.UpdateDraft( other, "<html" );
            var dialog = Track( new HistoryDialog( studio.Session.CaptureHistory( active ) ) );
            var shown = dialog.ShowDialog<HistoryDirection?>( studio );
            Dispatcher.UIThread.RunJobs();
            var drafts = Find<ListBox>( dialog, "HistoryDrafts" );
            Check( !Find<Button>( dialog, "HistoryUndo" ).IsEnabled && !Find<Button>( dialog, "HistoryRedo" ).IsEnabled );
            Check( drafts.ItemCount == 2 && drafts.Items.OfType<string>().Any( row => row.Contains( other.Path, StringComparison.Ordinal )
                && row.Contains( UiText.HistoryInvalidDraft, StringComparison.Ordinal ) ) );
            Check( AutomationProperties.GetName( drafts ) == UiText.DraftHistory );
            Check( dialog.Width == ( double ) dialog.FindResource( "Studio.Layout.HistoryDialog.Width" )!
                && drafts.Height == ( double ) dialog.FindResource( "Studio.Layout.HistoryDialog.ListHeight" )! );
            dialog.Close();
            Pump( shown );
            Check( other.Draft == "<html" && !active.Modified );
            studio.CloseTestSession();
        } );

        Test( "Original source context history stays read-only while the Revision retains its committed transactions",
            () =>
        {
            var studio = OpenStudio( "edit" );
            Pump( studio.LoadBookAsync( BookSide.Revision, LinkBook() ) );
            var buffer = studio.Session.Open( BookSide.Revision, "book.xhtml" );
            studio.Session.UpdateDraft( buffer, buffer.Draft + "<!-- revision transaction -->" );
            Execute( studio, "apply-drafts" );
            var original = LinkBook();
            var bytes = Snapshot( original );
            Pump( studio.LoadBookAsync( BookSide.Original, original ) );
            Execute( studio, "view-code" );
            var code = studio.Views[ BookSide.Original ].Editors[ "book.xhtml" ];
            var menu = code.ContextMenu!;
            code.RaiseEvent( new ContextRequestedEventArgs() );
            Dispatcher.UIThread.RunJobs();
            var undo = menu.Items.OfType<MenuItem>().Single( item => Equals( item.Header, UiText.UndoDocumentDraftEdit ) );
            Check( !undo.IsEnabled && studio.Session.CanUndo );
            var version = studio.Session.ChangeVersion;
            undo.RaiseEvent( new RoutedEventArgs( MenuItem.ClickEvent ) );
            Check( version == studio.Session.ChangeVersion && Preserved( original, bytes ) );
            menu.Close();
            studio.CloseTestSession();
        } );
    }
}
