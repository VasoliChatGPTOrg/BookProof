using Microsoft.Extensions.DependencyInjection;
using Vipl.BookProof.Modules;

namespace Vipl.BookProof.App.References;

/// <summary>Owns the optional local and web connections and their per-workspace lifetime (#659).</summary>
internal sealed class ZoteroModule : IBookProofModule
{
    public ModuleDescriptor Descriptor { get; } = new( new( "zotero" ) );

    public void Register( IServiceCollection services )
    {
        services.AddSingleton( provider => new ZoteroConnection( Path.Combine( Path.GetDirectoryName( provider.GetRequiredService<StudioAppearance>().SettingsPath )!, ZoteroConnection.SettingsFileName ),
            ZoteroConnection.LoopbackTransport ) );
        // The platform's protected credential storage, or a store that keeps nothing where there is none; creating it asks nothing.
        services.AddSingleton( _ => PlatformCredentialStores.Create() );
        services.AddSingleton( provider => new ZoteroWebConnection( provider.GetRequiredService<ICredentialStore>(),
            Path.Combine( Path.GetDirectoryName( provider.GetRequiredService<StudioAppearance>().SettingsPath )!, ZoteroWebConnection.SettingsFileName ), ZoteroWebConnection.WebTransport ) );
        services.AddSingleton<ReferenceProviders>();
    }
}
