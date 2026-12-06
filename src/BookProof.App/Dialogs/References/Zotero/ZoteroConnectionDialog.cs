namespace Vipl.BookProof.App.Dialogs.References;

/// <summary>
/// Shows what Zotero Desktop answered and what to do when it cannot be read, and lets the reader connect or
/// disconnect. It closes with true to connect, false to disconnect and null when nothing was chosen.
/// </summary>
internal sealed class ZoteroConnectionDialog : StudioDialog, IDisposable
{
    private readonly Func<CancellationToken, Task<ReferenceProviderState>> _check;
    private readonly CancellationTokenSource _closing = new();
    private bool _disposed;
    private readonly TextBlock _status = StudioControls.WrappedText( UiText.ZoteroStatusChecking );
    private readonly TextBlock _instructions = StudioControls.WrappedText( "" );
    private readonly Button _connect;
    private readonly Button _again;

    /// <summary>The check that is running or last ran; the dialog shows its answer when it ends.</summary>
    internal Task Checking { get; private set; } = Task.CompletedTask;

    internal ZoteroConnectionDialog( bool connected, Func<CancellationToken, Task<ReferenceProviderState>> check )
    {
        _check = check;
        Title = UiText.ZoteroConnectionTitle;
        Classes.Add( "studio-presentation-dialog" );
        SizeToContent = SizeToContent.Height;
        Register( "ZoteroStatus", _status, UiText.ZoteroConnectionTitle );
        Register( "ZoteroInstructions", _instructions );
        _connect = Register( "ZoteroConnect", PrimaryButton( UiText.ZoteroConnect, () => true ) );
        _connect.IsEnabled = false;
        _again = ActionButton( "ZoteroCheck", UiText.ZoteroCheckAgain, Check );
        var disconnect = ActionButton( "ZoteroDisconnect", UiText.ZoteroDisconnect, () => Close( false ) );
        disconnect.IsVisible = connected;
        Content = ChoiceForm( [ DialogTitle( Title ), _status, _instructions, StudioControls.WrappedText( UiText.ZoteroReadOnlyNote ) ], null, _again, disconnect, CancelButton(), _connect );
        Opened += ( _, _ ) => Check();
    }

    /// <summary>Closing cancels the status check in progress.</summary>
    public void Dispose()
    {
        if ( _disposed )
            return;
        _disposed = true;
        _closing.Cancel();
        _closing.Dispose();
    }

    private void Check() => Checking = CheckAsync();

    private async Task CheckAsync()
    {
        _again.IsEnabled = _connect.IsEnabled = false;
        _status.Text = UiText.ZoteroStatusChecking;
        _instructions.Text = "";
        ReferenceProviderStatus status;
        try
        {
            status = ( await _check( _closing.Token ).ConfigureAwait(false) ).Status;
        }
        catch ( OperationCanceledException )
        {
            return;
        }

        ( _status.Text, _instructions.Text ) = Describe( status );
        _again.IsEnabled = true;
        _connect.IsEnabled = status == ReferenceProviderStatus.Connected;
    }

    /// <summary>What a state means to the reader and what to do about it.</summary>
    internal static ( string Status, string Instructions ) Describe( ReferenceProviderStatus status ) => status switch
    {
        ReferenceProviderStatus.Connected => ( UiText.ZoteroStatusAvailable, "" ),
        ReferenceProviderStatus.NotRunning => ( UiText.ZoteroStatusNotRunning, UiText.ZoteroStartInstructions ),
        ReferenceProviderStatus.Disabled => ( UiText.ZoteroStatusDisabled, UiText.ZoteroEnableInstructions ),
        ReferenceProviderStatus.Unsupported => ( UiText.ZoteroStatusUnsupported, UiText.ZoteroUpdateInstructions ),
        _ => ( UiText.ZoteroStatusInvalid, UiText.ZoteroPortInstructions )
    };
}
