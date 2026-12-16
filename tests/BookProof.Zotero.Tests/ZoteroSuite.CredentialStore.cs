namespace Vipl.BookProof.Zotero.Tests;

// #650 and #667. Preserve the original CoreSuite.CredentialStoreChecks cases and assertions with their owner.
internal sealed partial class ZoteroSuite
{
    private async Task CredentialStoreChecks()
    {
        // Issue #603 (isolation of provider and account identities): a stored secret is named by its service and account
        // under BookProof's prefix, and a part may not contain the separator, so no two identities share a platform name and
        // a provider can never read, replace or remove another provider's or account's key.
        await Test( "Credential identities keep providers and accounts apart under BookProof's own prefix and refuse names that could collide",
            () =>
            {
                var key = new CredentialIdentity( "zotero-web-api", "api-key" );
                Check( key.QualifiedName == "BookProof/zotero-web-api/api-key", "The qualified name is not BookProof/service/account: " + key.QualifiedName );
                CredentialIdentity[] identities = [ key, new( "zotero-web-api", "other-account" ), new( "other-provider", "api-key" ), new( "zotero-web", "api-api-key" ) ];
                Check( identities.Select( identity => identity.QualifiedName ).Distinct( StringComparer.Ordinal ).Count() == identities.Length && identities.Distinct().Count() == identities.Length,
                    "Two identities share a name" );
                Check( key == new CredentialIdentity( "zotero-web-api", "api-key" ), "Equal identities are not equal" );
                string[] refused = [ "", "zotero/web", "zotero web", "ključ", new( 'a', CredentialIdentity.MaximumPartLength + 1 ) ];
                foreach ( var part in refused )
                {
                    Check( Throws<ArgumentException>( () => _ = new CredentialIdentity( part, "api-key" ) ) && Throws<ArgumentException>( () => _ = new CredentialIdentity( "zotero-web-api", part ) ),
                        "An unsafe name part was accepted: " + part );
                }

                return Task.CompletedTask;
            } );

        // Issue #603 (explicit session-only fallback, never downgrade silently): the store of a platform without protected
        // storage says why, finds nothing, removes nothing and refuses to keep a secret instead of keeping it elsewhere.
        await Test( "The credential store of a platform without protected storage says why, keeps nothing and refuses a secret",
            async () =>
            {
                var store = new UnavailableCredentialStore( CredentialStoreAvailability.NoPlatformStore );
                var key = new CredentialIdentity( "zotero-web-api", "api-key" );
                Check( await store.AvailabilityAsync( CancellationToken.None ) == CredentialStoreAvailability.NoPlatformStore, "The store does not say why it keeps nothing" );
                var write = store.WriteAsync( key, "FakeSecret0000000000001", CancellationToken.None );
                Check( write.Exception?.InnerException is CredentialStoreException refusal && !refusal.Message.Contains( "FakeSecret", StringComparison.Ordinal ),
                    "The secret was accepted, or the refusal names it" );
                await store.DeleteAsync( key, CancellationToken.None );
                Check( await store.ReadAsync( key, CancellationToken.None ) is null, "The store kept a secret" );
                Check( Throws<ArgumentOutOfRangeException>( () => _ = new UnavailableCredentialStore( CredentialStoreAvailability.Available ) ), "A store that keeps nothing claims to be available" );
            } );
    }
}
