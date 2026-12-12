using Microsoft.Extensions.DependencyInjection;
using Vipl.BookProof.Modules;

namespace Vipl.BookProof.App.References;

/// <summary>Registers offline reference storage and the workspace's citation and coordinate editors.</summary>
internal sealed class ReferencesModule : IBookProofModule
{
    internal static readonly ModuleId Id = new( "references" );

    public ModuleDescriptor Descriptor { get; } = new( Id );

    public void Register( IServiceCollection services )
    {
        services.AddSingleton<IReferenceDialogs, ReferenceDialogs>();
        services.AddSingleton( provider => new LocalReferenceLibrary( Path.Combine( Path.GetDirectoryName( provider.GetRequiredService<StudioAppearance>().SettingsPath )!, "references.json" ) ) );
    }
}
