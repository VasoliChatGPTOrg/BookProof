using Vipl.BookProof.Shell;

namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private string? AssistantUnavailable( string id )
    {
        if ( WorkspaceSession?.Assistant is not { Available: true } access )
            return ControlsText.NoBookSelected;
        if ( id != AssistantCommands.Connect )
            return null;
#if SINGLE_VIEW
        return ShellText.AssistantNotAvailable;
#else
        return access.Hidden && !access.Listening ? ShellText.AssistantHideBook : null;
#endif
    }

    private async Task RunAssistantAsync( string id )
    {
        if ( WorkspaceSession?.Assistant is not { Available: true } access )
            return;
        if ( id != AssistantCommands.Connect )
        {
            await access.EditPrivacyAsync( () => DialogViewWindow.ShowAsync<AssistantPrivacySettings?>( this, new AssistantPrivacyDialog( access, id == AssistantCommands.Activity ) ) );
            if ( !_closed && WorkspaceSession?.Assistant == access )
            {
                UpdateCommandAvailability( [ AssistantCommands.Connect ], _ => access.Listening ? ShellText.AssistantDisconnect : ShellText.AssistantConnect );
            }
            return;
        }
#if !SINGLE_VIEW
        if ( access.Listening )
        {
            access.Disconnect();
        }
        else
        {
            // A listener lasts until disconnect. It must not keep ordinary commands waiting for window idle.
            var decision = DialogViewWindow.ShowAsync<bool>( this, new AssistantConsentDialog() );
            AssistantEvents.Start( () => ListenForAssistantAsync( access, decision ) );
            await decision;
        }
#endif
    }

#if !SINGLE_VIEW
    private EventWork AssistantEvents => field ??= new( ReportEventFailure );

    private async Task ListenForAssistantAsync( AssistantAccess access, Task<bool> decision )
    {
        try
        {
            await access.ListenAsync(
                () => decision,
                ServeAsync,
                request => !_closed && IsVisible && IsEnabled && WorkspaceSession?.Assistant == access
                    ? DialogViewWindow.ShowAsync<bool>( this, new AssistantConsentDialog( request ) )
                    : Task.FromResult( false ) );
            if ( !_closed && WorkspaceSession?.Assistant == access && !access.Listening )
            {
                GlobalStatus.Text = access.ConnectionStatus;
            }
        }
        catch ( Exception error ) when ( error is IOException or UnauthorizedAccessException or PlatformNotSupportedException )
        {
            if ( !_closed && WorkspaceSession?.Assistant == access )
            {
                _status.ShowFailure( ShellText.AssistantConnectionFailed );
            }
        }
        finally
        {
            if ( !_closed && WorkspaceSession?.Assistant == access && !access.Listening )
            {
                ShowCommandToggle( AssistantCommands.Connect, false, ShellText.AssistantConnect );
            }
        }
        return;

        Task ServeAsync( Func<string, AssistantRead, CancellationToken, Task<string?>> read, CancellationToken token )
        {
            GlobalStatus.Text = access.ConnectionStatus;
            ShowCommandToggle( AssistantCommands.Connect, true, ShellText.AssistantDisconnect );
            return AssistantMcpTransport.ServeAsync( read, token );
        }
    }
#endif
}
