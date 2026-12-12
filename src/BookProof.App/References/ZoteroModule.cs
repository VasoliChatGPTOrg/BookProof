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
        services.AddSingleton( provider => Desktop( SettingsFile( provider, DesktopSettingsFile ), LoopbackTransport ) );
        // The platform's protected credential storage, or a store that keeps nothing where there is none; creating it asks nothing.
        services.AddSingleton( _ => PlatformCredentialStores.Create() );
        services.AddSingleton( provider => Web( provider.GetRequiredService<ICredentialStore>(), SettingsFile( provider, WebSettingsFile ), WebTransport ) );
        services.AddSingleton<ReferenceProviders>();
        services.AddSingleton<IZoteroDialogs, ZoteroDialogs>();
    }

    internal static ZoteroConnection Desktop( string path, Func<HttpMessageInvoker> openTransport )
    {
        var setting = PreferenceStore.Choice( path, ZoteroLink.Disconnected, ZoteroPreferenceJson.Default.ZoteroLink );
        return new( () => setting.Current == ZoteroLink.Connected,
            connected => setting.Write( connected ? ZoteroLink.Connected : ZoteroLink.Disconnected ), openTransport );
    }

    internal static ZoteroWebConnection Web( ICredentialStore credentials, string path, Func<HttpMessageInvoker> openTransport )
    {
        var setting = PreferenceStore.Choice( path, ZoteroWebKeyStorage.Session, ZoteroPreferenceJson.Default.ZoteroWebKeyStorage );
        return new( credentials, () => setting.Current == ZoteroWebKeyStorage.Device,
            remember => setting.TryWrite( remember ? ZoteroWebKeyStorage.Device : ZoteroWebKeyStorage.Session ), openTransport );
    }

    private static string SettingsFile( IServiceProvider services, string name ) =>
        Path.Combine( Path.GetDirectoryName( services.GetRequiredService<StudioAppearance>().SettingsPath )!, name );

    /// <summary>A transport that reaches this computer directly: no proxy and no redirect can send a request elsewhere.</summary>
    private static HttpMessageInvoker LoopbackTransport()
    {
        if ( OperatingSystem.IsBrowser() )
        {
            throw new PlatformNotSupportedException( ZoteroUiText.ZoteroDesktopOnly );
        }

        return new( new SocketsHttpHandler
        {
            UseProxy = false,
            AllowAutoRedirect = false,
            UseCookies = false
        } );
    }

    /// <summary>
    /// A transport to the web API that follows no redirect, so the key header is never sent to another address, and
    /// keeps no cookies. The browser build has none: the connection is offered only in the desktop application.
    /// </summary>
    private static HttpMessageInvoker WebTransport()
    {
        if ( OperatingSystem.IsBrowser() )
        {
            throw new PlatformNotSupportedException( ZoteroUiText.ZoteroWebDesktopOnly );
        }

        return new( new SocketsHttpHandler
        {
            AllowAutoRedirect = false,
            UseCookies = false
        } );
    }
}
