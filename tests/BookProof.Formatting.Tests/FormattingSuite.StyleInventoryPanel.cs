using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Themes.Fluent;
using Vipl.BookProof.UI.Diagnostics;
using Xunit;

namespace Vipl.BookProof.Formatting.Tests;

// Issue #599 ("review docked Styles surface and reuse existing transactional style commands for edits. Preserve effective
// cascade, live preview, usage counts, draft/history safety"), follow-up to #466. The Classes pane took the place of the
// modal inventory. Its checks run without the application; the GUI suite shows the pane in the workspace.
public sealed partial class FormattingSuite
{
    /// <summary>The workspace of the pane: it records the commands the pane starts and the failures of its events.</summary>
    private sealed class InventoryHost( EditingSession session, EventWork events ) : IStyleInventoryHost
    {
        internal List<string> Started { get; } = [];

        internal Func<CancellationToken, Task> Pause { get; set; } = _ => Task.CompletedTask;

        internal bool Editable { get; set; } = true;

        public EditingSession Session { get; set; } = session;

        public EventWork Events => events;

        public Task WaitForPauseAsync( CancellationToken cancellation ) => Pause( cancellation );

        public bool Available( string command ) => Editable;

        public void StartCommand( string id ) => Started.Add( id );
    }

    /// <summary>A pane that is shown in a window over the style library of a small book.</summary>
    private sealed class PaneCase : IDisposable
    {
        private readonly NameScope _names = new();
        private readonly List<Exception> _failures = [];
        private readonly Window _window;

        internal PaneCase( LibraryCase library )
        {
            // The menu of a class needs the overlay layer of a templated window.
            Application.Current!.Styles.AddRange( [ new FluentTheme(), new FormattingModule().CreateStyles() ] );
            Library = library;
            Host = new( library.Session, new( _failures.Add ) );
            Pane = new( Host, library.Workflows, _names );
            ChapterBuffer = library.Session.Open( Revision, LibraryChapter );
            _window = new()
            {
                Content = Pane.Content
            };
            _window.Show();
        }

        internal LibraryCase Library { get; }

        internal InventoryHost Host { get; }

        internal StyleInventoryPanel Pane { get; }

        internal SourceBuffer ChapterBuffer { get; }

        internal bool Shown
        {
            set => _window.Content = value ? Pane.Content : null;
        }

        internal T Find<T>( string name ) where T : Control => _names.Find<T>( "StudioStyleInventory" + name ) ?? throw new InvalidOperationException( name );

        internal string[] Rows( string list ) => [ .. Find<ListBox>( list ).Items.Select( item => item!.ToString()! ) ];

        internal bool Enabled( string button ) => Find<Button>( button ).IsEnabled;

        internal async Task PressAsync( string button )
        {
            Find<Button>( button ).RaiseEvent( new RoutedEventArgs( Button.ClickEvent ) );
            await SettleAsync();
        }

        internal async Task ChooseAsync( string name )
        {
            var classes = Find<ListBox>( "Classes" );
            classes.SelectedIndex = Array.FindIndex( Rows( "Classes" ), row => row.StartsWith( name + " · ", StringComparison.Ordinal ) );
            Assert.True( classes.SelectedIndex >= 0, name );
            await SettleAsync();
        }

        /// <summary>Edits the chapter as the editor does, which refreshes the pane after every change of the session.</summary>
        internal async Task TypeAsync( string source )
        {
            Library.Session.UpdateDraft( ChapterBuffer, source );
            Pane.Refresh();
            await SettleAsync();
        }

        /// <summary>Replaces a part of the chapter as it is now.</summary>
        internal Task TypeAsync( string found, string replacement ) => TypeAsync( ChapterBuffer.Draft.Replace( found, replacement, StringComparison.Ordinal ) );

        internal async Task SettleAsync()
        {
            await Host.Events.WhenIdle();
            Assert.Empty( _failures );
        }

        public void Dispose()
        {
            _window.Close();
            Pane.Dispose();
        }
    }

    private static string ClassRow( string name, string origin, int uses, int documents ) => name + " · " + ControlsText.Format( FormattingText.StyleInventoryRow, origin, uses, documents );

