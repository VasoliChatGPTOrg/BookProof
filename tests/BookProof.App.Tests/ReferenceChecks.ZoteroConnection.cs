using Avalonia.Automation;



namespace Vipl.BookProof.App.Tests;

public sealed partial class ReferenceChecks
{
    /// <summary>Runs Connect Zotero and returns its dialog once the first check has answered.</summary>
    private static ( Task Command, Window Dialog ) OpenZoteroConnection( StudioWindow studio )
    {
        var command = studio.ExecuteAsync( "zotero-connect" );
        WaitForUi( () => command.IsCompleted || ViewWindows<ZoteroConnectionDialog>( studio ).Any() );
        var dialog = ViewWindows<ZoteroConnectionDialog>( studio ).Single();
        WaitForUi( () => ViewOf<ZoteroConnectionDialog>( dialog ).Checking.IsCompleted );
        return ( command, dialog );
    }

    /// <summary>Sets what the scripted Zotero is, asks the dialog to check again and waits for the answer.</summary>
    private static void RecheckZotero( Window dialog, ReferenceProviderStatus state )
    {
        ScriptedZotero.State = state;
        Find<Button>( dialog, "ZoteroCheck" ).RaiseEvent( new RoutedEventArgs( Button.ClickEvent ) );
        WaitForUi( () => ViewOf<ZoteroConnectionDialog>( dialog ).Checking.IsCompleted );
    }

    /// <summary>Connects or disconnects the scripted Zotero through the connection dialog, as a reader does.</summary>
    private static void SetZoteroConnected( StudioWindow studio, bool connected )
    {
        ScriptedZotero.State = ReferenceProviderStatus.Connected;
        var ( command, dialog ) = OpenZoteroConnection( studio );
        Find<Button>( dialog, connected ? "ZoteroConnect" : "ZoteroDisconnect" ).RaiseEvent( new RoutedEventArgs( Button.ClickEvent ) );
        Pump( command );
    }

    private static ( Task Command, Window Dialog ) OpenZoteroLibrary( StudioWindow studio )
    {
        var command = studio.ExecuteAsync( "citation-library" );
        WaitForUi( () => command.IsCompleted || ViewWindows<ZoteroLibraryDialog>( studio ).Any() );
        var dialog = ViewWindows<ZoteroLibraryDialog>( studio ).SingleOrDefault() ?? throw new CheckFailedException( "The library did not open: " + studio.GlobalStatus.Text );
        WaitForUi( () => ViewOf<ZoteroLibraryDialog>( dialog ).Loading.IsCompleted );
        return ( command, dialog );
    }

    /// <summary>Opens the library and searches it for the two scripted editions of the Kritik der reinen Vernunft.</summary>
    private static ( Task Command, Window Dialog, ListBox Editions ) OpenKantEditions( StudioWindow studio )
    {
        var ( command, dialog ) = OpenZoteroLibrary( studio );
        Find<TextBox>( dialog, "ZoteroLibrarySearch" ).Text = "Kritik";
        Dispatcher.UIThread.RunJobs();
        WaitForUi( () => ViewOf<ZoteroLibraryDialog>( dialog ).Loading.IsCompleted );
        return ( command, dialog, Find<ListBox>( dialog, "ZoteroLibraryRecords" ) );
    }

    // #387 and #687. The library and Update records checks start from the same disconnected revision and compare its bytes at the end.
    private ( StudioWindow Studio, Dictionary<string, byte[]> Initial ) OpenDisconnectedZoteroRevision()
    {
        ScriptedZotero.State = ReferenceProviderStatus.NotRunning;
        var studio = OpenRevision( Sample( "revision.epub" ) );
        return ( studio, Snapshot( studio.Session.Project.After! ) );
    }

    // #387 and #659. Share the real picker setup and cleanup from e23e1fc6 across both lifetime checks.
    private void ZoteroPickerTest( Action<StudioWindow, Task, Window> scenario )
    {
        var studio = OpenRevision( Sample( "revision.epub" ) );
        try
        {
            SetZoteroConnected( studio, true );
            var ( command, dialog ) = OpenZoteroLibrary( studio );
            scenario( studio, command, dialog );
        }
        finally
        {
            CloseZoteroLibraryWorkspace( studio );
        }
    }

