using Avalonia.Automation;
using Vipl.BookProof.App.Dialogs.References;
using Vipl.BookProof.App.Shell.Ribbon;

namespace Vipl.BookProof.App.Tests;

internal sealed partial class GuiSuite
{
    /// <summary>
    /// A device's credential store and preference file that outlive one connection, so a new connection over them is what
    /// the application composes after a restart. The fake store and keys never reach a real keychain or the network.
    /// </summary>
    private sealed class RememberedZoteroWeb( string directory ) : IDisposable
    {
        private readonly List<ZoteroWebConnection> _connections = [];

        internal ScriptedCredentialStore Store { get; } = new()
        {
            Availability = CredentialStoreAvailability.Available
        };

        internal string Directory { get; } = directory;

        internal string? StoredKey => Store.Secrets.GetValueOrDefault( ZoteroWebConnection.KeyIdentity );

        /// <summary>Composes the connection as the application does at startup, which asks neither the store nor the API.</summary>
        internal ZoteroWebConnection Start()
        {
            var connection = ZoteroModule.Web( Store, Path.Combine( Directory, ZoteroPreferenceJson.WebSettingsFile ), () => new( new ScriptedZoteroWeb() ) );
            _connections.Add( connection );
            return connection;
        }

        public void Dispose()
        {
            foreach ( var connection in _connections )
            {
                connection.Dispose();
            }
        }
    }

    // #659 and #603: neither a damaged choice nor an unknown numeric value is consent to reconnect.
    private void ZoteroPreferenceFallback() => Test( "Unknown and damaged Zotero preferences stay offline without reading credentials",
        () =>
    {
        var desktopPath = Path.Combine( TempDirectory, "zotero.json" );
        var webPath = Path.Combine( TempDirectory, "zotero-web.json" );
        foreach ( var stored in new[] { "2", "{", "null" } )
        {
            File.WriteAllText( desktopPath, stored );
            File.WriteAllText( webPath, stored );
            using var desktop = ZoteroModule.Desktop( desktopPath );
            using var device = new RememberedZoteroWeb( TempDirectory );
            var web = device.Start();
            Check( !desktop.Connected && !web.HasKey && device.Store.Requests == 0 );
            Check( File.ReadAllText( desktopPath ) == stored && File.ReadAllText( webPath ) == stored );
        }
    } );

    /// <summary>Connects the scripted web API with its valid key through the dialog, with "Remember the key on this device" ticked.</summary>
    private static void ConnectZoteroWebRemembering( StudioWindow studio )
    {
        var ( command, dialog ) = OpenZoteroWebConnection( studio );
        Find<CheckBox>( dialog, "ZoteroWebRemember" ).IsChecked = true;
        EnterZoteroWebKey( dialog, ScriptedZoteroWeb.ValidKey );
        Pump( command );
    }

    /// <summary>The Web API connect command placed on the References ribbon, whose help text names the connection's state.</summary>
    private static Control ZoteroWebConnectCommand( StudioWindow studio )
    {
        var references = ( RibbonStrip ) SelectRibbonPage( studio, StudioRibbonTab.References ).Content!;
        return studio.Commands[ "zotero-web-connect" ].Single( control => control.GetVisualAncestors().Contains( references ) );
    }

