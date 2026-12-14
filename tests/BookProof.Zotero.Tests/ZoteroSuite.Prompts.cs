using Vipl.BookProof.Core;
using Vipl.BookProof.References;
using Vipl.BookProof.Zotero.Presentation;

namespace Vipl.BookProof.Zotero.Tests;

internal sealed partial class ZoteroSuite
{
    // #659 and #384. The desktop dialog must pair each failure with the applicable recovery instructions.
    private static Task DesktopFeedback()
    {
        Check( ZoteroUiText.DescribeDesktopStatus( ReferenceProviderStatus.Connected ) == ( ZoteroUiText.ZoteroStatusAvailable, "" ) );
        Check( ZoteroUiText.DescribeDesktopStatus( ReferenceProviderStatus.NotRunning ) == ( ZoteroUiText.ZoteroStatusNotRunning, ZoteroUiText.ZoteroStartInstructions ) );
        Check( ZoteroUiText.DescribeDesktopStatus( ReferenceProviderStatus.Disabled ) == ( ZoteroUiText.ZoteroStatusDisabled, ZoteroUiText.ZoteroEnableInstructions ) );
        Check( ZoteroUiText.DescribeDesktopStatus( ReferenceProviderStatus.Unsupported ) == ( ZoteroUiText.ZoteroStatusUnsupported, ZoteroUiText.ZoteroUpdateInstructions ) );
        Check( ZoteroUiText.DescribeDesktopStatus( ReferenceProviderStatus.InvalidResponse ) == ( ZoteroUiText.ZoteroStatusInvalid, ZoteroUiText.ZoteroPortInstructions ) );
        return Task.CompletedTask;
    }

    // #659, #385 and #603. Invalid input stays local. A refusal must disappear on edit, before the next submission.
    private static async Task EditAfterRefusal()
    {
        var calls = 0;
        var prompt = new ZoteroWebPrompt( CredentialStoreAvailability.NoPlatformStore, Refuse );
        Check( !prompt.CanRemember && prompt.StorageNote == ZoteroUiText.ZoteroWebSessionOnlyNote );
        Check( !await prompt.ConnectAsync( "bad input", true, CancellationToken.None ) );
        Check( calls == 0 && !prompt.CanConnect && prompt.Message == ZoteroUiText.ZoteroWebKeyMalformedHint );
        Check( !await prompt.ConnectAsync( $" {SimulatedZoteroWeb.NoAccessKey} ", true, CancellationToken.None ) );
        Check( calls == 1 && prompt.CanConnect && prompt.Message == ZoteroUiText.ZoteroWebStatusRefused );

        prompt.Edit( SimulatedZoteroWeb.ValidKey );
        Check( calls == 1 && prompt is { CanConnect: true, Message: "" } );
        prompt.Edit( null );
        Check( prompt is { CanConnect: false, Message: "" } );
        var missing = new ZoteroWebPrompt( CredentialStoreAvailability.SecretServiceMissing, Refuse );
        Check( !missing.CanRemember && missing.StorageNote == ZoteroUiText.ZoteroWebNoSecretServiceNote );
        return;

        Task<ReferenceProviderStatus> Refuse( string key, bool remember, CancellationToken token )
        {
            calls ++;
            Check( key == SimulatedZoteroWeb.NoAccessKey && !remember && !token.IsCancellationRequested );
            return Task.FromResult( ReferenceProviderStatus.Unauthorized );
        }
    }

    // #659, #385. A late answer cannot accept an abandoned dialog, even when a native request ignores cancellation.
    private static async Task CancelPrompt()
    {
        using CancellationTokenSource closing = new();
        TaskCompletionSource<ReferenceProviderStatus> answer = new( TaskCreationOptions.RunContinuationsAsynchronously );
        var calls = 0;
        var prompt = new ZoteroWebPrompt( CredentialStoreAvailability.Available, ( _, remember, token ) =>
        {
            calls ++;
            Check( remember && token == closing.Token );
            return answer.Task;
        } );
        Check( prompt.CanRemember && prompt.StorageNote == ZoteroUiText.ZoteroWebStoredNote );
        var pending = prompt.ConnectAsync( SimulatedZoteroWeb.ValidKey, true, closing.Token );
        Check( prompt is { Checking: true, CanConnect: false } );
        Check( prompt.Message == ZoteroUiText.ZoteroWebChecking );
        Check( !await prompt.ConnectAsync( SimulatedZoteroWeb.ValidKey, true, closing.Token ) && calls == 1 );
        await closing.CancelAsync();
        answer.SetResult( ReferenceProviderStatus.Connected );
        Check( !await pending && prompt is { Checking: false, Message: "" } );
        Check( !await prompt.ConnectAsync( SimulatedZoteroWeb.ValidKey, true, closing.Token ) && calls == 1 );
    }
}
