namespace Vipl.BookProof.Zotero.Presentation;

/// <summary>Owns the connection dialog's feedback and storage choice. Only the native field holds the entered key.</summary>
public sealed class ZoteroWebPrompt( CredentialStoreAvailability storage, Func<string, bool, CancellationToken, Task<ReferenceProviderStatus>> connect )
{
    public bool CanRemember => storage == CredentialStoreAvailability.Available;

    public string StorageNote => storage switch
    {
        CredentialStoreAvailability.Available => ZoteroUiText.ZoteroWebStoredNote,
        CredentialStoreAvailability.SecretServiceMissing => ZoteroUiText.ZoteroWebNoSecretServiceNote,
        _ => ZoteroUiText.ZoteroWebSessionOnlyNote
    };

    public bool Checking { get; private set; }
    public bool CanConnect { get; private set; }
    public string Message { get; private set; } = "";

    /// <summary>A provider's refusal applies only to the submitted value. Editing never contacts the provider.</summary>
    public void Edit( string? input )
    {
        if ( !Checking )
        {
            Validate( input?.Trim() ?? "" );
        }
    }

    public async Task<bool> ConnectAsync( string? input, bool remember, CancellationToken ct )
    {
        if ( Checking || ct.IsCancellationRequested )
            return false;
        var key = input?.Trim() ?? "";
        Validate( key );
        if ( !CanConnect )
            return false;

        Checking = true;
        CanConnect = false;
        Message = ZoteroUiText.ZoteroWebChecking;
        try
        {
            var status = await connect( key, CanRemember && remember, ct );
            ct.ThrowIfCancellationRequested();
            var accepted = status == ReferenceProviderStatus.Connected;
            Message = accepted ? "" : ZoteroUiText.DescribeWebStatus( status );
            return accepted;
        }
        catch ( OperationCanceledException )
        {
            Message = "";
            return false;
        }
        finally
        {
            Checking = false;
            CanConnect = true;
        }
    }

    private void Validate( string key )
    {
        CanConnect = ZoteroWebProvider.IsWellFormedKey( key );
        Message = key.Length > 0 && !CanConnect ? ZoteroUiText.ZoteroWebKeyMalformedHint : "";
    }
}