    // Issue #603 (storage, replacing the key, disconnect and removal, restart, isolation of identities, offline work): a key
    // is kept in the platform store only when the reader asks to remember it, replaced by a newly accepted key, removed on
    // disconnect or when the API refuses it, and after a restart used first when the reader refreshes, never at startup;
    // other providers' and accounts' secrets are never read or removed, and an unreachable API keeps the remembered key.
    // This protects the reader from a key that lingers, leaks across identities or contacts Zotero without being asked.
    private void ZoteroWebRememberedKeyLifecycle() => Test( "The Zotero web API key is remembered only on request, replaced, removed on disconnect or refusal, isolated from other identities, kept offline and used after a restart only when the reader refreshes",
        () =>
    {
        ScriptedZoteroWeb.State = ScriptedZoteroWeb.Answer.Library;
        using var device = new RememberedZoteroWeb( TempDirectory );
        var store = device.Store;
        var otherAccount = new CredentialIdentity( ZoteroWebConnection.KeyIdentity.Service, "other-account" );
        var otherProvider = new CredentialIdentity( "other-provider", ZoteroWebConnection.KeyIdentity.Account );
        store.Secrets[ otherAccount ] = "OtherAccountSecret000001";
        store.Secrets[ otherProvider ] = "OtherProviderSecret00001";

        // A session-only key never touches the store, and a restart has nothing to reconnect with.
        var first = device.Start();
        Check( Completed( first.ConnectAsync( ScriptedZoteroWeb.ValidKey, false, CancellationToken.None ) ) == ReferenceProviderStatus.Connected
               && first.KeyKept == ZoteroWebKeyKept.ForSession && !first.KeyRemembered && store.Requests == 0 && device.StoredKey is null,
            "A key the reader did not ask to remember reached the store" );
        var restarted = device.Start();
        Check( !restarted.HasKey && Completed( restarted.RefreshAsync( CancellationToken.None ) ) is null && store.Requests == 0, "A restart reconnected without a remembered key" );

        // Remembering keeps the key under its own identity only; the preference file records the choice, not the key.
        Check( Completed( restarted.ConnectAsync( ScriptedZoteroWeb.ValidKey, true, CancellationToken.None ) ) == ReferenceProviderStatus.Connected
               && restarted.KeyKept == ZoteroWebKeyKept.OnDevice && restarted.KeyRemembered && device.StoredKey == ScriptedZoteroWeb.ValidKey,
            "A key the reader asked to remember was not kept" );
        Check( !AnyFileContains( device.Directory, ScriptedZoteroWeb.ValidKey ), "The remembered key was written to a file" );

        // After a restart nothing is read or sent until the reader refreshes; then the remembered key connects.
        var sent = ScriptedZoteroWeb.Requests.Count;
        var asked = store.Requests;
        var later = device.Start();
        Check( later.HasKey && later.KeyRemembered && later.Status is null && later.Reader is null && ScriptedZoteroWeb.Requests.Count == sent && store.Requests == asked,
            "Startup read the store or contacted the API" );
        Check( Completed( later.RefreshAsync( CancellationToken.None ) ) == ReferenceProviderStatus.Connected && later.Reader is not null && later.AccountName == "reader"
               && ScriptedZoteroWeb.Requests.Skip( sent ).All( request => request.Key == ScriptedZoteroWeb.ValidKey ),
            "Refresh did not reconnect with the remembered key" );

        // A newly accepted key replaces the remembered one; a refused replacement changes nothing.
        Check( Completed( later.ConnectAsync( ScriptedZoteroWeb.ReplacementKey, true, CancellationToken.None ) ) == ReferenceProviderStatus.Connected
               && device.StoredKey == ScriptedZoteroWeb.ReplacementKey, "The remembered key was not replaced" );
        Check( Completed( later.ConnectAsync( "Wrong000000000000000000A", true, CancellationToken.None ) ) == ReferenceProviderStatus.Unauthorized
               && device.StoredKey == ScriptedZoteroWeb.ReplacementKey && later.Status == ReferenceProviderStatus.Connected,
            "A refused key replaced the remembered one or the connection" );

        // Replacing it with a session-only key removes the remembered one, so a restart does not bring the old key back.
        Completed( later.ConnectAsync( ScriptedZoteroWeb.ValidKey, false, CancellationToken.None ) );
        Check( device.StoredKey is null && !later.KeyRemembered && !device.Start().HasKey, "A session-only replacement left the old key remembered" );

        // Offline, Refresh reports the unreachable API and keeps the remembered key for when it answers again.
        Completed( later.ConnectAsync( ScriptedZoteroWeb.ValidKey, true, CancellationToken.None ) );
        ScriptedZoteroWeb.State = ScriptedZoteroWeb.Answer.Offline;
        var offline = device.Start();
        Check( Completed( offline.RefreshAsync( CancellationToken.None ) ) == ReferenceProviderStatus.NotRunning && offline.KeyRemembered && device.StoredKey == ScriptedZoteroWeb.ValidKey
               && offline.Reader is not null, "An unreachable API removed the remembered key or the reader" );
        ScriptedZoteroWeb.State = ScriptedZoteroWeb.Answer.Library;
        Check( Completed( offline.RefreshAsync( CancellationToken.None ) ) == ReferenceProviderStatus.Connected, "The remembered key did not reconnect once the API answered" );

        // Disconnect removes the remembered key and the choice; a restart has nothing to use.
        Check( Completed( offline.DisconnectAsync() ) && device.StoredKey is null && !offline.KeyRemembered && !offline.HasKey && !device.Start().HasKey,
            "Disconnect left the remembered key behind" );

        // A key the API revoked is removed from the store when a refresh after a restart learns it.
        Completed( device.Start().ConnectAsync( ScriptedZoteroWeb.ValidKey, true, CancellationToken.None ) );
        ScriptedZoteroWeb.State = ScriptedZoteroWeb.Answer.Refused;
        var revoked = device.Start();
        Check( Completed( revoked.RefreshAsync( CancellationToken.None ) ) == ReferenceProviderStatus.Unauthorized && device.StoredKey is null && !revoked.KeyRemembered,
            "A revoked key stayed remembered" );
        ScriptedZoteroWeb.State = ScriptedZoteroWeb.Answer.Library;

        // A key removed from the store outside BookProof is reported as missing; another identity's secret is never used instead.
        Completed( device.Start().ConnectAsync( ScriptedZoteroWeb.ValidKey, true, CancellationToken.None ) );
        store.Secrets.Remove( ZoteroWebConnection.KeyIdentity );
        sent = ScriptedZoteroWeb.Requests.Count;
        var removed = device.Start();
        Check( Completed( removed.RefreshAsync( CancellationToken.None ) ) is null && !removed.KeyRemembered && ScriptedZoteroWeb.Requests.Count == sent,
            "A key missing from the store was replaced by another or reported as present" );
        Check( store.Secrets.Count == 2 && store.Secrets[ otherAccount ] == "OtherAccountSecret000001" && store.Secrets[ otherProvider ] == "OtherProviderSecret00001",
            "Another account's or provider's secret was changed or removed" );
    } );

