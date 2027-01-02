using System.Text;
using Avalonia.Automation;

namespace Vipl.BookProof.App.Tests;

public sealed partial class ReviewChecks
{
    [ AvaloniaFact( DisplayName = "Compare Design reads across different source splits with whole-book tabs and preserves each resource" ) ]
    public void CompareDesignReadsAcrossDifferentSourceSplits()
    {
        var revision = NavigationBook();
        var body = string.Join( "\n", revision.Documents.Select( document => document.Dom.Body!.InnerHtml ) );
        var original = Completed( Book.LoadBytesAsync( "whole.html", Encoding.UTF8.GetBytes( "<html><head><title>Whole book</title></head><body>" + body + "</body></html>" ) ) );
        var originalBytes = Snapshot( original );
        var revisionBytes = Snapshot( revision );
        var studio = OpenComparison( original, revision );
        Execute( studio, "continuous", "view-design" );
        studio.UpdateLayout();
        var tabs = studio.DocumentTabs.Items.OfType<TabItem>().ToArray();
        Assert.True( tabs.Length == 2 && tabs.All( tab => tab.Tag is BookSide ), "Compare showed per-XHTML tabs" );
        // #709 lets Compare dismiss the tab of a whole book. A button that closes one resource still has no place there.
        Assert.All( tabs,
            tab => Assert.All( tab.GetVisualDescendants().OfType<Button>().Where( button => button.IsEffectivelyVisible ),
                button => Assert.Equal( UiText.Format( DocumentSurfacesText.Close, UiText.Caption( ( BookSide ) tab.Tag! ) ), AutomationProperties.GetName( button ) ) ) );
        var paths = studio.Views[ BookSide.Revision ].DesignBlocks.Select( entry => entry.Key.Path ).Distinct().ToArray();
        Assert.True( paths.SequenceEqual( revision.Documents.Select( document => document.Path ) ), "Compare omitted or reordered a spine resource" );
        Assert.True( studio.Views[ BookSide.Original ].DesignBlocks.Select( entry => entry.Key.Path ).Distinct().Count() == 1, "Different source splits were forced to match files" );
        var scroll = studio.Views[ BookSide.Revision ].DesignScroll!;
        scroll.Offset = new( 0, Math.Max( 0, scroll.Extent.Height - scroll.Viewport.Height ) );
        studio.UpdateLayout();
        Dispatcher.UIThread.RunJobs();
        Assert.True( studio.State.DesignReadingResources.GetValueOrDefault( BookSide.Revision ) == "second.xhtml", "Scrolling did not cross the XHTML boundary in the same pane" );
        Assert.True( studio.DocumentTabs.Items.OfType<TabItem>().SequenceEqual( tabs ), "Crossing the boundary replaced the book tabs" );
        Assert.True( Preserved( original, originalBytes ) && Preserved( revision, revisionBytes ), "Continuous comparison rewrote a source resource" );
    }

