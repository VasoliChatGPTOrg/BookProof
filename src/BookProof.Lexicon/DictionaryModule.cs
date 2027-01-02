using System.Resources;
using Avalonia.Input;
using Avalonia.Styling;
using Microsoft.Extensions.DependencyInjection;
using Vipl.BookProof.Lexicon.Localization;
using Vipl.BookProof.Lexicon.Themes;
using Vipl.BookProof.Modules;
using Vipl.BookProof.Ribbon;
using Vipl.BookProof.Shell.Routing;
using Vipl.BookProof.UI.Localization;
using Vipl.BookProof.UI.Themes;
using Vipl.BookProof.WorkspaceModel;

namespace Vipl.BookProof.Lexicon;

/// <summary>Registers the workspace's source of imported dictionaries for Edit and Reading.</summary>
public sealed class DictionaryModule : IBookProofModule, IStudioCommandModule, ILocalizedModule, IStyledModule
{
    public ModuleDescriptor Descriptor { get; } = new( new( "dictionary" ), Capabilities: [ new( DictionaryLookupCommand.CommandId ), new( DictionaryPopupCommand.CommandId ) ] );

    public ResourceManager Texts => DictionaryUiText.Resources;

    public Styles CreateStyles() => new LexiconLayout();

    public IEnumerable<CommandDefinition> Definitions =>
    [
        new( DictionaryLookupCommand.CommandId, DictionaryUiText.DictionaryLookupCommandTitle, ControlsText.Review, Icon: "dictionary", RequiredContentScope: ContentCommandScope.All ),
        new( DictionaryPopupCommand.CommandId, DictionaryUiText.DictionaryPopupCommandTitle, ControlsText.Review, new( Key.F4 ), Icon: "book", RequiredContentScope: ContentCommandScope.All ),
        new( DictionaryClickChoice.CommandId, DictionaryUiText.DictionaryClickCommandTitle, ControlsText.Review, Icon: "book" )
    ];

    public IEnumerable<( StudioCommandSurface Surface, string Id )> Placements =>
    [
        ( StudioCommandSurface.ProofingDictionaries, DictionaryLookupCommand.CommandId ),
        ( StudioCommandSurface.DesignText, DictionaryLookupCommand.CommandId )
    ];

    public void Register( IServiceCollection services )
    {
        services.AddSingleton<ILexicalDictionarySourceStore, DictionaryPreferenceFile>();
        services.AddSingleton( provider => new LexicalDictionaryLibrary( provider.GetRequiredService<ILexicalDictionarySourceStore>(), LanguageTag.Normalize ) );
        services.AddSingleton<IDictionaryLookupDialogs, DictionaryLookupDialogs>();
        services.AddSingleton<DictionaryLookupCommand>();
        services.AddSingleton<IStudioContentCommand>( provider => provider.GetRequiredService<DictionaryLookupCommand>() );
        services.AddSingleton<DictionaryReading>();
        services.AddSingleton<IStudioContentCommand, DictionaryPopupCommand>();
        services.AddSingleton<IStudioChoiceCommand, DictionaryClickChoice>();
        services.AddSingleton<DictionaryLanguageChoice>();
        services.AddSingleton<IStudioChoiceCommand>( provider => provider.GetRequiredService<DictionaryLanguageChoice>() );
        services.AddSingleton( provider => new RibbonSection( StudioRibbonTab.Reading, "dictionaries", 60, () => RibbonGroup( provider.GetRequiredService<DictionaryLanguageChoice>() ) ) );
    }

    /// <summary>The Dictionary group of the Reading page as the approved V17 picture arranges it.</summary>
    private static RibbonGroupContent RibbonGroup( DictionaryLanguageChoice languages ) => new( DictionaryUiText.DictionaryPopupTitle,
        3,
        new RibbonColumn(
            new RibbonRow( new RibbonButton( DictionaryPopupCommand.CommandId, DictionaryUiText.DictionaryPopupLabel, "book", RibbonCommandSize.Small ),
                new RibbonCheckBox( DictionaryClickChoice.CommandId, DictionaryUiText.DictionaryClickLabel ) ),
            new RibbonRow( new RibbonButton( DictionaryLookupCommand.CommandId, DictionaryUiText.DictionaryLookupCommandTitle, "dictionary", RibbonCommandSize.Icon ),
                new RibbonValueList( DictionaryUiText.DictionaryLanguage, () => languages.Choices ) ) ) );
}
