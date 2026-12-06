namespace Vipl.BookProof.App.Dialogs.References;

/// <summary>
/// Asks for a Zotero web API key and connects only when the reader confirms. The key is checked with the API before
/// the dialog closes; a key the API refuses, an unreachable API or a request to wait is reported in the dialog, which
/// stays open so the key can be corrected. The dialog never shows the key in a message and closes with true only once
/// the API accepted it.
/// </summary>
internal sealed class ZoteroWebConnectionDialog : StudioDialog, IDisposable
{
    /// <summary>The character that stands for each character of the key, which is never shown.</summary>
    private const char KeyMask = '•';

    private readonly Func<string, CancellationToken, Task<ReferenceProviderStatus>> _connect;
    private readonly CancellationTokenSource _closing = new();
    private readonly TextBox _key;
    private readonly TextBlock _status = StudioControls.WrappedText( "" );
    private readonly Button _connectButton;
    private bool _checking;
    private bool _disposed;

    /// <summary>The check that is running or last ran; the dialog shows its answer, or closes, when it ends.</summary>
    internal Task Connecting { get; private set; } = Task.CompletedTask;

    internal ZoteroWebConnectionDialog( bool keepsKeyAcrossSessions, Func<string, CancellationToken, Task<ReferenceProviderStatus>> connect )
    {
        _connect = connect;
        Title = UiText.ZoteroWebConnectionTitle;
        Classes.Add( "studio-presentation-dialog" );
        SizeToContent = SizeToContent.Height;
        _key = TextField( "ZoteroWebKey", "", UiText.ZoteroWebKeyLabel );
        _key.PasswordChar = KeyMask;
        _key.TextChanged += ( _, _ ) => Update();
        Register( "ZoteroWebStatus", _status, UiText.ZoteroWebConnectionTitle );
        _connectButton = Register( "ZoteroWebConnect", new Button
        {
            Content = UiText.ZoteroConnect,
            IsDefault = true,
            Classes = { "studio-primary" }
        }, UiText.ZoteroConnect );
        _connectButton.Click += ( _, _ ) => Connecting = ConnectAsync();
        var storage = Register( "ZoteroWebStorage", StudioControls.WrappedText( keepsKeyAcrossSessions ? UiText.ZoteroWebStoredNote : UiText.ZoteroWebSessionOnlyNote ) );
        Content = ChoiceForm(
            [ DialogTitle( Title ), StudioControls.WrappedText( UiText.ZoteroWebInstructions ), StudioControls.Labeled( UiText.ZoteroWebKeyLabel, _key ), _status, storage,
                StudioControls.WrappedText( UiText.ZoteroWebPrivacyNote ) ],
            null,
            CancelButton(),
            _connectButton );
        Opened += ( _, _ ) => _key.Focus();
        Update();
    }

    /// <summary>Closing cancels the check in progress.</summary>
    public void Dispose()
    {
        if ( _disposed )
            return;
        _disposed = true;
        _closing.Cancel();
        _closing.Dispose();
    }

    /// <summary>What a state of the web API means to the reader; <paramref name="account"/> names a connected key's owner.</summary>
    internal static string Describe( ReferenceProviderStatus status, string? account = null ) => status switch
    {
        ReferenceProviderStatus.Connected => UiText.Format( UiText.ZoteroWebStatusConnected, account ?? "" ),
        ReferenceProviderStatus.Unauthorized => UiText.ZoteroWebStatusRefused,
        ReferenceProviderStatus.Throttled => UiText.ZoteroWebStatusThrottled,
        ReferenceProviderStatus.NotRunning => UiText.ZoteroWebStatusUnreachable,
        _ => UiText.ZoteroWebStatusInvalid
    };

    private string Key => _key.Text?.Trim() ?? "";

    private async Task ConnectAsync()
    {
        var key = Key;
        if ( _checking || !ZoteroWebProvider.IsWellFormedKey( key ) )
            return;
        _checking = true;
        Update();
        _status.Text = UiText.ZoteroWebChecking;
        ReferenceProviderStatus status;
        try
        {
            status = await _connect( key, _closing.Token ).ConfigureAwait(false);
        }
        catch ( OperationCanceledException )
        {
            return;
        }
        finally
        {
            _checking = false;
        }

        if ( status == ReferenceProviderStatus.Connected )
        {
            Close( true );
            return;
        }

        _status.Text = Describe( status );
        Update();
    }

    /// <summary>Connect is offered for a key of the right form while no check runs; a malformed key is named as such.</summary>
    private void Update()
    {
        var key = Key;
        var wellFormed = ZoteroWebProvider.IsWellFormedKey( key );
        _connectButton.IsEnabled = wellFormed && !_checking;
        _key.IsEnabled = !_checking;
        if ( !_checking && key.Length > 0 && !wellFormed )
        {
            _status.Text = UiText.ZoteroWebKeyMalformedHint;
        }
        else if ( !_checking && _status.Text == UiText.ZoteroWebKeyMalformedHint )
        {
            _status.Text = "";
        }
    }
}
