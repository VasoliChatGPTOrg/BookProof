namespace Vipl.BookProof.App.Startup;

/// <summary>
/// The single-view heads (browser, Android, iOS) have no protected credential storage this build has verified, so a
/// secret lasts for the session only and the reader is told so; nothing falls back to browser or file storage.
/// </summary>
internal static class PlatformCredentialStores
{
    internal static ICredentialStore Create() => new UnavailableCredentialStore( CredentialStoreAvailability.NoPlatformStore );
}
