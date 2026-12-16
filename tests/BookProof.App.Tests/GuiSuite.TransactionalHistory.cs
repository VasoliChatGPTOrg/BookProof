using Avalonia.Automation;

namespace Vipl.BookProof.App.Tests;

internal sealed partial class GuiSuite
{
    // #649: host the same dialog in the shared view adapter and retain the original interaction and layout checks.
    /// <summary>The History panel's summary, undo and redo targets and draft rows.</summary>
    private static ( string? Summary, string? Undo, string? Redo, string[] Drafts ) HistoryPanelTexts( StudioWindow studio )
    {
        var children = studio.HistoryPanel.Children;
        return ( ( ( TextBlock ) children[ 0 ] ).Text, Target( 1 ), Target( 2 ), [ .. children.OfType<ListBox>().Single().Items.OfType<string>() ] );
        string? Target( int row ) => ( ( StackPanel ) children[ row ] ).Children.OfType<TextBlock>().Last().Text;
    }

    private void TransactionalHistory()
    {
        Test( "The history overview steps the same active draft and committed transaction history as the toolbar",
            () =>
        {
            var studio = OpenRevision( LinkBook() );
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
        } );

        Test( "A source context menu offers the same committed transaction step and explicitly names its Revision scope",
            () =>
        {
            var studio = OpenRevision( LinkBook() );
            Execute( studio, "view-code" );
            var buffer = studio.Session.Open( BookSide.Revision, "book.xhtml" );
            var source = buffer.Draft;
            studio.Session.UpdateDraft( buffer, source + "<!-- committed from source -->" );
            Execute( studio, "apply-drafts" );
            var menu = studio.Views[ BookSide.Revision ].Editors[ buffer.Path ].ContextMenu!;
            studio.Views[ BookSide.Revision ].Editors[ buffer.Path ].RaiseEvent( new ContextRequestedEventArgs() );
            Dispatcher.UIThread.RunJobs();
            // #651. The same menu caption is now supplied by the shared Shell history controls.
            var undo = menu.Items.OfType<MenuItem>().Single( item => Equals( item.Header, ShellText.UndoRevisionTransaction ) );
            Check( undo.IsEnabled && studio.Commands[ "undo" ].All( command => command.IsEnabled ) );
            undo.RaiseEvent( new RoutedEventArgs( MenuItem.ClickEvent ) );
            Pump( studio.CommandTask );
            Check( buffer.Draft == source && studio.Session.Project.After!.GetDocumentSource( buffer.Path ) == source );
            menu.Close();
            Execute( studio, "redo" );
            Check( buffer.Draft == source + "<!-- committed from source -->" );
        } );

        Test( "A cancelled or stale history overview cannot step newer drafts or a different active source",
            () =>
        {
            var studio = OpenRevision( LinkBook() );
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
        } );

        Test( "The native history overview lists inactive invalid drafts and keeps committed steps disabled with accessible themed controls",
            () =>
        {
            var studio = OpenRevision( LinkBook() );
            var active = studio.Session.Open( BookSide.Revision, "book.xhtml" );
            studio.Session.UpdateDraft( active, active.Draft + "<!-- committed -->" );
            Execute( studio, "apply-drafts" );
            var other = studio.Session.Open( BookSide.Revision, "second.xhtml" );
            studio.Session.UpdateDraft( other, "<html" );
            var dialog = Track( new DialogViewWindow( new HistoryDialog( studio.Session.CaptureHistory( active ) ) ) );
            var shown = dialog.ShowDialog<HistoryDirection?>( studio );
            Dispatcher.UIThread.RunJobs();
            var drafts = Find<ListBox>( dialog, "HistoryDrafts" );
            Check( !Find<Button>( dialog, "HistoryUndo" ).IsEnabled && !Find<Button>( dialog, "HistoryRedo" ).IsEnabled );
            Check( drafts.ItemCount == 2 && drafts.Items.OfType<string>().Any( row => row.Contains( other.Path, StringComparison.Ordinal )
                && row.Contains( ShellText.HistoryInvalidDraft, StringComparison.Ordinal ) ) );
            Check( AutomationProperties.GetName( drafts ) == ShellText.DraftHistory );
            Check( dialog.Width == ( double ) dialog.FindResource( "Studio.Layout.HistoryDialog.Width" )!
                && drafts.Height == ( double ) dialog.FindResource( "Studio.Layout.HistoryDialog.ListHeight" )! );
            dialog.Close();
            Pump( shown );
            Check( other.Draft == "<html" && !active.Modified );
        } );

        Test( "Original source context history stays read-only while the Revision retains its committed transactions",
            () =>
        {
            var studio = OpenRevision( LinkBook() );
            AppendToDraft( studio, "book.xhtml", "<!-- revision transaction -->" );
            Execute( studio, "apply-drafts" );
            var original = LinkBook();
            var bytes = Snapshot( original );
            Pump( studio.LoadBookAsync( BookSide.Original, original ) );
            Execute( studio, "view-code" );
            var code = studio.Views[ BookSide.Original ].Editors[ "book.xhtml" ];
            var menu = code.ContextMenu!;
            code.RaiseEvent( new ContextRequestedEventArgs() );
            Dispatcher.UIThread.RunJobs();
            // #651. The same menu caption is now supplied by the shared Shell history controls.
            var undo = menu.Items.OfType<MenuItem>().Single( item => Equals( item.Header, ShellText.UndoDocumentDraftEdit ) );
            Check( !undo.IsEnabled && studio.Session.CanUndo );
            var version = studio.Session.ChangeVersion;
            undo.RaiseEvent( new RoutedEventArgs( MenuItem.ClickEvent ) );
            Check( version == studio.Session.ChangeVersion && Preserved( original, bytes ) );
            menu.Close();
        } );

        Test( "The History panel docks the same history as the dialog, follows edits and undo, and hides and reopens without touching drafts",
            () =>
        {
            var studio = OpenRevision( LinkBook() );
            Execute( studio, "view-code" );
            var dock = studio.ToolDock!;
            var buffer = studio.Session.Open( BookSide.Revision, "book.xhtml" );
            var code = studio.Views[ BookSide.Revision ].Editors[ buffer.Path ];
            var book = studio.Session.Project.After!;
            var baseline = Snapshot( book );
            var source = buffer.Draft;
            code.Text += "<!-- panel edit -->";
            code.CaretOffset = code.Text.Length - 4;
            var draft = buffer.Draft;
            Check( dock.IsHidden( "history" ), "The History panel was visible at start" );

            ShowPanelByCommand( studio, "history", studio.HistoryPanel );
            var ( summary, undo, redo, drafts ) = HistoryPanelTexts( studio );
            var overview = studio.Session.CaptureHistory( buffer );
            Check( summary == HistoryPresentation.Summary( overview ) && undo == UiText.Format( ShellText.HistoryDraftTarget, buffer.Path ) && redo == HistoryPresentation.Target( overview.Redo )
                && drafts.SequenceEqual( HistoryPresentation.DraftRows( overview ) ) && drafts.Any( row => row.Contains( buffer.Path ) ),
                $"The History panel did not show the active draft history: {summary} / {undo} / {redo} / {string.Join( "; ", drafts )}" );

            Execute( studio, "toggle-panel:history" );
            Check( dock.IsHidden( "history" ) && studio.State.Docking?.Panes[ "history" ].Hidden == true && !dock.IsHidden( "inspector" ), "The View toggle did not hide only the History panel" );
            Execute( studio, "panel-history" );
            Check( !dock.IsHidden( "history" ) && buffer.Draft == draft && buffer.Modified && code.CaretOffset == code.Text.Length - 4 && Preserved( book, baseline ),
                "Showing or hiding the History panel changed the draft, its caret or the book" );

            Execute( studio, "apply-drafts" );
            ( _, undo, _, _ ) = HistoryPanelTexts( studio );
            Check( undo == ShellText.HistoryRevisionTarget, "The History panel did not follow the committed transaction: " + undo );
            studio.DialogAnswers.History = shown =>
            {
                Check( shown.Undo.Scope == HistoryScope.Revision && shown.UndoTransactions == 1, "The History dialog no longer showed the committed transaction" );
                return Task.FromResult<HistoryDirection?>( HistoryDirection.Undo );
            };
            Execute( studio, "history" );
            ( _, undo, redo, _ ) = HistoryPanelTexts( studio );
            Check( buffer.Draft == source && redo == ShellText.HistoryRevisionTarget && undo != ShellText.HistoryRevisionTarget,
                $"The History panel did not follow the dialog's undo: {undo} / {redo}" );
        } );
    }
}
