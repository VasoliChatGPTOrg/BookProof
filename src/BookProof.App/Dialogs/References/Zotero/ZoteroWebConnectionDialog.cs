using Vipl.BookProof.Zotero.Presentation;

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

    private readonly ZoteroWebPrompt _prompt;
    private readonly CancellationTokenSource _closing = new();
    private readonly TextBox _key;
    private readonly TextBlock _status = WrappedText( "" );
    private readonly Button _connectButton;
    private readonly CheckBox? _remember;
    private bool _disposed;

    /// <summary>The check that is running or last ran; the dialog shows its answer, or closes, when it ends.</summary>
    internal Task Connecting { get; private set; } = Task.CompletedTask;

    /// <param name="storage">Whether the device can remember the key, and if not, why.</param>
    /// <param name="rememberedBefore">Whether the reader chose to remember the key before, which the option starts from.</param>
    /// <param name="connect">Checks a key with the API and, when it is accepted, connects and keeps it as the reader chose.</param>
    internal ZoteroWebConnectionDialog( CredentialStoreAvailability storage, bool rememberedBefore, Func<string, bool, CancellationToken, Task<ReferenceProviderStatus>> connect )
    {
        _prompt = new( storage, connect );
        Title = UiText.ZoteroWebConnectionTitle;
        Classes.Add( StudioClasses.PresentationDialog );
        SizeToContent = SizeToContent.Height;
        _key = TextField( "ZoteroWebKey", "", ZoteroUiText.ZoteroWebKeyLabel );
        _key.PasswordChar = KeyMask;
        _key.TextChanged += ( _, _ ) => Edited();
        Register( "ZoteroWebStatus", _status, UiText.ZoteroWebConnectionTitle );
        _connectButton = Register( "ZoteroWebConnect", new Button
        {
            Content = ZoteroUiText.ZoteroConnect,
            IsDefault = true,
            Classes = { StudioClasses.Primary }
        }, ZoteroUiText.ZoteroConnect );
        _connectButton.Click += ( _, _ ) => Connecting = ConnectAsync();
        Control[] storageChoice = [ Register( "ZoteroWebStorage", WrappedText( _prompt.StorageNote ) ) ];
        if ( _prompt.CanRemember )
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

    private void Edited()
    {
        if ( _disposed )
            return;
        _prompt.Edit( _key.Text );
        Update();
    }

    private async Task ConnectAsync()
    {
        if ( _disposed || _prompt.Checking )
            return;
        var pending = _prompt.ConnectAsync( _key.Text, _remember?.IsChecked == true, _closing.Token );
        Update();
        var connected = await pending;
        if ( _disposed )
            return;
        if ( connected )
        {
            Close( true );
            return;
        }

        Update();
    }

    private void Update()
    {
        _status.Text = _prompt.Message;
        _connectButton.IsEnabled = _prompt.CanConnect;
        _key.IsEnabled = !_prompt.Checking;
        if ( _remember is not null )
        {
            _remember.IsEnabled = !_prompt.Checking;
        }
    }
}
