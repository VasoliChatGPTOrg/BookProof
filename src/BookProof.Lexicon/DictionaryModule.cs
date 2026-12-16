using Microsoft.Extensions.DependencyInjection;
using Vipl.BookProof.Core;
using Vipl.BookProof.Lexicon.Localization;
using Vipl.BookProof.Modules;
using Vipl.BookProof.Ribbon;
using Vipl.BookProof.Shell.Routing;
using Vipl.BookProof.UI.Localization;

namespace Vipl.BookProof.Lexicon;

/// <summary>Registers the workspace's source of imported dictionaries for Edit and Reading.</summary>
public sealed class DictionaryModule : IBookProofModule, IStudioCommandModule
{
    public ModuleDescriptor Descriptor { get; } = new( new( "dictionary" ), Capabilities: [ new( DictionaryLookupCommand.CommandId ) ] );

    public IEnumerable<CommandDefinition> Definitions =>
        [ new( DictionaryLookupCommand.CommandId, DictionaryUiText.DictionaryLookupCommandTitle, ControlsText.Review, Icon: "dictionary", RequiredContentScope: ContentCommandScope.All ) ];

    public IEnumerable<( StudioCommandSurface Surface, string Id )> Placements =>
    [
        ( StudioCommandSurface.ReadingDictionaries, DictionaryLookupCommand.CommandId ),
        ( StudioCommandSurface.ProofingDictionaries, DictionaryLookupCommand.CommandId ),
        ( StudioCommandSurface.DesignText, DictionaryLookupCommand.CommandId )
    ];

    public void Register( IServiceCollection services )
    {
        services.AddSingleton<ILexicalDictionarySourceStore, DictionaryPreferenceFile>();
        services.AddSingleton( provider => new LexicalDictionaryLibrary( provider.GetRequiredService<ILexicalDictionarySourceStore>(), LanguageTag.Normalize ) );
        services.AddSingleton<IDictionaryLookupDialogs, DictionaryLookupDialogs>();
        services.AddSingleton<IStudioContentCommand, DictionaryLookupCommand>();
    }
}
