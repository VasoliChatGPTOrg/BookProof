using System.IO.Compression;
using System.Text;
using Avalonia.Automation;
using Vipl.BookProof.Ribbon.Rendering;
using Vipl.BookProof.Zotero.Localization;

namespace Vipl.BookProof.App.Tests;

public sealed partial class ReferenceChecks
{
    /// <summary>Runs Connect Zotero web API and returns its dialog.</summary>
    private static ( Task Command, Window Dialog ) OpenZoteroWebConnection( StudioWindow studio )
    {
        var command = studio.ExecuteAsync( "zotero-web-connect" );
        WaitForUi( () => command.IsCompleted || ViewWindows<ZoteroWebConnectionDialog>( studio ).Any() );
        var dialog = ViewWindows<ZoteroWebConnectionDialog>( studio ).SingleOrDefault() ?? throw new CheckFailedException( "The web connection did not open: " + studio.GlobalStatus.Text );
        return ( command, dialog );
    }

    /// <summary>Types <paramref name="key"/> into the dialog and presses Connect, as a reader does, and waits for the API's answer.</summary>
    private static void EnterZoteroWebKey( Window dialog, string key )
    {
        Find<TextBox>( dialog, "ZoteroWebKey" ).Text = key;
        Dispatcher.UIThread.RunJobs();
        Find<Button>( dialog, "ZoteroWebConnect" ).RaiseEvent( new RoutedEventArgs( Button.ClickEvent ) );
        WaitForUi( () => ViewOf<ZoteroWebConnectionDialog>( dialog ).Connecting.IsCompleted );
    }

    /// <summary>Connects the scripted web API with its valid key through the dialog.</summary>
    private static void ConnectZoteroWeb( StudioWindow studio )
    {
        ScriptedZoteroWeb.State = ScriptedZoteroWeb.Answer.Library;
        var ( command, dialog ) = OpenZoteroWebConnection( studio );
        EnterZoteroWebKey( dialog, ScriptedZoteroWeb.ValidKey );
        Pump( command );
    }

    /// <summary>Whether a file under <paramref name="directory"/>, or an entry of an archive there, contains <paramref name="secret"/>.</summary>
    private static bool AnyFileContains( string directory, string secret )
    {
        var needle = Encoding.UTF8.GetBytes( secret );
        // The open recovery session holds its lock file exclusively; it is empty and is the only file skipped.
        foreach ( var path in Directory.EnumerateFiles( directory, "*", SearchOption.AllDirectories ).Where( path => Path.GetFileName( path ) != "session.lock" ) )
        {
            var bytes = File.ReadAllBytes( path );
            if ( bytes.AsSpan().IndexOf( needle ) >= 0 )
                return true;
            if ( bytes is not [ ( byte ) 'P', ( byte ) 'K', .. ] )
                continue;
            using var archive = new ZipArchive( new MemoryStream( bytes ), ZipArchiveMode.Read );
            foreach ( var entry in archive.Entries )
            {
                using var content = entry.Open();
                using var copy = new MemoryStream();
                content.CopyTo( copy );
                if ( copy.ToArray().AsSpan().IndexOf( needle ) >= 0 )
                    return true;
            }
        }

        return false;
    }

