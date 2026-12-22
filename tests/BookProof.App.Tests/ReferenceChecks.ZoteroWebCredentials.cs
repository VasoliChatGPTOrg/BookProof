using Avalonia.Automation;
using Vipl.BookProof.Ribbon.Rendering;

namespace Vipl.BookProof.App.Tests;

public sealed partial class ReferenceChecks
{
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

    // Issue #603 ("Remember the key on this device" option, disconnect removes the stored key, truthful messages): where a
    // store is available the connect dialog offers the option, unchecked until the reader chose it once, and the status
    // line says where the key is kept or that the store refused; where none answers, the dialog says why the key will not
    // be remembered. This keeps the opt-in explicit and every storage outcome visible.
    [ AvaloniaFact( DisplayName = "The Zotero web API connection offers to remember the key only where a credential store is available, reports where the key is kept and removes it on disconnect" ) ]
    public void ZoteroWebRememberOption()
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
            Assert.True( Find<TextBlock>( dialog, "ZoteroWebStorage" ).Text == ZoteroUiText.ZoteroWebNoSecretServiceNote && dialog.FindControl<CheckBox>( "ZoteroWebRemember" ) is null,
                "A device without a Secret Service offers to remember the key or does not say why it cannot" );
            dialog.Close();
            Pump( command );

            // With a store the option is offered, unchecked, with its note; remembering it is reported on the status line.
            store.Availability = CredentialStoreAvailability.Available;
            ( command, dialog ) = OpenZoteroWebConnection( studio );
            var remember = Find<CheckBox>( dialog, "ZoteroWebRemember" );
            Assert.True( remember.IsChecked == false && AutomationProperties.GetName( remember ) == ZoteroUiText.ZoteroWebRememberKey && Find<TextBlock>( dialog, "ZoteroWebStorage" ).Text == ZoteroUiText.ZoteroWebStoredNote,
                "The option to remember the key is missing, checked by default or unexplained" );
            remember.IsChecked = true;
            EnterZoteroWebKey( dialog, ScriptedZoteroWeb.ValidKey );
            Pump( command );
            var connected = ZoteroUiText.DescribeWebStatus( ReferenceProviderStatus.Connected, "reader" );
            Assert.True( studio.GlobalStatus.Text == UiText.Format( ControlsText.TwoPartDetail, connected, ZoteroUiText.ZoteroWebKeyKeptOnDevice ) && StoredKey() == ScriptedZoteroWeb.ValidKey && web.KeyRemembered,
                "Remembering the key was not done or not reported: " + studio.GlobalStatus.Text );

            // While the API cannot be reached a replacement key may be entered; the option starts from the reader's choice, and a
            // store that refuses to keep the replacement is reported, and the key lasts for the session.
            ScriptedZoteroWeb.State = ScriptedZoteroWeb.Answer.Offline;
            Execute( studio, "zotero-web-refresh" );
            ScriptedZoteroWeb.State = ScriptedZoteroWeb.Answer.Library;
            store.RefuseWrites = true;
            ( command, dialog ) = OpenZoteroWebConnection( studio );
            Assert.True( Find<CheckBox>( dialog, "ZoteroWebRemember" ).IsChecked, "The option does not start from the reader's earlier choice" );
            EnterZoteroWebKey( dialog, ScriptedZoteroWeb.ReplacementKey );
            Pump( command );
            Assert.True( studio.GlobalStatus.Text == UiText.Format( ControlsText.TwoPartDetail, connected, ZoteroUiText.ZoteroWebKeyStoreRefused ) && web is { KeyRemembered: false, Status: ReferenceProviderStatus.Connected },
                "A refused store was not reported: " + studio.GlobalStatus.Text );
            store.RefuseWrites = false;

            // Disconnect removes a remembered key; a store that refuses is named so the reader can remove the entry there.
            Execute( studio, "zotero-web-disconnect" );
            ConnectZoteroWebRemembering( studio );
            store.RefuseDeletes = true;
            Execute( studio, "zotero-web-disconnect" );
            Assert.True( studio.GlobalStatus.Text == UiText.Format( ZoteroUiText.ZoteroWebKeyNotRemoved, ZoteroWebConnection.KeyIdentity.QualifiedName ) && !web.HasKey,
                "A refused removal was not reported: " + studio.GlobalStatus.Text );
            store.RefuseDeletes = false;
            store.Secrets.Clear();
            ConnectZoteroWebRemembering( studio );
            Execute( studio, "zotero-web-disconnect" );
            var connect = ZoteroWebConnectCommand( studio );
            Assert.True( studio.GlobalStatus.Text == ZoteroUiText.ZoteroWebDisconnected && StoredKey() is null && !web.KeyRemembered && AutomationProperties.GetHelpText( connect ) == ZoteroUiText.ZoteroWebNotConnected,
                "Disconnect left the remembered key: " + studio.GlobalStatus.Text );
            Assert.True( !AnyFileContains( TempDirectory, ScriptedZoteroWeb.ValidKey ) && !AnyFileContains( TempDirectory, ScriptedZoteroWeb.ReplacementKey ), "A key was written to a file" );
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
    }

    // Issue #603 (restart reconnects only after an explicit opt-in and never contacts the network at startup): a workspace
    // started after the reader remembered a key says on the ribbon that a key is remembered, reads neither the store nor
    // the API until the reader refreshes, and then connects with it. This keeps startup offline and the reconnection visible.
    [ AvaloniaFact( DisplayName = "A restarted workspace names a remembered Zotero web API key on the ribbon and reads or sends it only when the reader refreshes" ) ]
    public void ZoteroWebRestartWithRememberedKey()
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
            Assert.True( AutomationProperties.GetHelpText( connect ) == ZoteroUiText.ZoteroWebKeyRemembered && studio.CommandUnavailable( "zotero-web-refresh" ) is null
                   && studio.ZoteroWeb.Status is null && store.Requests == 0 && ScriptedZoteroWeb.Requests.Count == sent,
                "The restarted workspace does not name the remembered key, or read or sent it at startup" );
            Execute( studio, "zotero-web-refresh" );
            Assert.True( studio.ZoteroWeb.Status == ReferenceProviderStatus.Connected && store.Requests == 1 && ScriptedZoteroWeb.Requests.Skip( sent ).All( request => request.Key == ScriptedZoteroWeb.ValidKey )
                   && studio.GlobalStatus.Text == ZoteroUiText.DescribeWebStatus( ReferenceProviderStatus.Connected, "reader" ),
                "Refresh did not connect with the remembered key: " + studio.GlobalStatus.Text );
        }
        finally
        {
            Pump( studio.ZoteroWeb.DisconnectAsync() );
            studio.CloseTestSession();
        }
    }
}
