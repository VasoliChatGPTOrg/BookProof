using Xunit;

namespace Vipl.BookProof.Zotero.Tests;

// #650 and #667. Preserve the original CoreSuite.CredentialStoreChecks cases and assertions with their owner.
public sealed partial class ZoteroSuite
{
    // Issue #603 (isolation of provider and account identities): a stored secret is named by its service and account
    // under BookProof's prefix, and a part may not contain the separator, so no two identities share a platform name and
    // a provider can never read, replace or remove another provider's or account's key.
    [ Fact( DisplayName = "Credential identities keep providers and accounts apart under BookProof's own prefix and refuse names that could collide" ) ]
    public void SeparatesCredentialIdentities()
    {
        var key = new CredentialIdentity( "zotero-web-api", "api-key" );
        Assert.True( key.QualifiedName == "BookProof/zotero-web-api/api-key", "The qualified name is not BookProof/service/account: " + key.QualifiedName );
        CredentialIdentity[] identities = [ key, new( "zotero-web-api", "other-account" ), new( "other-provider", "api-key" ), new( "zotero-web", "api-api-key" ) ];
        Assert.True( identities.Select( identity => identity.QualifiedName ).Distinct( StringComparer.Ordinal ).Count() == identities.Length
            && identities.Distinct().Count() == identities.Length,
            "Two identities share a name" );
        Assert.True( key == new CredentialIdentity( "zotero-web-api", "api-key" ), "Equal identities are not equal" );
        string[] refused = [ "", "zotero/web", "zotero web", "ključ", new( 'a', CredentialIdentity.MaximumPartLength + 1 ) ];
        foreach ( var part in refused )
        {
            Assert.True( Throws<ArgumentException>( () => _ = new CredentialIdentity( part, "api-key" ) )
                && Throws<ArgumentException>( () => _ = new CredentialIdentity( "zotero-web-api", part ) ),
                "An unsafe name part was accepted: " + part );
        }
    }

    // Issue #603 (explicit session-only fallback, never downgrade silently): the store of a platform without protected
    // storage says why, finds nothing, removes nothing and refuses to keep a secret instead of keeping it elsewhere.
    [ Fact( DisplayName = "The credential store of a platform without protected storage says why, keeps nothing and refuses a secret" ) ]
    public async Task HandlesUnavailableStore()
    {
        var store = new UnavailableCredentialStore( CredentialStoreAvailability.NoPlatformStore );
        var key = new CredentialIdentity( "zotero-web-api", "api-key" );
        // #675. A fallback has a reason but no native error code. Await even a delayed refusal.
        var token = TestContext.Current.CancellationToken;
        Assert.Equal( CredentialStoreAvailability.NoPlatformStore, store.Reason );
        Assert.Equal( store.Reason, await store.AvailabilityAsync( token ) );
        var refusal = await Assert.ThrowsAsync<CredentialStoreException>( () => store.WriteAsync( key, "FakeSecret0000000000001", token ) );
        Assert.Null( refusal.PlatformCode );
        Assert.DoesNotContain( "FakeSecret", refusal.Message, StringComparison.Ordinal );
        await store.DeleteAsync( key, token );
        Assert.Null( await store.ReadAsync( key, token ) );
        Assert.True( Throws<ArgumentOutOfRangeException>( () => _ = new UnavailableCredentialStore( CredentialStoreAvailability.Available ) ), "A store that keeps nothing claims to be available" );
    }
}
