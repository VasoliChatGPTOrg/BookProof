using System.Resources;
using Avalonia.Styling;
using Microsoft.Extensions.DependencyInjection;
using Vipl.BookProof.Preferences;
using Vipl.BookProof.Proofing.Themes;
using Vipl.BookProof.Ribbon;

namespace Vipl.BookProof.Proofing;

/// <summary>Every workspace can navigate the same check while keeping a separate view of the findings.</summary>
public sealed class ProofingModule : IBookProofModule, ILocalizedModule, IStyledModule
{
    public ModuleDescriptor Descriptor { get; } = new( new( "proofing" ) );

    public ResourceManager Texts => ProofingText.Resources;

    public Styles CreateStyles() => new ProofingLayout();

    public void Register( IServiceCollection services )
    {
        RegisterPanels( services );
        services.AddScoped<ISessionParticipant<EditingSession>, ProofingSession>();
        services.AddSingleton( provider => new PersonalProofingDictionary( provider.GetRequiredService<IWorkspacePreferences>().PathFor( "proofing-dictionary.json" ) ) );
        services.AddSingleton( provider => new InstalledSpellingDictionaries( provider.GetRequiredService<IWorkspacePreferences>() ) );
    }

    private static void RegisterPanels( IServiceCollection services )
    {
        services.AddSingleton<PanelDefinition>( new PanelDefinition<ProofingIssuesPanel, Control>( "issues", () => ProofingText.RibbonIssues,
            panel => new( panel.Content ) ) );
        services.AddSingleton( new PanelPlacement( "issues", "proof-check", 10 ) );
        services.AddSingleton( new PanelPlacement( "issues", "replace-proof-issue", 20 ) );
        services.AddSingleton( new PanelPlacement( "issues", "replace-all-proof", 30 ) );
        services.AddSingleton( new PanelPlacement( "issues", "replace-listed-proof", 40 ) );
        services.AddSingleton( new PanelPlacement( "issues", "ignore-once", 50 ) );
        services.AddSingleton( new PanelPlacement( "issues", "ignore-all", 60 ) );
        services.AddSingleton( new PanelPlacement( "issues", "add-project-word", 70 ) );
        services.AddSingleton( new PanelPlacement( "issues", "add-personal-word", 80 ) );
        services.AddSingleton<PanelDefinition>( provider =>
        {
            var personal = provider.GetRequiredService<PersonalProofingDictionary>();
            return new PanelDefinition<PanelHost<INameScope, Button>, Control>( "dictionaries",
                () => ProofingText.RibbonDictionaries,
                host =>
            {
                var panel = new ProofingDictionariesPanel( host.Names );
                return new( panel.Content, state => panel.Show( state.ProjectDictionary, personal.Current ) );
            } );
        } );
        services.AddSingleton( new PanelPlacement( "dictionaries", "manage-dictionaries", 10, () => ProofingText.RibbonManageDictionaries, "dictionary" ) );
        services.AddSingleton( new PanelPlacement( "dictionaries", "import-dictionary", 20, () => ControlsText.RibbonImport, "download" ) );
        services.AddSingleton( new PanelPlacement( "dictionaries", "export-dictionary", 30, () => ControlsText.RibbonExport, "upload" ) );
    }
}
