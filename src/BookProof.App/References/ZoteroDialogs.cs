using Microsoft.Extensions.DependencyInjection;
#if !SINGLE_VIEW
using Vipl.BookProof.Zotero.Desktop;
#endif

namespace Vipl.BookProof.App.References;

internal sealed class ZoteroDialogs( ReferenceProviders providers ) : ReferenceDialogPresenter, IZoteroDialogs<Window>
{
    internal static void Register( IServiceCollection services )
    {
        // The platform's protected credential storage, or a store that keeps nothing where there is none; creating it asks nothing.
        services.AddSingleton( _ => PlatformCredentialStores.Create() );
        services.AddSingleton<IZoteroDialogs<Window>, ZoteroDialogs>();
    }

    public ReferenceProviders Providers => providers;

    public string Title( string key ) => UiText.Lookup( key );
}
