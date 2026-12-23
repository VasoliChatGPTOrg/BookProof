using Microsoft.Extensions.DependencyInjection;
using Vipl.BookProof.Preferences;
using Vipl.BookProof.Ribbon;
using Vipl.BookProof.Zotero.Presentation;

namespace Vipl.BookProof.Zotero;

/// <summary>Owns the optional local and web connections and their per-workspace lifetime (#659).</summary>
public sealed class ZoteroModule : IBookProofModule
{
    public ModuleDescriptor Descriptor { get; } = new( new( "zotero" ), Required: [ ReferencesModule.Id ] );

    public void Register( IServiceCollection services )
    {
        services.AddSingleton( provider => Desktop( SettingsFile( provider, ZoteroPreferenceJson.DesktopSettingsFile ) ) );
        services.AddSingleton( provider => Web( provider.GetRequiredService<ICredentialStore>(), SettingsFile( provider, ZoteroPreferenceJson.WebSettingsFile ) ) );
        services.AddSingleton<ReferenceProviders>();

        // Without this module the Sources pane offers no online library (#467).
        services.AddSingleton( new PanelPlacement( ReferencesModule.SourcesPane, ZoteroCommandState.Library, 5 ) );
    }

    public static ZoteroConnection Desktop( string path, Func<HttpMessageInvoker>? openTransport = null )
    {
        var setting = PreferenceStore.Choice( path, ZoteroLink.Disconnected, ZoteroPreferenceJson.Default.ZoteroLink );
        return new( () => setting.Current == ZoteroLink.Connected,
            connected => setting.Write( connected ? ZoteroLink.Connected : ZoteroLink.Disconnected ), openTransport );
    }

    public static ZoteroWebConnection Web( ICredentialStore credentials, string path, Func<HttpMessageInvoker>? openTransport = null )
    {
        var setting = PreferenceStore.Choice( path, ZoteroWebKeyStorage.Session, ZoteroPreferenceJson.Default.ZoteroWebKeyStorage );
        return new( credentials, () => setting.Current == ZoteroWebKeyStorage.Device,
            remember => setting.TryWrite( remember ? ZoteroWebKeyStorage.Device : ZoteroWebKeyStorage.Session ), openTransport );
    }

    private static string SettingsFile( IServiceProvider services, string name ) =>
        services.GetRequiredService<IWorkspacePreferences>().PathFor( name );
}
