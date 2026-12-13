namespace Vipl.BookProof.Zotero.Credentials;

/// <summary>
/// Coordinates the single device key shared by all accounts of this provider. A native write can
/// outlive its caller. Finish its rollback before a replacement may write to the same identity.
/// </summary>
internal sealed class ZoteroDeviceKey( ICredentialStore credentials, Func<bool> isKeyRemembered, Func<bool, bool> trySaveKeyPreference )
{
    private Task<bool> _lastKeyChange = Task.FromResult( true );
    private bool _keyRetired;

    internal bool Remembered => !_keyRetired && isKeyRemembered();

    internal Task<CredentialStoreAvailability> AvailabilityAsync( CancellationToken ct ) => credentials.AvailabilityAsync( ct );

    internal Task<string?> ReadAsync( CancellationToken ct ) => credentials.ReadAsync( ZoteroWebConnection.KeyIdentity, ct );

    internal void ForgetMissing() => trySaveKeyPreference( false );

    /// <summary>Only the active account can publish the successful write as a saved preference.</summary>
    internal bool TryRemember()
    {
        if ( !trySaveKeyPreference( true ) )
            return false;
        _keyRetired = false;
        return true;
    }

    internal Task ReplaceAsync( string apiKey, bool remember, Action requireCurrent, Func<ZoteroWebKeyKept, bool> tryAdopt, CancellationToken ct ) =>
        ChangeKeyAsync( async () =>
        {
            requireCurrent();
            var kept = await PrepareKeyAsync( apiKey, remember, ct );
            if ( tryAdopt( kept ) )
                return true;
            if ( kept != ZoteroWebKeyKept.OnDevice )
                return kept != ZoteroWebKeyKept.StoreRefused;

            // A native write may finish after cancellation, or the preference file can refuse
            // the choice. Remove the key before the next account can use this storage slot.
            var removed = await DeleteStoredKeyAsync();
            tryAdopt( ZoteroWebKeyKept.StoreRefused );
            return removed;
        } );

    private async Task<ZoteroWebKeyKept> PrepareKeyAsync( string apiKey, bool remember, CancellationToken ct )
    {
        if ( !remember )
            return await RemoveRememberedAsync() ? ZoteroWebKeyKept.ForSession : ZoteroWebKeyKept.StoreRefused;
        try
        {
            await credentials.WriteAsync( ZoteroWebConnection.KeyIdentity, apiKey, ct );
            return ZoteroWebKeyKept.OnDevice;
        }
        catch ( CredentialStoreException )
        {
            await RemoveRememberedAsync();
            return ZoteroWebKeyKept.StoreRefused;
        }
    }

    /// <summary>
    /// Removes a remembered key from the store, then the choice that names it. The store is asked only when a key was
    /// remembered, so a session-only connection never touches it. Returns false when the store refused; the choice is
    /// cleared anyway, so the key left behind is never used.
    /// </summary>
    internal Task<bool> ForgetAsync()
    {
        if ( !Remembered )
            return _lastKeyChange;
        _keyRetired = true;
        return ChangeKeyAsync( DeleteStoredKeyAsync );
    }

    private Task<bool> RemoveRememberedAsync() => Remembered ? DeleteStoredKeyAsync() : Task.FromResult( true );

    /// <summary>Serialize changes to the single platform key slot, without queuing network calls or credential reads.</summary>
    private async Task<bool> ChangeKeyAsync( Func<Task<bool>> change )
    {
        var finished = new TaskCompletionSource<bool>( TaskCreationOptions.RunContinuationsAsynchronously );
        var previous = Interlocked.Exchange( ref _lastKeyChange, finished.Task );
        var removed = true;
        try
        {
            await previous;
            removed = await change();
            return removed;
        }
        finally
        {
            finished.SetResult( removed );
        }
    }

    private async Task<bool> DeleteStoredKeyAsync()
    {
        // Revoke use synchronously, even if the platform is still deleting or refuses the request.
        _keyRetired = true;
        var removed = true;
        try
        {
            await credentials.DeleteAsync( ZoteroWebConnection.KeyIdentity, CancellationToken.None );
        }
        catch ( CredentialStoreException )
        {
            removed = false;
        }

        trySaveKeyPreference( false );

        return removed;
    }
}
