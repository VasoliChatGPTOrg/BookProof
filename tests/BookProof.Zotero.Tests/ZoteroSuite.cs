using System.Globalization;
using Vipl.BookProof.Catalog.TestFixtures;
using Vipl.BookProof.References;
using Vipl.BookProof.TestFixtures;

namespace Vipl.BookProof.Zotero.Tests;

/// <summary>Exercises both providers against scripted transports, including persisted records and credential isolation (#659, #385).</summary>
internal sealed partial class ZoteroSuite : BookFixtureSuite
{
    internal async Task<int> RunAsync()
    {
        await CredentialStoreChecks();

        // #667 routes the #521, #653 and #659 runtime checks to the owner of the packaged resources.
        await Test( "Zotero translates every interface template in both Serbian scripts", () => SerbianCatalogChecks.Verify( ZoteroUiText.Resources ) );

        // #385 and #659: the provider package formats its own translated status without a Studio host.
        await Test( "Zotero reports the connected account in the selected Serbian script",
            () =>
        {
            var previous = CultureInfo.CurrentUICulture;
            try
            {
                CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo( "sr-Latn" );
                Check( ZoteroUiText.DescribeWebStatus( ReferenceProviderStatus.Connected, "Ana" ) == "Zotero veb API je povezan kao Ana." );
                CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo( "sr-Cyrl" );
                Check( ZoteroUiText.DescribeWebStatus( ReferenceProviderStatus.Connected, "Ana" ) == "Zotero веб API је повезан као Ana." );
            }
            finally
            {
                CultureInfo.CurrentUICulture = previous;
            }

            return Task.CompletedTask;
        } );
        await ReferenceProviderChecks();
        await Test( "Zotero paging counts all provider rows and preserves chosen works across searches", LibraryPages );
        await ZoteroWebProviderChecks();
        await ConnectionChecks();
        await PendingCredentialChecks();
        await Test( "Zotero library imports require confirmation and keep one Undo step for each change", LibraryConfirmation );
        await Test( "A Zotero library choice cannot change another revision of the same session", SupersededLibrary );
        // #659 and #646. The optional provider owns exactly five bindings and reads the current revision on each query.
        await Test( "Zotero binds its actions without borrowing a revision for connection management", ProviderBindings );
        await Test( "A Desktop connection choice applies only while the provider host is open", ConnectionLifetime );
        await Test( "Zotero command availability follows the current platform, sources and language without opening a connection", CommandAvailability );
        await Test( "The Zotero commands track connected, offline, refused and disconnected states", CommandTransitions );
        // #659, #384, #385 and #603. Provider feedback must follow the current dialog and its edited input.
        await Test( "Desktop statuses explain the applicable recovery steps", DesktopFeedback );
        await Test( "A refusal belongs only to the submitted key and editing does not send a request", EditAfterRefusal );
        await Test( "A closed web dialog ignores late acceptance and cannot submit twice", CancelPrompt );
        await Test( "Device and session choices keep their numeric format and separate file names", StoredChoices );
        await Test( "Zotero keeps loopback requests local and refuses redirects and cookies on both transports", TransportPolicies );
        await Test( "Simultaneous Zotero requests share one lazily opened transport", SharedTransport );
        await Test( "A closed Zotero workspace cannot open a desktop or web transport for late work", ClosedTransports );
        return Complete();
    }
}