    [ AvaloniaFact( DisplayName = "The Classes pane follows drafts and Undo, keeps the chosen class and opens only a place that still stands" ) ]
    public async Task ClassesPaneFollowsDrafts()
    {
        using PaneCase shown = new( await LibraryAsync() );
        await shown.SettleAsync();
        var ( classes, session, committed ) = ( shown.Find<ListBox>( "Classes" ), shown.Library.Session, shown.ChapterBuffer.Draft );
        var history = session.HistoryCount;
        var lead = ClassRow( "Lead", FormattingText.StyleOriginNamed, 0, 0 );
        Assert.Equal( [ lead ], shown.Rows( "Classes" ) );
        Assert.True( classes.SelectedIndex == 0 && shown.Rows( "Rules" ) is [ var rule ] && rule.Contains( shown.Library.Lead.ClassName, StringComparison.Ordinal ) );
        Assert.Equal( FormattingText.StyleInventoryNoUse, shown.Find<TextBlock>( "Use" ).Text );
        Assert.True( shown.Enabled( "OpenRule" ) && !shown.Enabled( "GoToUse" ) && shown.Enabled( "Modify" ) && shown.Enabled( "FindInstances" ) );

        // A class that only a draft uses is listed while the user types, beside the chosen one.
        var draft = committed.Replace( "<p>Beta", "<p class=\"ghost\" style=\"color: navy\">Beta", StringComparison.Ordinal );
        await shown.TypeAsync( draft );
        var ghost = ClassRow( ".ghost", FormattingText.StyleOriginUndefined, 1, 1 );
        Assert.Equal( [ lead, ghost ], shown.Rows( "Classes" ) );
        Assert.Equal( 0, classes.SelectedIndex );
        await shown.ChooseAsync( ".ghost" );
        Assert.Equal( "styles.xhtml · paragraph 2 · <p> Beta", shown.Find<TextBlock>( "Use" ).Text );
        Assert.True( shown.Rows( "Rules" ) is [] && shown.Rows( "Effect" ) is [ var color ] && color.StartsWith( "color: rgba(0, 0, 128, 1)", StringComparison.Ordinal ) && shown.Enabled( "GoToUse" ) && !shown.Enabled( "OpenRule" ),
            string.Join( " | ", shown.Rows( "Effect" ) ) );
        Assert.True( !shown.Enabled( "Modify" ) && !shown.Enabled( "FindInstances" ) );
        Assert.Equal( FormattingText.StyleInventoryNoStyle, AutomationProperties.GetHelpText( shown.Find<Button>( "Modify" ) ) );
        await shown.PressAsync( "GoToUse" );
        Assert.Equal( ( LibraryChapter, 1 ), ( shown.Library.Host.Locations.Single().Path, shown.Library.Host.Locations.Single().BlockIndex ) );
        Assert.Equal( ControlsText.Format( FormattingText.StyleInventoryOpened, LibraryChapter ), shown.Library.LastReport );

        // An edit that changes no row leaves the list as it is, so its place and its focus stay.
        var rows = classes.ItemsSource;
        await shown.TypeAsync( draft.Replace( "Beta", "Beta and more", StringComparison.Ordinal ) );
        Assert.Same( rows, classes.ItemsSource );
        Assert.Equal( "styles.xhtml · paragraph 2 · <p> Beta and more", shown.Find<TextBlock>( "Use" ).Text );

        // A place that moved after it was read, or that stands in an invalid draft, is not opened. The invalid draft counts as it last was valid.
        foreach ( var source in new[] { draft.Replace( "Alpha", "Longer than before", StringComparison.Ordinal ), "<broken" } )
        {
            session.UpdateDraft( shown.ChapterBuffer, source );
            await shown.PressAsync( "GoToUse" );
            Assert.Equal( ControlsText.Format( FormattingText.StyleInventoryPlaceChanged, LibraryChapter ), shown.Library.LastReport );
        }

        Assert.Single( shown.Library.Host.Locations );
        await shown.TypeAsync( "<broken" );
        Assert.Equal( [ lead, ghost ], shown.Rows( "Classes" ) );
        await shown.PressAsync( "GoToUse" );
        Assert.Single( shown.Library.Host.Locations );

        // Taking the draft back removes its class. The class that took its place is chosen.
        await shown.TypeAsync( committed );
        Assert.Equal( [ lead ], shown.Rows( "Classes" ) );
        Assert.True( classes.SelectedIndex == 0 && shown.Rows( "Rules" ).Length == 1 );
        Assert.True( !shown.ChapterBuffer.Modified && session.HistoryCount == history );
    }

    [ AvaloniaFact( DisplayName = "The Classes pane reads after a pause in typing, and only while it is shown" ) ]
    public async Task ClassesPaneReadsInPauses()
    {
        using PaneCase shown = new( await LibraryAsync() );
        await shown.SettleAsync();
        var ( session, committed, pauses ) = ( shown.Library.Session, shown.ChapterBuffer.Draft, 0 );
        shown.Host.Pause = cancellation =>
        {
            pauses ++;
            return Task.Delay( Timeout.Infinite, cancellation );
        };
        session.UpdateDraft( shown.ChapterBuffer, committed.Replace( "<p>Beta", "<p class=\"first\">Beta", StringComparison.Ordinal ) );
        shown.Pane.Refresh();
        shown.Pane.Refresh();
        Assert.True( pauses == 1 && shown.Rows( "Classes" ).Length == 1, "The pane read the classes before the pause, or it waited twice for one change" );
        // The next key ends the wait of the one before it.
        shown.Host.Pause = _ => Task.CompletedTask;
        await shown.TypeAsync( committed.Replace( "<p>Beta", "<p class=\"second\">Beta", StringComparison.Ordinal ) );
        Assert.Contains( ClassRow( ".second", FormattingText.StyleOriginUndefined, 1, 1 ), shown.Rows( "Classes" ) );
        Assert.Equal( 2, shown.Rows( "Classes" ).Length );

        shown.Shown = false;
        await shown.TypeAsync( committed );
        Assert.Equal( 2, shown.Rows( "Classes" ).Length );
        shown.Shown = true;
        await shown.SettleAsync();
        Assert.Single( shown.Rows( "Classes" ) );
        session.RemoveBook( Revision );
        shown.Pane.Refresh();
        await shown.SettleAsync();
        Assert.True( shown.Rows( "Classes" ) is [] && shown.Find<TextBlock>( "Note" ) is { IsVisible: true } note && note.Text == ControlsText.OpenARevisionEPUBFirst );
    }