    // Issue #385 (explicit opt-in, truthful connection state, secure credential abstraction, disconnect): the web API is
    // connected only when the reader enters a key and the API accepts it, the ribbon says what state it is in, offline,
    // throttled and revoked states are named truthfully with records read earlier still usable, and disconnecting removes
    // the key; this protects against silent connections, fake success and a key that leaks into files or messages.
    // Issue #603 (explicit session-only fallback, no leaks): on a device without a credential store the dialog offers no
    // option to remember the key and says it will not be remembered, and a session-only key never reaches the store.
    [ AvaloniaFact( DisplayName = "The Zotero web API connects only on an entered key the API accepts, reports offline, throttled and revoked states truthfully, keeps records read earlier usable and disconnects without a trace of the key" ) ]
    public void ZoteroWebConnectionWorkflow()
    {
        ScriptedZotero.State = ReferenceProviderStatus.NotRunning;
        ScriptedZoteroWeb.State = ScriptedZoteroWeb.Answer.Library;
        ScriptedZoteroWeb.Requests.Clear();
        var studio = OpenRevision( Sample( "revision.epub" ) );
        var statuses = new List<string>();
        try
        {
            var initial = Snapshot( studio.Session.Project.After! );
            var web = studio.ZoteroWeb;

            // Nothing connects at startup or when the workspace changes, and the ribbon says it is not connected.
            Execute( studio, "workspace-references", "workspace-reading", "workspace-edit" );
            Assert.True( ScriptedZoteroWeb.Requests.Count == 0 && web.Status is null && StoredKey() is null, "The web API was asked before the reader connected it" );
            var references = ( RibbonStrip ) SelectRibbonPage( studio, StudioRibbonTab.References ).Content!;
            Control PlacedOnRibbon( string id ) => studio.Commands[ id ].Single( control => control.GetVisualAncestors().Contains( references ) );
            Assert.True( AutomationProperties.GetHelpText( PlacedOnRibbon( "zotero-web-connect" ) ) == ZoteroUiText.ZoteroWebNotConnected && PlacedOnRibbon( "zotero-web-connect" ).IsEnabled
                && !PlacedOnRibbon( "zotero-web-refresh" ).IsEnabled && !PlacedOnRibbon( "zotero-web-disconnect" ).IsEnabled,
                "The References ribbon does not show the disconnected state" );
            Assert.True( studio.CommandUnavailable( "zotero-web-refresh" ) == ZoteroUiText.ZoteroWebConnectFirst && studio.CommandUnavailable( "zotero-web-disconnect" ) == ZoteroUiText.ZoteroWebConnectFirst
                && studio.CommandUnavailable( "citation-library" ) == ZoteroUiText.ZoteroConnectFirst,
                "Refresh, Disconnect or the library are offered without a key" );

            // The dialog masks the key, offers no option to remember it on a device without a store, says the key lasts for this
            // session only, and refuses a malformed key without sending it.
            var ( command, dialog ) = OpenZoteroWebConnection( studio );
            var key = Find<TextBox>( dialog, "ZoteroWebKey" );
            var connect = Find<Button>( dialog, "ZoteroWebConnect" );
            var status = Find<TextBlock>( dialog, "ZoteroWebStatus" );
            Assert.True( key.PasswordChar != '\0' && connect is { IsEnabled: false, IsDefault: true } && Find<TextBlock>( dialog, "ZoteroWebStorage" ).Text == ZoteroUiText.ZoteroWebSessionOnlyNote
                   && dialog.FindControl<CheckBox>( "ZoteroWebRemember" ) is null
                   && AutomationProperties.GetName( key ) == ZoteroUiText.ZoteroWebKeyLabel && ShellActions( dialog ).Buttons.Last() == connect && ShellActions( dialog ).Buttons.First().IsCancel,
                "The key field, its storage note or the dialog's keyboard actions are wrong" );
            key.Text = "not a key!";
            Dispatcher.UIThread.RunJobs();
            Assert.True( !connect.IsEnabled && status.Text == ZoteroUiText.ZoteroWebKeyMalformedHint && ScriptedZoteroWeb.Requests.Count == 0, "A malformed key can be sent" );

            // A key the API refuses is reported in the open dialog and is neither stored nor used.
            EnterZoteroWebKey( dialog, "Wrong000000000000000000A" );
            Assert.True( dialog.IsVisible && status.Text == ZoteroUiText.DescribeWebStatus( ReferenceProviderStatus.Unauthorized ) && web.Status is null && StoredKey() is null,
                "A refused key closed the dialog, was stored or connected: " + status.Text );
            SaveCapture( dialog, "zotero-web-connection.png" );

            // #659 and #385. An edited key has no answer yet. Only Connect may contact the provider.
            var beforeEdit = ScriptedZoteroWeb.Requests.Count;
            key.Text = ScriptedZoteroWeb.ValidKey;
            Dispatcher.UIThread.RunJobs();
            Assert.True( connect.IsEnabled && string.IsNullOrEmpty( status.Text ) );
            Assert.True( ScriptedZoteroWeb.Requests.Count == beforeEdit && StoredKey() is null );

            // An accepted key connects for the session without asking the store; the status line and the ribbon name the account, never the key.
            EnterZoteroWebKey( dialog, ScriptedZoteroWeb.ValidKey );
            Pump( command );
            Status();
            var connected = ZoteroUiText.DescribeWebStatus( ReferenceProviderStatus.Connected, "reader" );
            Assert.True( studio.GlobalStatus.Text == connected && web is { Status: ReferenceProviderStatus.Connected, HasKey: true, KeyRemembered: false }
                && StoredKey() is null && ScriptedZoteroWeb.Credentials.Requests == 0,
                "An accepted key was not connected for the session only: " + studio.GlobalStatus.Text );
            Assert.True( AutomationProperties.GetHelpText( PlacedOnRibbon( "zotero-web-connect" ) ) == connected && !PlacedOnRibbon( "zotero-web-connect" ).IsEnabled && PlacedOnRibbon( "zotero-web-refresh" ).IsEnabled && PlacedOnRibbon( "zotero-web-disconnect" ).IsEnabled
                && studio.CommandUnavailable( "zotero-web-connect" ) == connected && studio.CommandUnavailable( "citation-library" ) is null,
                "The ribbon does not show the connected state" );
            Assert.True( ScriptedZoteroWeb.Requests.All( request => request.Method == HttpMethod.Get && request.Address.Host == "api.zotero.org" && !request.Address.AbsoluteUri.Contains( ScriptedZoteroWeb.ValidKey, StringComparison.Ordinal ) ),
                "A request was not a GET to the API with the key in its header only" );

            // With Zotero Desktop also connected, the library offers both sources by name, desktop first, and only the authorized group.
            SetZoteroConnected( studio, true );
            var ( browse, library ) = OpenZoteroLibrary( studio );
            var scope = Find<ComboBox>( library, "ZoteroLibraryScope" );
            string Named( string name, string source ) => UiText.Format( ZoteroUiText.ZoteroLibrarySourceName, name, source );
            var own = ZoteroErrors.ReferenceProviderOwnLibrary;
            Assert.True( scope.Items.Select( item => item!.ToString() ).SequenceEqual( [ Named( own, ZoteroUiText.ZoteroDesktopSource ), Named( own, ZoteroUiText.ZoteroWebSource ), Named( "Seminar", ZoteroUiText.ZoteroWebSource ) ] ),
                "The library does not name both sources and the authorized group only: " + string.Join( ", ", scope.Items ) );
            scope.SelectedIndex = 1;
            Dispatcher.UIThread.RunJobs();
            WaitForUi( () => ViewOf<ZoteroLibraryDialog>( library ).Loading.IsCompleted );
            var records = Find<ListBox>( library, "ZoteroLibraryRecords" );
            Assert.True( records.ItemCount == 2, "The web library's records are not listed" );
            records.SelectAll();
            Find<Button>( library, "ZoteroLibraryAdd" ).RaiseEvent( new RoutedEventArgs( Button.ClickEvent ) );
            Pump( browse );
            Assert.True( studio.Session.Project.Citations.Items.Select( item => item.Key ).SequenceEqual( [ new BibliographicKey( "zotero", "user:7001", "WEBREC01" ), new( "zotero", "user:7001", "KANT1781" ) ] ),
                "The web records were not added with their Zotero identity" );

            // The desktop client's record of the same library and key is the record just added; its other edition is not.
            ( browse, library ) = OpenZoteroLibrary( studio );
            Find<TextBox>( library, "ZoteroLibrarySearch" ).Text = "Kritik";
            Dispatcher.UIThread.RunJobs();
            WaitForUi( () => ViewOf<ZoteroLibraryDialog>( library ).Loading.IsCompleted );
            var marked = Find<ListBox>( library, "ZoteroLibraryRecords" ).Items.OfType<ViewChoice<BibliographicItem>>().ToDictionary( row => row.Value.Key.Item, row => row.Caption.EndsWith( UiText.Format( ZoteroUiText.ZoteroRecordInProject, "" ), StringComparison.Ordinal ) );
            Assert.True( marked is { Count: 2 } && marked[ "KANT1781" ] && !marked[ "KANT1787" ], "The same Zotero item read from the desktop is not recognized as the web record, or another edition is" );
            library.Close();
            Pump( browse );
            SetZoteroConnected( studio, false );
            var version = studio.Session.ChangeVersion;
            var citations = studio.Session.Project.Citations;

            // Offline, Refresh says so and the records read earlier stay available in the library.
            ScriptedZoteroWeb.State = ScriptedZoteroWeb.Answer.Offline;
            Execute( studio, "zotero-web-refresh" );
            Status();
            Assert.True( studio.GlobalStatus.Text == ZoteroUiText.DescribeWebStatus( ReferenceProviderStatus.NotRunning ) && web is { Status: ReferenceProviderStatus.NotRunning, HasKey: true },
                "An unreachable API was not reported: " + studio.GlobalStatus.Text );
            ( browse, library ) = OpenZoteroLibrary( studio );
            Assert.True( Find<ListBox>( library, "ZoteroLibraryRecords" ).ItemCount == 2 && Find<TextBlock>( library, "ZoteroLibraryStatus" ).Text == UiText.Format( ZoteroUiText.ZoteroLibraryOffline, 2, 2 ),
                "The records read earlier are not offered offline: " + Find<TextBlock>( library, "ZoteroLibraryStatus" ).Text );
            library.Close();
            Pump( browse );

            // A request to wait longer than the policy is reported, and nothing is sent while the wait lasts.
            ScriptedZoteroWeb.State = ScriptedZoteroWeb.Answer.Throttled;
            Execute( studio, "zotero-web-refresh" );
            Status();
            var sent = ScriptedZoteroWeb.Requests.Count;
            Execute( studio, "zotero-web-refresh" );
            Assert.True( studio.GlobalStatus.Text == ZoteroUiText.DescribeWebStatus( ReferenceProviderStatus.Throttled ) && web.Status == ReferenceProviderStatus.Throttled && ScriptedZoteroWeb.Requests.Count == sent,
                "A throttled API was not reported, or was asked during its wait" );

            // Disconnect removes the key and the state and keeps the project's records.
            Execute( studio, "zotero-web-disconnect" );
            Status();
            Assert.True( studio.GlobalStatus.Text == ZoteroUiText.ZoteroWebDisconnected && web.Status is null && !web.HasKey && studio.CommandUnavailable( "citation-library" ) == ZoteroUiText.ZoteroConnectFirst
                && AutomationProperties.GetHelpText( PlacedOnRibbon( "zotero-web-connect" ) ) == ZoteroUiText.ZoteroWebNotConnected,
                "Disconnect left the key, the state or the library behind" );
            Assert.True( ReferenceEquals( studio.Session.Project.Citations, citations ) && studio.Session.ChangeVersion == version && !studio.Session.HasDrafts, "Refreshing or disconnecting changed the project" );

            // A key revoked after connecting is reported, removed and not offered for Refresh again.
            ConnectZoteroWeb( studio );
            ScriptedZoteroWeb.State = ScriptedZoteroWeb.Answer.Refused;
            Execute( studio, "zotero-web-refresh" );
            Status();
            Assert.True( studio.GlobalStatus.Text == ZoteroUiText.DescribeWebStatus( ReferenceProviderStatus.Unauthorized ) && web.Status == ReferenceProviderStatus.Unauthorized && StoredKey() is null && !web.KeyRemembered
                && studio.CommandUnavailable( "zotero-web-refresh" ) == ZoteroUiText.ZoteroWebStatusRefused && studio.CommandUnavailable( "zotero-web-connect" ) is null && studio.CommandUnavailable( "zotero-web-disconnect" ) is null,
                "A revoked key is not reported, is kept, or Refresh would send it again" );
            Execute( studio, "zotero-web-disconnect" );

            // The key is in no message, setting, saved project or exported book.
            ReopenProject( studio, "zotero-web.bookproof" );
            Assert.True( studio.Session.Project.Citations.Items.Length == 2 && Preserved( studio.Session.Project.After!, initial ), "The project lost its records or the book changed" );
            Assert.True( statuses.All( text => !text.Contains( ScriptedZoteroWeb.ValidKey, StringComparison.Ordinal ) ) && !AnyFileContains( TempDirectory, ScriptedZoteroWeb.ValidKey ),
                "The key appears in a status message or a written file" );
        }
        finally
        {
            foreach ( var open in studio.OwnedWindows.ToArray() )
            {
                open.Close();
            }

            Dispatcher.UIThread.RunJobs();
            Pump( studio.ZoteroWeb.DisconnectAsync() );
            ScriptedZoteroWeb.State = ScriptedZoteroWeb.Answer.Library;
            ScriptedZotero.State = ReferenceProviderStatus.NotRunning;
            studio.CloseTestSession();
        }

        return;

        void Status() => statuses.Add( studio.GlobalStatus.Text ?? "" );
        string? StoredKey() => ScriptedZoteroWeb.Credentials.Secrets.GetValueOrDefault( ZoteroWebConnection.KeyIdentity );
    }
}
