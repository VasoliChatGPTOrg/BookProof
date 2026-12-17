using Microsoft.Extensions.DependencyInjection;
#if !SINGLE_VIEW
using Vipl.BookProof.Zotero.Desktop;
#endif

namespace Vipl.BookProof.App.References;

internal sealed class ZoteroDialogs( ReferenceProviders providers ) : IZoteroDialogs<Window>
{
    internal static void Register( IServiceCollection services )
    {
        // The platform's protected credential storage, or a store that keeps nothing where there is none; creating it asks nothing.
        services.AddSingleton( _ => PlatformCredentialStores.Create() );
        services.AddSingleton<IZoteroDialogs<Window>, ZoteroDialogs>();
    }

    public string Title( string key ) => UiText.Lookup( key );

    public Task<TResult> ShowAsync<TResult>( Window owner, DialogView view ) => DialogViewWindow.ShowAsync<TResult>( owner, view );

    public ReferenceProviders Providers => providers;
}