    // #387, #648 and #659. The picker can close before Avalonia delivers its text change.
    // The old handler called Begin on an already disposed LatestOperation.
    [ AvaloniaFact( DisplayName = "A queued Zotero search cannot restart work after the picker closes" ) ]
    public void ClosedZoteroSearch() => ZoteroPickerTest( ( studio, command, dialog ) =>
    {
        var loading = ViewOf<ZoteroLibraryDialog>( dialog ).Loading;
        Find<TextBox>( dialog, "ZoteroLibrarySearch" ).Text = "Kritik";
        dialog.Close();
        Pump( command );
        Dispatcher.UIThread.RunJobs();
        Assert.True( ReferenceEquals( loading, ViewOf<ZoteroLibraryDialog>( dialog ).Loading ) && studio.Session.Project.Citations.Items.IsEmpty );
    } );

    // #387. A text box reports its unchanged text once more after the picker opens. That used to start the library again: it could cancel the
    // collections, or show the first page over the one that Load more had just added.
    [ AvaloniaFact( DisplayName = "An unchanged Zotero search does not replace the page or the collections being read" ) ]
    public void UnchangedZoteroSearch() => ZoteroPickerTest( ( _, _, dialog ) =>
    {
        var view = ViewOf<ZoteroLibraryDialog>( dialog );
        var search = Find<TextBox>( dialog, "ZoteroLibrarySearch" );
        Assert.True( Find<ComboBox>( dialog, "ZoteroLibraryCollection" ).ItemCount > 1 );
        Find<Button>( dialog, "ZoteroLibraryMore" ).RaiseEvent( new RoutedEventArgs( Button.ClickEvent ) );
        var loading = view.Loading;
        search.RaiseEvent( new TextChangedEventArgs( TextBox.TextChangedEvent ) );
        Assert.Same( loading, view.Loading );
        WaitForUi( () => view.Loading.IsCompleted );
        Assert.Equal( 2 * ReferenceQuery.MaximumPage, Find<ListBox>( dialog, "ZoteroLibraryRecords" ).ItemCount );
        search.Text = "Kritik";
        Dispatcher.UIThread.RunJobs();
        Assert.NotSame( loading, view.Loading );
    } );

