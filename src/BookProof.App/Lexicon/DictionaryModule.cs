using Microsoft.Extensions.DependencyInjection;
using Vipl.BookProof.Modules;

namespace Vipl.BookProof.App.Lexicon;

/// <summary>Registers the workspace's source of imported dictionaries for Edit and Reading.</summary>
internal sealed class DictionaryModule : IBookProofModule
{
    public ModuleDescriptor Descriptor { get; } = new( new( "dictionary" ), Capabilities: [ new( "dictionary-lookup" ) ] );

    public void Register( IServiceCollection services ) =>
        services.AddSingleton( provider => new LexicalDictionaryLibrary( Path.Combine(
            Path.GetDirectoryName( provider.GetRequiredService<StudioAppearance>().SettingsPath )!,
            LexicalDictionaryLibrary.SettingsFileName ) ) );
}
