using Vipl.BookProof.App.Dialogs.References;

namespace Vipl.BookProof.App.Tests;

internal sealed partial class GuiSuite
{
    /// <summary>Runs Connect Zotero and returns its dialog once the first check has answered.</summary>
    private ( Task Command, ZoteroConnectionDialog Dialog ) OpenZoteroConnection( StudioWindow studio )
    {
        var command = studio.ExecuteAsync( "zotero-connect" );
        WaitForUi( () => command.IsCompleted || studio.OwnedWindows.OfType<ZoteroConnectionDialog>().Any() );
        var dialog = studio.OwnedWindows.OfType<ZoteroConnectionDialog>().Single();
        WaitForUi( () => dialog.Checking.IsCompleted );
        return ( command, dialog );
    }

    /// <summary>Sets what the scripted Zotero is, asks the dialog to check again and waits for the answer.</summary>
    private void RecheckZotero( ZoteroConnectionDialog dialog, ReferenceProviderStatus state )
    {
        ScriptedZotero.State = state;
        Find<Button>( dialog, "ZoteroCheck" ).RaiseEvent( new RoutedEventArgs( Button.ClickEvent ) );
        WaitForUi( () => dialog.Checking.IsCompleted );
    }

    private void ZoteroConnectionWorkflow() => Test( "Connect Zotero shows the client's true state with setup instructions, connects only a readable client and disconnects without touching the project",
        () =>
    {
        ScriptedZotero.State = ReferenceProviderStatus.NotRunning;
        ScriptedZotero.Requests.Clear();
        try
        {
            var studio = OpenRevision( Sample( "revision.epub" ) );
            var citations = studio.Session.Project.Citations;
            var version = studio.Session.ChangeVersion;
            Check( studio.CommandUnavailable( "zotero-connect" ) is null, "Connect Zotero is unavailable: " + studio.CommandUnavailable( "zotero-connect" ) );

            // Every state the client can be in is named with what to do about it, and none of them can be connected.
            var ( command, dialog ) = OpenZoteroConnection( studio );
            var connect = Find<Button>( dialog, "ZoteroConnect" );
            bool Shows( ReferenceProviderStatus state ) => ( Find<TextBlock>( dialog, "ZoteroStatus" ).Text, Find<TextBlock>( dialog, "ZoteroInstructions" ).Text ) == ZoteroConnectionDialog.Describe( state );
            Check( Shows( ReferenceProviderStatus.NotRunning ) && !connect.IsEnabled && !Find<Button>( dialog, "ZoteroDisconnect" ).IsVisible, "An absent client is not reported, or can be connected" );
            foreach ( var state in new[]
            {
                ReferenceProviderStatus.Disabled, ReferenceProviderStatus.Unsupported, ReferenceProviderStatus.InvalidResponse
            } )
            {
                RecheckZotero( dialog, state );
                Check( Shows( state ) && !connect.IsEnabled && Find<TextBlock>( dialog, "ZoteroInstructions" ).Text!.Length > 0, state + " is not reported with instructions, or can be connected" );
            }

            Check( ShellActions( dialog ).Buttons.Where( button => button.IsVisible ).Select( button => button.Name ).SequenceEqual( [ "ZoteroCheck", null, "ZoteroConnect" ] ), "The dialog's actions are not in the shell's row" );
            SaveCapture( dialog, "zotero-connection-disabled.png" );

            // A readable client can be connected; the choice is saved and the status line says so.
            RecheckZotero( dialog, ReferenceProviderStatus.Connected );
            Check( Shows( ReferenceProviderStatus.Connected ) && connect.IsEnabled, "A readable client cannot be connected" );
            connect.RaiseEvent( new RoutedEventArgs( Button.ClickEvent ) );
            Pump( command );
            Check( studio.GlobalStatus.Text == UiText.ZoteroConnected, "Connecting was not confirmed: " + studio.GlobalStatus.Text );

            // Closing the dialog keeps the connection; Disconnect ends it and keeps the project as it was.
            ( command, dialog ) = OpenZoteroConnection( studio );
            Check( Find<Button>( dialog, "ZoteroDisconnect" ).IsVisible, "A connected client does not offer Disconnect" );
            dialog.Close();
            Pump( command );
            Check( studio.GlobalStatus.Text == UiText.ZoteroConnected, "Closing the dialog changed the connection" );
            ( command, dialog ) = OpenZoteroConnection( studio );
            Find<Button>( dialog, "ZoteroDisconnect" ).RaiseEvent( new RoutedEventArgs( Button.ClickEvent ) );
            Pump( command );
            ( command, dialog ) = OpenZoteroConnection( studio );
            Check( studio.GlobalStatus.Text == UiText.ZoteroDisconnected && !Find<Button>( dialog, "ZoteroDisconnect" ).IsVisible, "Disconnecting was not saved" );
            dialog.Close();
            Pump( command );

            Check( ReferenceEquals( studio.Session.Project.Citations, citations ) && studio.Session.ChangeVersion == version && !studio.Session.HasDrafts, "Connecting or disconnecting changed the project" );
            Check( ScriptedZotero.Requests.Count > 0 && ScriptedZotero.Requests.All( uri => uri.IsLoopback ), "A request left this computer" );
            studio.CloseTestSession();
        }
        finally
        {
            ScriptedZotero.State = ReferenceProviderStatus.NotRunning;
        }
    } );
}