    // Issue #387: the citation picker searches and browses the connected Zotero library; this protects paging, telling
    // editions apart, kept choices across searches, offline reuse of what was read and a single Undo step.
    [ AvaloniaFact( DisplayName = "Zotero library searches and pages real records, tells editions apart, keeps chosen records across searches, works offline from what it read and adds them in one Undo step" ) ]
    public void ZoteroLibraryWorkflow()
    {
        var ( studio, initial ) = OpenDisconnectedZoteroRevision();
        try
        {
            Assert.True( studio.CommandUnavailable( "citation-library" ) == ZoteroUiText.ZoteroConnectFirst, "The library is offered before Zotero is connected" );
            SetZoteroConnected( studio, true );
            Assert.True( studio.CommandUnavailable( "citation-library" ) is null, "The library is unavailable after connecting: " + studio.CommandUnavailable( "citation-library" ) );

            var ( command, dialog ) = OpenZoteroLibrary( studio );
            var records = Find<ListBox>( dialog, "ZoteroLibraryRecords" );
            var status = Find<TextBlock>( dialog, "ZoteroLibraryStatus" );
            var search = Find<TextBox>( dialog, "ZoteroLibrarySearch" );
            var add = Find<Button>( dialog, "ZoteroLibraryAdd" );
            const int total = ScriptedZotero.GeneratedRecords + 3;
            string[] Captions() => [ .. records.Items.OfType<ViewChoice<BibliographicItem>>().Select( row => row.Caption ) ];
            void Search( string text )
            {
                search.Text = text;
                Dispatcher.UIThread.RunJobs();
                WaitForUi( () => ViewOf<ZoteroLibraryDialog>( dialog ).Loading.IsCompleted );
            }

            // A large library arrives a page at a time and nothing is chosen for the reader.
            Assert.True( records.ItemCount == ReferenceQuery.MaximumPage && status.Text == UiText.Format( ZoteroUiText.ZoteroLibraryShowing, ReferenceQuery.MaximumPage, total ) && !add.IsEnabled,
                "The first page is not shown with the library's size: " + status.Text );
            Find<Button>( dialog, "ZoteroLibraryMore" ).RaiseEvent( new RoutedEventArgs( Button.ClickEvent ) );
            WaitForUi( () => ViewOf<ZoteroLibraryDialog>( dialog ).Loading.IsCompleted );
            Assert.True( records.ItemCount == 2 * ReferenceQuery.MaximumPage && Captions().Distinct().Count() == records.ItemCount,
                $"Load more did not append the next page: {records.ItemCount} records, {status.Text}, search \"{search.Text}\"" );

            // #387 and #659: Load more must pass a page of skipped records and stop at the provider's end.
            Search( "paged" );
            var more = Find<Button>( dialog, "ZoteroLibraryMore" );
            Assert.True( records.ItemCount == 0 && more.IsEnabled, "A skipped record hid the rest of the library" );
            more.RaiseEvent( new RoutedEventArgs( Button.ClickEvent ) );
            WaitForUi( () => ViewOf<ZoteroLibraryDialog>( dialog ).Loading.IsCompleted );
            Assert.True( records.ItemCount == 1 && Captions().Single().Contains( "Paged book", StringComparison.Ordinal ) && !more.IsEnabled,
                "Load more repeated the skipped record or stayed enabled at the end" );

            // Two editions of one title stay distinguishable, and a newer search replaces an older one.
            search.Text = "Annual";
            Dispatcher.UIThread.RunJobs();
            Search( "Kritik" );
            var editions = Captions();
            Assert.True( editions.Length == 2 && editions[ 0 ] != editions[ 1 ] && editions.All( caption => caption.Contains( "Kritik der reinen Vernunft", StringComparison.Ordinal ) ) && editions[ 0 ].Contains( "1781", StringComparison.Ordinal ),
                "The editions are not listed apart, or a stale search answered: " + string.Join( " | ", editions.Take( 4 ) ) );
            records.SelectAll();
            Search( "авлија" );
            Assert.True( Captions().Single().Contains( "Андрић", StringComparison.Ordinal ) && add.Content as string == UiText.Format( ZoteroUiText.ZoteroAddCountToProject, 2 ), "A non-Latin record is not found, or the chosen editions were dropped by the next search" );
            records.SelectAll();
            Search( "no such work" );
            Assert.True( records.ItemCount == 0 && status.Text == ZoteroUiText.ZoteroLibraryEmpty && add.Content as string == UiText.Format( ZoteroUiText.ZoteroAddCountToProject, 3 ), "An empty search is not reported, or lost the chosen records" );
            SaveCapture( dialog, "zotero-library.png" );

            // When the client stops answering, the records read earlier are searched and marked offline.
            ScriptedZotero.State = ReferenceProviderStatus.NotRunning;
            Search( "Kritik" );
            Assert.True( records.ItemCount == 2 && status.Text == UiText.Format( ZoteroUiText.ZoteroLibraryOffline, 2, 2 ) && records.SelectedItems!.Count == 2, "Offline, the remembered editions are not shown as chosen: " + status.Text );
            Assert.True( studio.Session.Project.Citations.Items.IsEmpty && !studio.Session.HasDrafts, "Browsing changed the project before confirmation" );

            add.RaiseEvent( new RoutedEventArgs( Button.ClickEvent ) );
            Pump( command );
            var added = studio.Session.Project.Citations.Items;
            Assert.True( added.Select( item => item.Key.Item ).SequenceEqual( [ "KANT1781", "KANT1787", "ANDR1954" ] ) && added.All( item => item is { Key: { Provider: "zotero", Library: "user:7001" }, Version: "7" } )
                && studio.GlobalStatus.Text == UiText.Format( ZoteroUiText.ZoteroRecordsAdded, 3, 0, 0 ),
                "The chosen records were not added with their identity and version: " + studio.GlobalStatus.Text );
            Assert.True( Preserved( studio.Session.Project.After!, initial ) && !studio.Session.HasDrafts, "Adding records changed the book" );

            // Offline, the library still opens from what was read; records in the project are marked and adding them again changes nothing.
            ( command, dialog ) = OpenZoteroLibrary( studio );
            records = Find<ListBox>( dialog, "ZoteroLibraryRecords" );
            Assert.True( records.Items.OfType<ViewChoice<BibliographicItem>>().Count( row => row.Caption == UiText.Format( ZoteroUiText.ZoteroRecordInProject, row.Caption.Replace( UiText.Format( ZoteroUiText.ZoteroRecordInProject, "" ), "" ) ) ) == 3,
                "Records already in the project are not marked" );
            dialog.Close();
            Pump( command );
            Assert.True( studio.Session.Project.Citations.Items.Length == 3, "Closing the library changed the project" );
            Execute( studio, "undo" );
            Assert.True( studio.Session.Project.Citations.Items.IsEmpty && Preserved( studio.Session.Project.After!, initial ), "Undo did not remove the added records in one step" );
        }
        finally
        {
            CloseZoteroLibraryWorkspace( studio );
        }
    }