    [ AvaloniaFact( DisplayName = "Compare and Edit keep their book or resource tabs while preserving inactive drafts and source selections" ) ]
    public void CompareAndEditKeepBook()
    {
        var studio = OpenComparison( NavigationBook(), NavigationBook() );
        var buffer = AppendToDraft( studio, "second.xhtml", "<broken>" );
        var draft = buffer.Draft;
        SelectRevisionCode( studio, "book.xhtml", 12, 4 );
        Execute( studio, "mode-edit", "current-html" );
        Assert.True( studio.DocumentTabs.Items.OfType<TabItem>().All( tab => tab.Tag is DocumentLocation ), "Edit lost its resource tabs" );
        Assert.True( studio.Views[ BookSide.Revision ].Editors.Count == 1 && studio.State.Scope == BookViewScope.CurrentHtml, "Edit lost its current-resource scope" );
        Execute( studio, "mode-compare" );
        var restored = studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ];
        Assert.True( studio.DocumentTabs.ItemCount == 2 && studio.DocumentTabs.Items.OfType<TabItem>().All( tab => tab.Tag is BookSide ), "Returning to Compare restored resource tabs" );
        Assert.True( studio.Views[ BookSide.Revision ].Editors.ContainsKey( "second.xhtml" ) && restored is { SelectionStart: 12, SelectionLength: 4 }, "Compare lost a source or its selection" );
        Assert.True( buffer.Draft == draft && buffer.Error is not null, "Switching modes overwrote an inactive invalid draft" );
        Assert.True( studio.SearchCommandsFor( DocumentSurfacesText.CurrentHTMLFile ).Single( match => match.Id == "current-html" ).DisabledReason == DocumentSurfacesText.CompareReadsWholeBooks, "The current-HTML command did not explain Compare's book scope" );
    }

    // #709. The tab menu targets a whole book even when another side owns an invalid resource draft.
    [ AvaloniaFact( DisplayName = "Book menus select the requested side without closing chapters or exposing the wrong print source" ) ]
    public void BookMenuTargetsRequestedSide()
    {
        var studio = OpenComparison( NavigationBook(), NavigationBook() );
        var buffer = AppendToDraft( studio, "second.xhtml", "<broken>" );
        var draft = buffer.Draft;
        var original = OpenMenu( BookSide.Original );
        Assert.DoesNotContain( "workspace-print", original );
        Assert.DoesNotContain( "workspace-reading", original );
        Assert.Equal( ShellText.ProjectProperties, original[ "project-properties" ].Header as string );
        // #709. Exercise the platform shortcut while the tab has focus after the menu closes.
        SwitchBook( Key.PageDown, PhysicalKey.PageDown, BookSide.Revision, CommandKey );
        SwitchBook( Key.PageUp, PhysicalKey.PageUp, BookSide.Original, CommandKey );
        // #709. V18 wraps at either end and leaves the selected book ready for the next keyboard action.
        SwitchBook( Key.Left, PhysicalKey.ArrowLeft, BookSide.Revision );
        SwitchBook( Key.Right, PhysicalKey.ArrowRight, BookSide.Original );
        SwitchBook( Key.End, PhysicalKey.End, BookSide.Revision );
        SwitchBook( Key.Home, PhysicalKey.Home, BookSide.Original );
        var revision = OpenMenu( BookSide.Revision );
        Assert.Equal( ShellText.SaveProject, revision[ "save" ].Header as string );
        Assert.Equal( ShellText.SaveProjectAs, revision[ "save-project-as" ].Header as string );
        Assert.Equal( ShellText.SaveProjectCopy, revision[ "save-project-copy" ].Header as string );
        Assert.Contains( "workspace-reading", revision );
        Assert.Contains( "workspace-print", revision );

        // #709. A delayed event from the other book must not dismiss its tab or redirect a command.
        original[ DocumentTabCommands.Close ].RaiseEvent( new RoutedEventArgs( MenuItem.ClickEvent ) );
        Settle( studio );
        Assert.Equal( 2, studio.BookTabs.ItemCount );
        Assert.Equal( BookSide.Revision, studio.State.ActiveSide );

        // #709. V18 closes the tab, never the source or any of its chapter drafts.
        var history = studio.Session.HistoryCount;
        var source = studio.Session.Project.After;
        studio.Answers.CloseDocument = _ => throw new InvalidOperationException( "A book tab must not close a chapter" );
        revision[ DocumentTabCommands.Close ].RaiseEvent( new RoutedEventArgs( MenuItem.ClickEvent ) );
        Settle( studio );
        Assert.True( studio.BookTabs is { ItemCount: 1, SelectedItem: TabItem { Tag: BookSide.Original } } );
        Assert.NotNull( studio.CommandUnavailable( DocumentTabCommands.Close ) );
        Assert.Same( source, studio.Session.Project.After );
        studio.ActivateBookSource( BookSide.Revision, buffer.Path );
        Settle( studio );
        Assert.True( studio.BookTabs is { ItemCount: 2, SelectedItem: TabItem { Tag: BookSide.Revision } } );
        Assert.Equal( history, studio.Session.HistoryCount );
        CheckInvalidDraft( studio, buffer, draft );
        return;

        void SwitchBook( Key key, PhysicalKey physical, BookSide expected, RawInputModifiers modifiers = RawInputModifiers.None )
        {
            KeyStroke( studio, key, modifiers, physical, null );
            Pump( studio.WhenIdleAsync() );
            Assert.Equal( expected, studio.State.ActiveSide );
            var tab = Assert.IsType<TabItem>( studio.BookTabs.SelectedItem );
            Assert.Equal( expected, Assert.IsType<BookSide>( tab.Tag ) );
            Assert.True( tab.IsKeyboardFocusWithin );
        }

        Dictionary<string, MenuItem> OpenMenu( BookSide side )
        {
            var tab = BookTab( studio, side );
            var opened = false;
            Assert.IsType<ContextMenu>( tab.ContextMenu ).Opened += ( _, _ ) => opened = true;
            // A right click or the menu key asks for the menu. Only this request raises Opening, which selects the book.
            var menu = RequestedMenu( tab );
            Assert.True( opened );
            Assert.Equal( side, studio.State.ActiveSide );
            var items = menu.Items.OfType<MenuItem>().ToDictionary( item => ( string ) item.Tag!, StringComparer.Ordinal );
            Assert.Equal( DocumentSurfacesText.CloseCurrentDocumentTab, items[ DocumentTabCommands.Close ].Header as string );
            Assert.DoesNotContain( "close-project", items );
            foreach ( var ( id, item ) in items )
            {
                var reason = studio.CommandUnavailable( id );
                Assert.Equal( reason is null, item.IsEnabled );
                Assert.Equal( reason, ToolTip.GetTip( item ) as string );
            }
            return items;
        }
    }

    private static TabItem BookTab( StudioWindow studio, BookSide side ) => studio.BookTabs.Items.OfType<TabItem>().Single( item => Equals( item.Tag, side ) );

    private static void CheckInvalidDraft( StudioWindow studio, SourceBuffer buffer, string draft )
    {
        Assert.Same( buffer, studio.Session.FindBuffer( BookSide.Revision, buffer.Path ) );
        Assert.Equal( draft, buffer.Draft );
        Assert.NotNull( buffer.Error );
    }

    // #709. Exercise both the pointer affordance and the platform shortcut on the same comparison.
    [ AvaloniaFact( DisplayName = "Comparison tab buttons and the close shortcut preserve both sources and refuse the last tab" ) ]
    public void DismissComparisonTabs()
    {
        var studio = OpenComparison( NavigationBook(), NavigationBook() );
        var original = studio.Session.Project.Before;
        var tab = studio.BookTabs.Items.OfType<TabItem>().Single( item => item.Tag is BookSide.Original );
        var close = CloseButton( tab );
        Assert.True( close.IsEffectivelyVisible );
        Assert.False( string.IsNullOrWhiteSpace( AutomationProperties.GetName( close ) ) );
        close.RaiseEvent( new RoutedEventArgs( Button.ClickEvent ) );
        Settle( studio );
        var remaining = Assert.Single( studio.BookTabs.Items.OfType<TabItem>() );
        Assert.False( CloseButton( remaining ).IsVisible );
        Assert.Same( original, studio.Session.Project.Before );
        studio.ActivateBookSource( BookSide.Original, "book.xhtml" );
        Settle( studio );
        var restored = Assert.IsType<TabItem>( studio.BookTabs.SelectedItem );
        Assert.True( restored.Tag is BookSide.Original && restored.Focus() );
        KeyStroke( studio, Key.W, CommandKey, PhysicalKey.W, "w" );
        Pump( studio.WhenIdleAsync() );
        Assert.Same( remaining, Assert.Single( studio.BookTabs.Items.OfType<TabItem>() ) );
        Assert.Same( original, studio.Session.Project.Before );
        return;

        static Button CloseButton( TabItem item ) => item.GetVisualDescendants().OfType<Button>().Single( button => button.Name == "CloseDocumentButton" );
    }

    // #709. Replacing the original keeps the same side in the strip. Both the tooltip and the
    // accessible name must follow the new book, and the help text must follow programmatic navigation.
    [ AvaloniaFact( DisplayName = "Whole-book tabs announce the current book and selected side after replacement" ) ]
    public void BookTabIdentityFollowsReplacement()
    {
        var studio = OpenComparison( NavigationBook(), NavigationBook() );
        var tab = studio.DocumentTabs.Items.OfType<TabItem>().Single( item => item.Tag is BookSide.Original );
        var previous = RequestedMenu( tab ).Items.OfType<MenuItem>().Single( item => Equals( item.Tag, DocumentTabCommands.Close ) );
        var original = Sample( "original.html" );
        Pump( studio.LoadBookAsync( BookSide.Original, original ) );
        var title = UiText.Format( DocumentSurfacesText.BookTabIdentity, ControlsText.Original, original.Name );
        Assert.Equal( title, AutomationProperties.GetName( tab ) );
        Assert.Equal( title, ToolTip.GetTip( tab ) as string );

        studio.ActivateBookSource( BookSide.Original, original.Documents[ 0 ].Path );
        Assert.True( tab.IsSelected );
        // #709. A replaced book can reuse its tab but must not inherit a pending close request.
        previous.RaiseEvent( new RoutedEventArgs( MenuItem.ClickEvent ) );
        Settle( studio );
        Assert.True( tab.IsSelected );
        Assert.Equal( 2, studio.BookTabs.ItemCount );
        Assert.Equal( DocumentSurfacesText.ActiveDocumentHelpPrefix + DocumentSurfacesText.ReadOnlyTabHelp, AutomationProperties.GetHelpText( tab ) );
        studio.ActivateBookSource( BookSide.Revision, "book.xhtml" );
        Assert.False( tab.IsSelected );
        Assert.Equal( DocumentSurfacesText.ReadOnlyTabHelp, AutomationProperties.GetHelpText( tab ) );
    }

    // #709 asks for replacing whole books while a draft is pending, including stale menu events. 1e027128 asks before any input is
    // replaced. A canceled replacement keeps both books with the draft, and the menu of a replaced book does nothing.
    [ AvaloniaFact( DisplayName = "Canceling the replacement of a compared book keeps the invalid draft, and the menu of a replaced book does nothing" ) ]
    public void ReplacingComparedBooks()
    {
        var studio = OpenComparison( NavigationBook(), NavigationBook() );
        var buffer = AppendToDraft( studio, "second.xhtml", "<broken>" );
        var draft = buffer.Draft;
        var ( original, revision ) = ( studio.Session.Project.Before, studio.Session.Project.After );
        var prompts = 0;
        Settle( studio );
        Replace( BookSide.Original, "samples/original.html", ConfirmationChoice.Cancel );
        Replace( BookSide.Revision, "samples/revision.epub", ConfirmationChoice.Cancel );
        Assert.Equal( 2, prompts );
        Assert.Same( original, studio.Session.Project.Before );
        Assert.Same( revision, studio.Session.Project.After );
        CheckInvalidDraft( studio, buffer, draft );
        var help = AutomationProperties.GetHelpText( BookTab( studio, BookSide.Revision ) );
        Assert.EndsWith( DocumentSurfacesText.InvalidDraftTabHelp, help, StringComparison.Ordinal );

        ReplaceBehindMenu( BookSide.Revision, "samples/revision.epub" );
        Assert.NotSame( revision, studio.Session.Project.After );
        Assert.False( studio.Session.HasDrafts );
        Assert.DoesNotContain( StudioClasses.Draft, BookTab( studio, BookSide.Revision ).Classes );
        ReplaceBehindMenu( BookSide.Original, "samples/original.html" );
        Assert.NotSame( original, studio.Session.Project.Before );

        // The strip still answers the keyboard after both replacements.
        Assert.True( BookTab( studio, studio.State.ActiveSide ).Focus() );
        var other = studio.State.ActiveSide == BookSide.Original ? BookSide.Revision : BookSide.Original;
        KeyStroke( studio, Key.Right, RawInputModifiers.None, PhysicalKey.ArrowRight, null );
        Pump( studio.WhenIdleAsync() );
        Assert.Equal( other, studio.State.ActiveSide );
        Assert.True( BookTab( studio, other ).IsKeyboardFocusWithin );
        return;

        void ReplaceBehindMenu( BookSide side, string sample )
        {
            var close = RequestedMenu( BookTab( studio, side ) ).Items.OfType<MenuItem>().Single( item => Equals( item.Tag, DocumentTabCommands.Close ) );
            Replace( side, sample, ConfirmationChoice.Discard );
            studio.ActivateBookSource( side, studio.Session.BookFor( side )!.Documents[ 0 ].Path );
            Settle( studio );
            close.RaiseEvent( new RoutedEventArgs( MenuItem.ClickEvent ) );
            Settle( studio );
            Assert.Equal( 2, studio.BookTabs.ItemCount );
            Assert.Equal( side, studio.State.ActiveSide );
        }

        void Replace( BookSide side, string sample, ConfirmationChoice answer )
        {
            studio.Answers.Unsaved = () =>
            {
                prompts ++;
                return Task.FromResult( answer );
            };
            Pump( studio.OpenBookFromPathAsync( side, Path.Combine( RepositoryRoot, sample ) ) );
            Settle( studio );
        }
    }

    [ AvaloniaFact( DisplayName = "Book tabs switch active sources and explicit stylesheet navigation stays available in Compare" ) ]
    public void BookTabsSwitchActiveSources()
    {
        var revision = StylesheetNavigationBook();
        var studio = OpenComparison( NavigationBook(), revision );
        studio.DocumentTabs.SelectedItem = studio.DocumentTabs.Items.OfType<TabItem>().Single( tab => tab.Tag is BookSide.Original );
        Dispatcher.UIThread.RunJobs();
        Assert.True( studio.State.ActiveSide == BookSide.Original && studio.DocumentStatus.Text!.Contains( RibbonText.EntireEpub, StringComparison.Ordinal ), "The book tab did not activate the whole Original" );
        var css = revision.Resources.Keys.Single( path => path.EndsWith( ".css", StringComparison.Ordinal ) );
        studio.ActivateBookSource( BookSide.Revision, css );
        Pump( studio.RefreshLiveAsync() );
        Assert.True( studio.Views[ BookSide.Revision ].Editors.TryGetValue( css, out var editor ) && !editor.IsReadOnly, "Compare lost explicit stylesheet editing" );
        Assert.True( studio.DocumentTabs is { SelectedItem: TabItem { Tag: BookSide.Revision }, ItemCount: 2 }, "Stylesheet navigation created a primary resource tab" );
    }
}
