using Vipl.BookProof.References;
using Vipl.BookProof.Zotero.Presentation;
using Xunit;

namespace Vipl.BookProof.Zotero.Tests;

public sealed partial class ZoteroSuite
{
    // #659, #384, #385 and #603. Provider feedback must follow the current dialog and its edited input.
    // #659 and #384. The desktop dialog must pair each failure with the applicable recovery instructions.
    [ Fact( DisplayName = "Desktop statuses explain the applicable recovery steps" ) ]
    public void DesktopFeedback()
    {
        Assert.True( ZoteroUiText.DescribeDesktopStatus( ReferenceProviderStatus.Connected ) == ( ZoteroUiText.ZoteroStatusAvailable, "" ) );
        Assert.True( ZoteroUiText.DescribeDesktopStatus( ReferenceProviderStatus.NotRunning ) == ( ZoteroUiText.ZoteroStatusNotRunning, ZoteroUiText.ZoteroStartInstructions ) );
        Assert.True( ZoteroUiText.DescribeDesktopStatus( ReferenceProviderStatus.Disabled ) == ( ZoteroUiText.ZoteroStatusDisabled, ZoteroUiText.ZoteroEnableInstructions ) );
        Assert.True( ZoteroUiText.DescribeDesktopStatus( ReferenceProviderStatus.Unsupported ) == ( ZoteroUiText.ZoteroStatusUnsupported, ZoteroUiText.ZoteroUpdateInstructions ) );
        Assert.True( ZoteroUiText.DescribeDesktopStatus( ReferenceProviderStatus.InvalidResponse ) == ( ZoteroUiText.ZoteroStatusInvalid, ZoteroUiText.ZoteroPortInstructions ) );
    }

    // #659, #385 and #603. Invalid input stays local. A refusal must disappear on edit, before the next submission.
    [ Fact( DisplayName = "A refusal belongs only to the submitted key and editing does not send a request" ) ]
    public async Task EditAfterRefusal()
    {
        var calls = 0;
        var prompt = new ZoteroWebPrompt( CredentialStoreAvailability.NoPlatformStore, Refuse );
        Assert.True( !prompt.CanRemember && prompt.StorageNote == ZoteroUiText.ZoteroWebSessionOnlyNote );
        Assert.True( !await prompt.ConnectAsync( "bad input", true, CancellationToken.None ) );
        Assert.True( calls == 0 && !prompt.CanConnect && prompt.Message == ZoteroUiText.ZoteroWebKeyMalformedHint );
        Assert.True( !await prompt.ConnectAsync( $" {SimulatedZoteroWeb.NoAccessKey} ", true, CancellationToken.None ) );
        Assert.True( calls == 1 && prompt.CanConnect && prompt.Message == ZoteroUiText.ZoteroWebStatusRefused );
        prompt.Edit( SimulatedZoteroWeb.ValidKey );
        Assert.True( calls == 1 && prompt is { CanConnect: true, Message: "" } );
        prompt.Edit( null );
        Assert.True( prompt is { CanConnect: false, Message: "" } );
        var missing = new ZoteroWebPrompt( CredentialStoreAvailability.SecretServiceMissing, Refuse );
        Assert.True( !missing.CanRemember && missing.StorageNote == ZoteroUiText.ZoteroWebNoSecretServiceNote );
        return;
        Task<ReferenceProviderStatus> Refuse( string key, bool remember, CancellationToken token )
        {
            calls ++;
            Assert.True( key == SimulatedZoteroWeb.NoAccessKey && !remember && !token.IsCancellationRequested );
            return Task.FromResult( ReferenceProviderStatus.Unauthorized );
        }
    }

    // #659, #385. A late answer cannot accept an abandoned dialog, even when a native request ignores cancellation.
    [ Fact( DisplayName = "A closed web dialog ignores late acceptance and cannot submit twice" ) ]
    public async Task CancelPrompt()
    {
        using CancellationTokenSource closing = new();
        TaskCompletionSource<ReferenceProviderStatus> answer = new( TaskCreationOptions.RunContinuationsAsynchronously );
        var calls = 0;
        var prompt = new ZoteroWebPrompt( CredentialStoreAvailability.Available, ( _, remember, token ) =>
        {
            calls ++;
            Assert.True( remember && token == closing.Token );
            return answer.Task;
        } );
        Assert.True( prompt.CanRemember && prompt.StorageNote == ZoteroUiText.ZoteroWebStoredNote );
        var pending = prompt.ConnectAsync( SimulatedZoteroWeb.ValidKey, true, closing.Token );
        Assert.True( prompt is { Checking: true, CanConnect: false } );
        Assert.True( prompt.Message == ZoteroUiText.ZoteroWebChecking );
        Assert.True( !await prompt.ConnectAsync( SimulatedZoteroWeb.ValidKey, true, closing.Token ) && calls == 1 );
        await closing.CancelAsync();
        answer.SetResult( ReferenceProviderStatus.Connected );
        Assert.True( !await pending && prompt is { Checking: false, Message: "" } );
        Assert.True( !await prompt.ConnectAsync( SimulatedZoteroWeb.ValidKey, true, closing.Token ) && calls == 1 );
    }
}