    // #603, #659: if saving the opt-in fails after the keychain accepts a key, remove that key and keep only the live session.
    private void ZoteroWebUnwritablePreference() => Test( "Zotero removes a newly stored key when its preference cannot be saved",
        () =>
    {
        ScriptedZoteroWeb.State = ScriptedZoteroWeb.Answer.Library;
        using var device = new RememberedZoteroWeb( TempDirectory );
        Directory.CreateDirectory( Path.Combine( device.Directory, ZoteroPreferenceJson.WebSettingsFile ) );
        var session = device.Start();
        var status = Completed( session.ConnectAsync( ScriptedZoteroWeb.ValidKey, true, CancellationToken.None ) );
        Check( status == ReferenceProviderStatus.Connected && session.Reader is not null, "An unsaved preference discarded the live session" );
        Check( session.KeyKept == ZoteroWebKeyKept.StoreRefused && !session.KeyRemembered, "An unsaved preference was reported as remembered" );
        Check( device.StoredKey is null && !device.Start().HasKey, "An unsaved preference left a key in protected storage" );
    } );

    // Issue #603 (unavailable or denied store, explicit session-only fallback, no leaks): a device without a store, a store
    // that refuses to keep, give or remove the key, never makes the key land anywhere else; the key lasts for the session,
    // a refused read sends nothing, and a key the store would not remove is never used again. This protects against a
    // silent downgrade to insecure storage and against reconnecting with a key the reader tried to remove.
    private void ZoteroWebUnavailableCredentialStore() => Test( "An unavailable or refusing credential store keeps the Zotero web API key for the session only, sends nothing it could not read and never stores the key elsewhere",
        () =>
    {
        ScriptedZoteroWeb.State = ScriptedZoteroWeb.Answer.Library;
        using var device = new RememberedZoteroWeb( TempDirectory );
        var store = device.Store;

        // Without a store, a request to remember connects for the session and says the store refused.
        store.Availability = CredentialStoreAvailability.SecretServiceMissing;
        var connection = device.Start();
        Check( Completed( connection.StorageAsync( CancellationToken.None ) ) == CredentialStoreAvailability.SecretServiceMissing
               && Completed( connection.ConnectAsync( ScriptedZoteroWeb.ValidKey, true, CancellationToken.None ) ) == ReferenceProviderStatus.Connected
               && connection.KeyKept == ZoteroWebKeyKept.StoreRefused && !connection.KeyRemembered && !device.Start().HasKey,
            "A device without a store remembered the key or refused the connection" );

        // The platform store of a head without one keeps nothing and refuses to write.
        var none = new UnavailableCredentialStore( CredentialStoreAvailability.NoPlatformStore );
        var platformless = ZoteroModule.Web( none, Path.Combine( device.Directory, "platformless.json" ), () => new( new ScriptedZoteroWeb() ) );
        using ( platformless )
        {
            Check( Completed( platformless.ConnectAsync( ScriptedZoteroWeb.ValidKey, true, CancellationToken.None ) ) == ReferenceProviderStatus.Connected
                   && platformless.KeyKept == ZoteroWebKeyKept.StoreRefused && !platformless.KeyRemembered,
                "The store of a head without protected storage kept the key" );
        }

        // A store that refuses to keep the key leaves it for the session only.
        store.Availability = CredentialStoreAvailability.Available;
        store.RefuseWrites = true;
        Check( Completed( device.Start().ConnectAsync( ScriptedZoteroWeb.ValidKey, true, CancellationToken.None ) ) == ReferenceProviderStatus.Connected
               && device.StoredKey is null && !device.Start().HasKey,
            "A refused write was reported as remembered" );
        store.RefuseWrites = false;

        // A store that refuses to give the remembered key after a restart is reported, and nothing is sent to the API.
        Completed( device.Start().ConnectAsync( ScriptedZoteroWeb.ValidKey, true, CancellationToken.None ) );
        store.RefuseReads = true;
        var sent = ScriptedZoteroWeb.Requests.Count;
        var locked = device.Start();
        var refresh = locked.RefreshAsync( CancellationToken.None );
        Pump( refresh.ContinueWith( _ =>
        {
        }, TaskScheduler.Default ) );
        Check( refresh.Exception?.InnerException is CredentialStoreException && locked.Status is null && locked.KeyRemembered && ScriptedZoteroWeb.Requests.Count == sent,
            "A refused read was not reported, sent something or forgot the choice" );
        store.RefuseReads = false;

        // A store that refuses to remove the key is reported, and the key is never used again.
        store.RefuseDeletes = true;
        var kept = device.Start();
        Check( !Completed( kept.DisconnectAsync() ) && device.StoredKey == ScriptedZoteroWeb.ValidKey && !kept.KeyRemembered && !device.Start().HasKey,
            "A refused removal was reported as done or the key stays in use" );
        store.RefuseDeletes = false;
        Check( !AnyFileContains( device.Directory, ScriptedZoteroWeb.ValidKey ), "The key was written to a file" );
    } );

