using Microsoft.Extensions.DependencyInjection;
using Vipl.BookProof.Modules;

namespace Vipl.BookProof.App.References;

/// <summary>Owns the optional local and web connections and their per-workspace lifetime (#659).</summary>
internal sealed class ZoteroModule : IBookProofModule
{
    internal const string DesktopSettingsFile = "zotero.json";
    internal const string WebSettingsFile = "zotero-web.json";

    public ModuleDescriptor Descriptor { get; } = new( new( "zotero" ), Required: [ ReferencesModule.Id ] );

    public void Register( IServiceCollection services )
    {
        services.AddSingleton( provider => Desktop( SettingsFile( provider, DesktopSettingsFile ) ) );
        // The platform's protected credential storage, or a store that keeps nothing where there is none; creating it asks nothing.
        services.AddSingleton( _ => PlatformCredentialStores.Create() );
        services.AddSingleton( provider => Web( provider.GetRequiredService<ICredentialStore>(), SettingsFile( provider, WebSettingsFile ) ) );
        services.AddSingleton<ReferenceProviders>();
        services.AddSingleton<IZoteroDialogs, ZoteroDialogs>();
    }

    internal static ZoteroConnection Desktop( string path, Func<HttpMessageInvoker>? openTransport = null )
    {
        var setting = PreferenceStore.Choice( path, ZoteroLink.Disconnected, ZoteroPreferenceJson.Default.ZoteroLink );
        return new( () => setting.Current == ZoteroLink.Connected,
            connected => setting.Write( connected ? ZoteroLink.Connected : ZoteroLink.Disconnected ), openTransport );
    }

    internal static ZoteroWebConnection Web( ICredentialStore credentials, string path, Func<HttpMessageInvoker>? openTransport = null )
    {
        var setting = PreferenceStore.Choice( path, ZoteroWebKeyStorage.Session, ZoteroPreferenceJson.Default.ZoteroWebKeyStorage );
        return new( credentials, () => setting.Current == ZoteroWebKeyStorage.Device,
            remember => setting.TryWrite( remember ? ZoteroWebKeyStorage.Device : ZoteroWebKeyStorage.Session ), openTransport );
    }

    private static string SettingsFile( IServiceProvider services, string name ) =>
        Path.Combine( Path.GetDirectoryName( services.GetRequiredService<StudioAppearance>().SettingsPath )!, name );
}
