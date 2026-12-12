namespace Vipl.BookProof.App.Dialogs.References;

/// <summary>
/// Asks for a Zotero web API key and connects only when the reader confirms. The key is checked with the API before
/// the dialog closes; a key the API refuses, an unreachable API or a request to wait is reported in the dialog, which
/// stays open so the key can be corrected. The dialog never shows the key in a message and closes with true only once
/// the API accepted it. Where the device has a credential store it offers to remember the key there, unchecked unless the
/// reader remembered one before; elsewhere it says why the key lasts for the session only.
/// </summary>
internal sealed class ZoteroWebConnectionDialog : StudioDialog, IDisposable
{
    /// <summary>The character that stands for each character of the key, which is never shown.</summary>
    private const char KeyMask = '•';

    private readonly Func<string, bool, CancellationToken, Task<ReferenceProviderStatus>> _connect;
    private readonly CancellationTokenSource _closing = new();
    private readonly TextBox _key;
    private readonly TextBlock _status = WrappedText( "" );
    private readonly Button _connectButton;
    private readonly CheckBox? _remember;
    private bool _checking;
    private bool _disposed;

    /// <summary>The check that is running or last ran; the dialog shows its answer, or closes, when it ends.</summary>
    internal Task Connecting { get; private set; } = Task.CompletedTask;

    /// <param name="storage">Whether the device can remember the key, and if not, why.</param>
    /// <param name="rememberedBefore">Whether the reader chose to remember the key before, which the option starts from.</param>
    /// <param name="connect">Checks a key with the API and, when it is accepted, connects and keeps it as the reader chose.</param>
    internal ZoteroWebConnectionDialog( CredentialStoreAvailability storage, bool rememberedBefore, Func<string, bool, CancellationToken, Task<ReferenceProviderStatus>> connect )
    {
        _connect = connect;
        Title = UiText.ZoteroWebConnectionTitle;
        Classes.Add( StudioClasses.PresentationDialog );
        SizeToContent = SizeToContent.Height;
        _key = TextField( "ZoteroWebKey", "", ZoteroUiText.ZoteroWebKeyLabel );
        _key.PasswordChar = KeyMask;
        _key.TextChanged += ( _, _ ) => Update();
        Register( "ZoteroWebStatus", _status, UiText.ZoteroWebConnectionTitle );
        _connectButton = Register( "ZoteroWebConnect", new Button
        {
            Content = ZoteroUiText.ZoteroConnect,
            IsDefault = true,
            Classes = { StudioClasses.Primary }
        }, ZoteroUiText.ZoteroConnect );
        _connectButton.Click += ( _, _ ) => Connecting = ConnectAsync();
        Control[] storageChoice = [ Register( "ZoteroWebStorage", WrappedText( StorageNote( storage ) ) ) ];
        if ( storage == CredentialStoreAvailability.Available )
        {
            _remember = Register( "ZoteroWebRemember", new CheckBox
            {
                Content = ZoteroUiText.ZoteroWebRememberKey,
                IsChecked = rememberedBefore
            }, ZoteroUiText.ZoteroWebRememberKey );
            storageChoice = [ _remember, .. storageChoice ];
        }

        Content = ChoiceForm(
            [ DialogTitle( Title ), WrappedText( ZoteroUiText.ZoteroWebInstructions ), Labeled( ZoteroUiText.ZoteroWebKeyLabel, _key ), _status, .. storageChoice,
                WrappedText( ZoteroUiText.ZoteroWebPrivacyNote ) ],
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
        ReferenceProviderStatus.Connected => UiText.Format( ZoteroUiText.ZoteroWebStatusConnected, account ?? "" ),
        ReferenceProviderStatus.Unauthorized => ZoteroUiText.ZoteroWebStatusRefused,
        ReferenceProviderStatus.Throttled => ZoteroUiText.ZoteroWebStatusThrottled,
        ReferenceProviderStatus.NotRunning => ZoteroUiText.ZoteroWebStatusUnreachable,
        _ => ZoteroUiText.ZoteroWebStatusInvalid
    };

    /// <summary>What happens to the key on a device that can remember it, or why this one cannot.</summary>
    private static string StorageNote( CredentialStoreAvailability storage ) => storage switch
    {
        CredentialStoreAvailability.Available => ZoteroUiText.ZoteroWebStoredNote,
        CredentialStoreAvailability.SecretServiceMissing => ZoteroUiText.ZoteroWebNoSecretServiceNote,
        _ => ZoteroUiText.ZoteroWebSessionOnlyNote
    };

    private string Key => _key.Text?.Trim() ?? "";

    private bool Remember => _remember?.IsChecked == true;

    private async Task ConnectAsync()
    {
        var key = Key;
        if ( _checking || !ZoteroWebProvider.IsWellFormedKey( key ) )
            return;
        _checking = true;
        Update();
        _status.Text = ZoteroUiText.ZoteroWebChecking;
        ReferenceProviderStatus status;
        try
        {
            status = await _connect( key, Remember, _closing.Token );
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
        if ( _remember is not null )
        {
            _remember.IsEnabled = !_checking;
        }

        if ( _checking )
            return;
        if ( key.Length > 0 && !wellFormed )
        {
            _status.Text = ZoteroUiText.ZoteroWebKeyMalformedHint;
        }
        else if ( _status.Text == ZoteroUiText.ZoteroWebKeyMalformedHint )
        {
            _status.Text = "";
        }
    }
}