    // Issue #603 ("Remember the key on this device" option, disconnect removes the stored key, truthful messages): where a
    // store is available the connect dialog offers the option, unchecked until the reader chose it once, and the status
    // line says where the key is kept or that the store refused; where none answers, the dialog says why the key will not
    // be remembered. This keeps the opt-in explicit and every storage outcome visible.
    private void ZoteroWebRememberOption() => Test( "The Zotero web API connection offers to remember the key only where a credential store is available, reports where the key is kept and removes it on disconnect",
        () =>
    {
        ScriptedZotero.State = ReferenceProviderStatus.NotRunning;
        ScriptedZoteroWeb.State = ScriptedZoteroWeb.Answer.Library;
        var studio = OpenRevision( Sample( "revision.epub" ) );
        try
        {
            var store = ScriptedZoteroWeb.Credentials;
            var web = studio.ZoteroWeb;

            // Without a Secret Service the dialog offers no option and names the reason.
            store.Availability = CredentialStoreAvailability.SecretServiceMissing;
            var ( command, dialog ) = OpenZoteroWebConnection( studio );
            Check( Find<TextBlock>( dialog, "ZoteroWebStorage" ).Text == ZoteroUiText.ZoteroWebNoSecretServiceNote && dialog.FindControl<CheckBox>( "ZoteroWebRemember" ) is null,
                "A device without a Secret Service offers to remember the key or does not say why it cannot" );
            dialog.Close();
            Pump( command );

            // With a store the option is offered, unchecked, with its note; remembering it is reported on the status line.
            store.Availability = CredentialStoreAvailability.Available;
            ( command, dialog ) = OpenZoteroWebConnection( studio );
            var remember = Find<CheckBox>( dialog, "ZoteroWebRemember" );
            Check( remember.IsChecked == false && AutomationProperties.GetName( remember ) == ZoteroUiText.ZoteroWebRememberKey && Find<TextBlock>( dialog, "ZoteroWebStorage" ).Text == ZoteroUiText.ZoteroWebStoredNote,
                "The option to remember the key is missing, checked by default or unexplained" );
            remember.IsChecked = true;
            EnterZoteroWebKey( dialog, ScriptedZoteroWeb.ValidKey );
            Pump( command );
            var connected = ZoteroUiText.DescribeWebStatus( ReferenceProviderStatus.Connected, "reader" );
            Check( studio.GlobalStatus.Text == UiText.Format( UiText.TwoPartDetail, connected, ZoteroUiText.ZoteroWebKeyKeptOnDevice ) && StoredKey() == ScriptedZoteroWeb.ValidKey && web.KeyRemembered,
                "Remembering the key was not done or not reported: " + studio.GlobalStatus.Text );

            // While the API cannot be reached a replacement key may be entered; the option starts from the reader's choice, and a
            // store that refuses to keep the replacement is reported, and the key lasts for the session.
            ScriptedZoteroWeb.State = ScriptedZoteroWeb.Answer.Offline;
            Execute( studio, "zotero-web-refresh" );
            ScriptedZoteroWeb.State = ScriptedZoteroWeb.Answer.Library;
            store.RefuseWrites = true;
            ( command, dialog ) = OpenZoteroWebConnection( studio );
            Check( Find<CheckBox>( dialog, "ZoteroWebRemember" ).IsChecked == true, "The option does not start from the reader's earlier choice" );
            EnterZoteroWebKey( dialog, ScriptedZoteroWeb.ReplacementKey );
            Pump( command );
            Check( studio.GlobalStatus.Text == UiText.Format( UiText.TwoPartDetail, connected, ZoteroUiText.ZoteroWebKeyStoreRefused ) && !web.KeyRemembered && web.Status == ReferenceProviderStatus.Connected,
                "A refused store was not reported: " + studio.GlobalStatus.Text );
            store.RefuseWrites = false;

            // Disconnect removes a remembered key; a store that refuses is named so the reader can remove the entry there.
            Execute( studio, "zotero-web-disconnect" );
            ConnectZoteroWebRemembering( studio );
            store.RefuseDeletes = true;
            Execute( studio, "zotero-web-disconnect" );
            Check( studio.GlobalStatus.Text == UiText.Format( ZoteroUiText.ZoteroWebKeyNotRemoved, ZoteroWebConnection.KeyIdentity.QualifiedName ) && !web.HasKey,
                "A refused removal was not reported: " + studio.GlobalStatus.Text );
            store.RefuseDeletes = false;
            store.Secrets.Clear();
            ConnectZoteroWebRemembering( studio );
            Execute( studio, "zotero-web-disconnect" );
            var connect = ZoteroWebConnectCommand( studio );
            Check( studio.GlobalStatus.Text == ZoteroUiText.ZoteroWebDisconnected && StoredKey() is null && !web.KeyRemembered && AutomationProperties.GetHelpText( connect ) == ZoteroUiText.ZoteroWebNotConnected,
                "Disconnect left the remembered key: " + studio.GlobalStatus.Text );
            Check( !AnyFileContains( TempDirectory, ScriptedZoteroWeb.ValidKey ) && !AnyFileContains( TempDirectory, ScriptedZoteroWeb.ReplacementKey ), "A key was written to a file" );
        }
        finally
        {
            foreach ( var open in studio.OwnedWindows.ToArray() )
            {
                open.Close();
            }

            Dispatcher.UIThread.RunJobs();
            ScriptedZoteroWeb.Credentials.RefuseDeletes = false;
            Pump( studio.ZoteroWeb.DisconnectAsync() );
            studio.CloseTestSession();
        }

        return;

        string? StoredKey() => ScriptedZoteroWeb.Credentials.Secrets.GetValueOrDefault( ZoteroWebConnection.KeyIdentity );
    } );

