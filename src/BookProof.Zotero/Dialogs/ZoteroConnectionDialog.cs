using Avalonia.Controls;

namespace Vipl.BookProof.Zotero;

/// <summary>
/// Shows what Zotero Desktop answered and what to do when it cannot be read, and lets the reader connect or
/// disconnect. It closes with true to connect, false to disconnect and null when nothing was chosen.
/// </summary>
public sealed class ZoteroConnectionDialog : DialogView
{
    private readonly Func<CancellationToken, Task<ReferenceProviderState>> _check;
    private readonly TextBlock _status = WrappedText( ZoteroUiText.ZoteroStatusChecking );
    private readonly TextBlock _instructions = WrappedText( "" );
    private readonly Button _connect;
    private readonly Button _again;

    /// <summary>The check that is running or last ran; the dialog shows its answer when it ends.</summary>
    public Task Checking { get; private set; } = Task.CompletedTask;

    public ZoteroConnectionDialog( string title, bool connected, Func<CancellationToken, Task<ReferenceProviderState>> check )
    {
        _check = check;
        Title = title;
        Classes.Add( StudioClasses.PresentationDialog );
        SizeToContent = SizeToContent.Height;
        Forms.Register( "ZoteroStatus", _status, title );
        Forms.Register( "ZoteroInstructions", _instructions );
        _connect = Forms.Register( "ZoteroConnect", Forms.PrimaryButton( ZoteroUiText.ZoteroConnect, () => true ) );
        _connect.IsEnabled = false;
        _again = Forms.ActionButton( "ZoteroCheck", ZoteroUiText.ZoteroCheckAgain, Check );
        var disconnect = Forms.ActionButton( "ZoteroDisconnect", ZoteroUiText.ZoteroDisconnect, () => Close( false ) );
        disconnect.IsVisible = connected;
        Content = ChoiceForm( [ DialogTitle( Title ), _status, _instructions, WrappedText( ZoteroUiText.ZoteroReadOnlyNote ) ], null, _again, disconnect, Forms.CancelButton(), _connect );
        Opened += ( _, _ ) => Check();
    }

    private void Check() => Checking = CheckAsync();

    private async Task CheckAsync()
    {
        _again.IsEnabled = _connect.IsEnabled = false;
        _status.Text = ZoteroUiText.ZoteroStatusChecking;
        _instructions.Text = "";
        ReferenceProviderStatus status;
        try
        {
            status = ( await _check( Closing ) ).Status;
        }
        catch ( OperationCanceledException )
        {
            return;
        }

        ( _status.Text, _instructions.Text ) = ZoteroUiText.DescribeDesktopStatus( status );
        _again.IsEnabled = true;
        _connect.IsEnabled = status == ReferenceProviderStatus.Connected;
    }
}