    // TD-81 (#634): work for a replaced book ends with it, here also the wait for a pause in typing. None of its classes and
    // places may be offered while the next book is read.
    [ AvaloniaFact( DisplayName = "The Classes pane lets go of a replaced book at once and reads the next one" ) ]
    public async Task ClassesPaneLeavesAReplacedBook()
    {
        using PaneCase shown = new( await LibraryAsync() );
        await shown.TypeAsync( "<p>Beta", "<p class=\"earlier\">Beta" );
        await shown.ChooseAsync( ".earlier" );
        Assert.True( shown.Enabled( "GoToUse" ) );
        shown.Host.Pause = cancellation => Task.Delay( Timeout.Infinite, cancellation );
        shown.Library.Session.UpdateDraft( shown.ChapterBuffer, shown.ChapterBuffer.Draft.Replace( "Beta", "Beta and more", StringComparison.Ordinal ) );
        shown.Pane.Refresh();

        var next = ( await LibraryAsync() ).Session;
        var chapter = next.Open( Revision, LibraryChapter );
        next.UpdateDraft( chapter, chapter.Draft.Replace( "<p>Alpha", "<p class=\"later\">Alpha", StringComparison.Ordinal ) );
        shown.Host.Session = next;
        shown.Pane.Reset();
        Assert.True( shown.Rows( "Classes" ) is [] && shown.Find<TextBlock>( "Note" ) is { IsVisible: true } note && note.Text == FormattingText.StyleInventoryReading );
        Assert.False( shown.Enabled( "GoToUse" ) || shown.Enabled( "OpenRule" ) || shown.Enabled( "Modify" ) || shown.Enabled( "FindInstances" ) );
        await shown.SettleAsync();
        Assert.Equal( [ ClassRow( "Lead", FormattingText.StyleOriginNamed, 0, 0 ), ClassRow( ".later", FormattingText.StyleOriginUndefined, 1, 1 ) ], shown.Rows( "Classes" ) );
    }

    [ AvaloniaFact( DisplayName = "The Classes pane chooses the class of a style and edits it through the commands of the style library" ) ]
    public async Task ClassesPaneStartsStyleCommands()
    {
        using PaneCase shown = new( await LibraryAsync() );
        await shown.TypeAsync( "<p>Alpha", "<p class=\"ghost\">Alpha" );
        await shown.ChooseAsync( ".ghost" );
        var classes = shown.Find<ListBox>( "Classes" );
        classes.RaiseEvent( new ContextRequestedEventArgs() );
        Assert.False( classes.ContextMenu!.IsOpen, "A class without a style of the catalog opened an empty menu" );
        shown.Pane.Choose( shown.Library.Lead.Id );
        await shown.SettleAsync();
        Assert.Equal( 0, classes.SelectedIndex );
        await shown.PressAsync( "Modify" );
        await shown.PressAsync( "FindInstances" );
        Assert.Equal( [ StyleCommands.ModifyPrefix + shown.Library.Lead.Id, StyleCommands.InstancesPrefix + shown.Library.Lead.Id ], shown.Host.Started );

        // The menu of a class offers what the style galleries offer for its style.
        classes.RaiseEvent( new ContextRequestedEventArgs() );
        var actions = classes.ContextMenu.Items.OfType<MenuItem>().ToArray();
        Assert.Equal( FormattingGallery.StyleActions( shown.Library.Lead ).Select( action => action.Title ), actions.Select( item => item.Header as string ) );
        actions[ ^ 1 ].RaiseEvent( new RoutedEventArgs( MenuItem.ClickEvent ) );
        Assert.Equal( StyleCommands.UpdatePrefix + shown.Library.Lead.Id, shown.Host.Started[ ^ 1 ] );
        classes.ContextMenu.Close();
        shown.Host.Editable = false;
        shown.Pane.Refresh();
        Assert.True( !shown.Enabled( "Modify" ) && !shown.Enabled( "FindInstances" ) );
    }
}