    // Issue #603 (restart reconnects only after an explicit opt-in and never contacts the network at startup): a workspace
    // started after the reader remembered a key says on the ribbon that a key is remembered, reads neither the store nor
    // the API until the reader refreshes, and then connects with it. This keeps startup offline and the reconnection visible.
    private void ZoteroWebRestartWithRememberedKey() => Test( "A restarted workspace names a remembered Zotero web API key on the ribbon and reads or sends it only when the reader refreshes",
        () =>
    {
        ScriptedZotero.State = ReferenceProviderStatus.NotRunning;
        ScriptedZoteroWeb.State = ScriptedZoteroWeb.Answer.Library;
        var before = OpenRevision( Sample( "revision.epub" ) );
        string remembered;
        try
        {
            ScriptedZoteroWeb.Credentials.Availability = CredentialStoreAvailability.Available;
            ConnectZoteroWebRemembering( before );
            remembered = ScriptedZoteroWeb.Credentials.Secrets[ ZoteroWebConnection.KeyIdentity ];
        }
        finally
        {
            before.CloseTestSession();
        }

        // The device's store outlives the workspace: the restarted workspace's store holds the same fake key.
        var sent = ScriptedZoteroWeb.Requests.Count;
        var studio = OpenRevision( Sample( "revision.epub" ) );
        try
        {
            var store = ScriptedZoteroWeb.Credentials;
            store.Availability = CredentialStoreAvailability.Available;
            store.Secrets[ ZoteroWebConnection.KeyIdentity ] = remembered;
            var connect = ZoteroWebConnectCommand( studio );
            Check( AutomationProperties.GetHelpText( connect ) == ZoteroUiText.ZoteroWebKeyRemembered && studio.CommandUnavailable( "zotero-web-refresh" ) is null
                   && studio.ZoteroWeb.Status is null && store.Requests == 0 && ScriptedZoteroWeb.Requests.Count == sent,
                "The restarted workspace does not name the remembered key, or read or sent it at startup" );
            Execute( studio, "zotero-web-refresh" );
            Check( studio.ZoteroWeb.Status == ReferenceProviderStatus.Connected && store.Requests == 1 && ScriptedZoteroWeb.Requests.Skip( sent ).All( request => request.Key == ScriptedZoteroWeb.ValidKey )
                   && studio.GlobalStatus.Text == ZoteroUiText.DescribeWebStatus( ReferenceProviderStatus.Connected, "reader" ),
                "Refresh did not connect with the remembered key: " + studio.GlobalStatus.Text );
        }
        finally
        {
            Pump( studio.ZoteroWeb.DisconnectAsync() );
            studio.CloseTestSession();
        }
    } );
}