    // #387, #648 and #659. Replacing a revision can retain both the session and the citation
    // library. Confirming the old picker must not import into that replacement or add to its Undo.
    [ AvaloniaFact( DisplayName = "Zotero library confirmation belongs to the revision that opened the picker" ) ]
    public void ReplacedZoteroRevision() => ZoteroPickerTest( ( studio, command, dialog ) =>
    {
        Find<ListBox>( dialog, "ZoteroLibraryRecords" ).SelectedIndex = 0;
        var confirm = Find<Button>( dialog, "ZoteroLibraryAdd" );
        Assert.True( confirm.IsEnabled );

        var session = studio.Session;
        var project = session.Project;
        var library = project.Citations;
        var replacement = NavigationBook();
        session.SetBook( BookSide.Revision, replacement );
        var version = session.ChangeVersion;
        Assert.True( ReferenceEquals( library, project.Citations ) && session.HistoryCount == 0 );

        confirm.RaiseEvent( new RoutedEventArgs( Button.ClickEvent ) );
        Pump( command );
        Assert.True( ReferenceEquals( replacement, project.After ) && ReferenceEquals( library, project.Citations ) );
        Assert.True( session.ChangeVersion == version && session.HistoryCount == 0 );
    } );

    // Issue #754: "Browse sources without modifying text. Insert a chosen citation at the saved caret. Show Zotero connection state and preserve
    // local work during disconnect and retry." Without Check again a reader whose Zotero came back had to change the search to read it, and the
    // ribbon said nothing of a connected Zotero that does not answer.
    [ AvaloniaFact( DisplayName = "Browsing Zotero through a lost connection keeps the draft, the caret and the chosen records, and the citation goes to that caret" ) ]
    [ Trait( "Category", "WindowsAcceptance" ) ]
    public void ZoteroRetryKeepsLocalWork()
    {
        const string late = "Annual report 150", typed = "A draft. ";
        ScriptedZotero.State = ReferenceProviderStatus.NotRunning;
        var ( studio, code, original ) = OpenCitationInsertion( withRecords: false );
        try
        {
            string? Shown() => AutomationProperties.GetHelpText( studio.Commands[ "zotero-connect" ][ 0 ] );
            Assert.Equal( ZoteroUiText.ZoteroDisconnected, Shown() );
            SetZoteroConnected( studio, true );
            Assert.Equal( ZoteroUiText.ZoteroConnected, Shown() );
            code.Document.Insert( original.IndexOf( "As", StringComparison.Ordinal ), typed );
            code.CaretOffset = code.Text.IndexOf( CitationInsertCaret, StringComparison.Ordinal );
            Dispatcher.UIThread.RunJobs();
            var ( draft, caret, citations ) = ( code.Text, code.CaretOffset, studio.Session.Project.Citations );

            var ( command, dialog, records ) = OpenKantEditions( studio );
            var again = Find<Button>( dialog, "ZoteroLibraryCheck" );
            Find<ComboBox>( dialog, "ZoteroLibraryCollection" ).SelectedIndex = 1;
            Read();
            records.SelectedIndex = 0;
            Assert.False( again.IsVisible );
            ScriptedZotero.State = ReferenceProviderStatus.NotRunning;
            Read( () => Find<TextBox>( dialog, "ZoteroLibrarySearch" ).Text = late );
            Assert.True( again.IsVisible && records.ItemCount == 0, "A lost connection does not offer another check" );
            SaveCapture( dialog, "win19-754-library-offline.png" );
            Read( () => ClickNamed( dialog, "ZoteroLibraryCheck" ) );
            Assert.Equal( ( true, ZoteroUiText.ZoteroLibraryOfflineEmpty ), ( again.IsVisible, DialogText( dialog, "ZoteroLibraryStatus" ) ) );
            ScriptedZotero.State = ReferenceProviderStatus.Connected;
            Read( () => ClickNamed( dialog, "ZoteroLibraryCheck" ) );
            Assert.Equal( ( false, ZoteroUiText.ZoteroLibraryEmpty ), ( again.IsVisible, DialogText( dialog, "ZoteroLibraryStatus" ) ) );
            Assert.Equal( 1, Find<ComboBox>( dialog, "ZoteroLibraryCollection" ).SelectedIndex );
            Read( () => Find<ComboBox>( dialog, "ZoteroLibraryCollection" ).SelectedIndex = 0 );
            Assert.Equal( 1, records.ItemCount );
            Assert.Equal( UiText.Format( ZoteroUiText.ZoteroAddCountToProject, 1 ), Find<Button>( dialog, "ZoteroLibraryAdd" ).Content );

            // Zotero closes again while the reader leaves the library without a choice.
            ScriptedZotero.State = ReferenceProviderStatus.NotRunning;
            Read( () => Find<TextBox>( dialog, "ZoteroLibrarySearch" ).Text = "авлија" );
            dialog.Close();
            Pump( command );
            Assert.Equal( UiText.Format( ControlsText.TwoPartDetail, ZoteroUiText.ZoteroStatusNotRunning, ZoteroUiText.ZoteroStartInstructions ), Shown() );
            Assert.Equal( ( draft, caret ), ( code.Text, code.CaretOffset ) );
            Assert.Same( citations, studio.Session.Project.Citations );

            ScriptedZotero.State = ReferenceProviderStatus.Connected;
            ( command, dialog, records ) = OpenKantEditions( studio );
            records.SelectedIndex = 1;
            ClickNamed( dialog, "ZoteroLibraryAdd" );
            Pump( command );
            Assert.Equal( ZoteroUiText.ZoteroConnected, Shown() );
            Assert.Equal( ( draft, caret ), ( code.Text, code.CaretOffset ) );
            SetZoteroConnected( studio, false );
            Assert.Equal( ZoteroUiText.ZoteroDisconnected, Shown() );

            AnswerCitation( studio, CitationPlacement.AtCaret );
            Execute( studio, "add-citation" );
            Assert.Equal( draft.Insert( caret, "<span id=\"bookproof-citation-1\">(Kant, 1787)</span>" ), studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ].Text );

            void Read( Action? act = null )
            {
                act?.Invoke();
                Dispatcher.UIThread.RunJobs();
                WaitForUi( () => ViewOf<ZoteroLibraryDialog>( dialog ).Loading.IsCompleted );
            }
        }
        finally
        {
            CloseZoteroLibraryWorkspace( studio );
        }
    }

    private static void CloseZoteroLibraryWorkspace( StudioWindow studio )
    {
        foreach ( var open in studio.OwnedWindows.ToArray() )
        {
            open.Close();
        }

        Dispatcher.UIThread.RunJobs();
        SetZoteroConnected( studio, false );
        ScriptedZotero.State = ReferenceProviderStatus.NotRunning;
        studio.CloseTestSession();
    }

    [ AvaloniaFact( DisplayName = "Connect Zotero shows the client's true state with setup instructions, connects only a readable client and disconnects without touching the project" ) ]
    public void ZoteroConnectionWorkflow()
    {
        ScriptedZotero.State = ReferenceProviderStatus.NotRunning;
        ScriptedZotero.Requests.Clear();
        try
        {
            var studio = OpenRevision( Sample( "revision.epub" ) );
            var citations = studio.Session.Project.Citations;
            var version = studio.Session.ChangeVersion;
            Assert.True( studio.CommandUnavailable( "zotero-connect" ) is null, "Connect Zotero is unavailable: " + studio.CommandUnavailable( "zotero-connect" ) );

            // Every state the client can be in is named with what to do about it, and none of them can be connected.
            var ( command, dialog ) = OpenZoteroConnection( studio );
            var connect = Find<Button>( dialog, "ZoteroConnect" );
            bool Shows( ReferenceProviderStatus state ) => ( Find<TextBlock>( dialog, "ZoteroStatus" ).Text, Find<TextBlock>( dialog, "ZoteroInstructions" ).Text ) == ZoteroUiText.DescribeDesktopStatus( state );
            Assert.True( Shows( ReferenceProviderStatus.NotRunning ) && !connect.IsEnabled && !Find<Button>( dialog, "ZoteroDisconnect" ).IsVisible, "An absent client is not reported, or can be connected" );
            foreach ( var state in new[]
            {
                ReferenceProviderStatus.Disabled, ReferenceProviderStatus.Unsupported, ReferenceProviderStatus.InvalidResponse
            } )
            {
                RecheckZotero( dialog, state );
                Assert.True( Shows( state ) && !connect.IsEnabled && Find<TextBlock>( dialog, "ZoteroInstructions" ).Text!.Length > 0, state + " is not reported with instructions, or can be connected" );
            }

            Assert.True( ShellActions( dialog ).Buttons.Where( button => button.IsVisible ).Select( button => button.Name ).SequenceEqual( [ "ZoteroCheck", null, "ZoteroConnect" ] ), "The dialog's actions are not in the shell's row" );
            SaveCapture( dialog, "zotero-connection-disabled.png" );

            // A readable client can be connected; the choice is saved and the status line says so.
            RecheckZotero( dialog, ReferenceProviderStatus.Connected );
            Assert.True( Shows( ReferenceProviderStatus.Connected ) && connect.IsEnabled, "A readable client cannot be connected" );
            connect.RaiseEvent( new RoutedEventArgs( Button.ClickEvent ) );
            Pump( command );
            Assert.True( studio.GlobalStatus.Text == ZoteroUiText.ZoteroConnected, "Connecting was not confirmed: " + studio.GlobalStatus.Text );

            // Closing the dialog keeps the connection; Disconnect ends it and keeps the project as it was.
            ( command, dialog ) = OpenZoteroConnection( studio );
            Assert.True( Find<Button>( dialog, "ZoteroDisconnect" ).IsVisible, "A connected client does not offer Disconnect" );
            dialog.Close();
            Pump( command );
            Assert.True( studio.GlobalStatus.Text == ZoteroUiText.ZoteroConnected, "Closing the dialog changed the connection" );
            ( command, dialog ) = OpenZoteroConnection( studio );
            Find<Button>( dialog, "ZoteroDisconnect" ).RaiseEvent( new RoutedEventArgs( Button.ClickEvent ) );
            Pump( command );
            ( command, dialog ) = OpenZoteroConnection( studio );
            Assert.True( studio.GlobalStatus.Text == ZoteroUiText.ZoteroDisconnected && !Find<Button>( dialog, "ZoteroDisconnect" ).IsVisible, "Disconnecting was not saved" );
            dialog.Close();
            Pump( command );

            Assert.True( ReferenceEquals( studio.Session.Project.Citations, citations ) && studio.Session.ChangeVersion == version && !studio.Session.HasDrafts, "Connecting or disconnecting changed the project" );
            Assert.True( ScriptedZotero.Requests.Count > 0 && ScriptedZotero.Requests.All( uri => uri.IsLoopback ), "A request left this computer" );
            studio.CloseTestSession();
        }
        finally
        {
            ScriptedZotero.State = ReferenceProviderStatus.NotRunning;
        }
    }
}
