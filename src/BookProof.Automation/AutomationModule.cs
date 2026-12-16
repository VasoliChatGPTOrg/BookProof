using System.Resources;
using Avalonia.Styling;
using Microsoft.Extensions.DependencyInjection;
using Vipl.BookProof.Preferences;
using Vipl.BookProof.Automation.Themes;
using Vipl.BookProof.Ribbon;

namespace Vipl.BookProof.Automation;

/// <summary>The same plan lifecycle applies to every workspace displaying this document.</summary>
public sealed class AutomationModule : IBookProofModule, ILocalizedModule, IStyledModule
{
    public ModuleDescriptor Descriptor { get; } = new( new( "automation" ) );

    public ResourceManager Texts => AutomationText.Resources;

    public Styles CreateStyles() => new AutomationLayout();

    public void Register( IServiceCollection services )
    {
        services.AddSingleton( new PanelDefinition( "automation", () => AutomationText.AutomationPanel ) );
        services.AddScoped<ISessionParticipant<EditingSession>, AutomationSession>();
        services.AddSingleton( provider => new RuleLibraryStore( provider.GetRequiredService<IWorkspacePreferences>().PathFor( RuleLibraryStore.SettingsFileName ) ) );
    }
}
