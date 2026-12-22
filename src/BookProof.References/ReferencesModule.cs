using Avalonia.Controls;
using Avalonia.Styling;
using Microsoft.Extensions.DependencyInjection;
using Vipl.BookProof.Preferences;
using Vipl.BookProof.References.Themes;
using Vipl.BookProof.Ribbon;
using Vipl.BookProof.WorkspaceModel;

namespace Vipl.BookProof.References;

/// <summary>Provides the offline library, the Sources pane, the OCR engine of scan capture and the styles for citation and coordinate editors.</summary>
public sealed class ReferencesModule : IBookProofModule, IStyledModule
{
    /// <summary>The docked pane of the project's sources (#467), which the command for the used sources shows.</summary>
    public const string SourcesPane = "module-sources";

    public static ModuleId Id { get; } = new( "references" );

    public ModuleDescriptor Descriptor { get; } = new( Id );

    public Styles CreateStyles() => new ReferencesLayout();

    public void Register( IServiceCollection services )
    {
        services.AddSingleton<ILocalReferenceStore>( provider => new ReferencePreferenceFile(
            Path.GetDirectoryName( provider.GetRequiredService<IWorkspacePreferences>().SettingsPath )!,
            PreferenceFile.LockForUpdate, PreferenceFile.WriteJson ) );
        services.AddSingleton<LocalReferenceLibrary>();
        services.AddSingleton<IScanOcr>( _ => TesseractOcr.Installed() );
        services.AddSingleton<PanelDefinition>( new PanelDefinition<SourcesPanel, Control>( SourcesPane, () => ReferenceUiText.ReferenceUsageSources,
            panel => new( panel.Content, _ => panel.Refresh() ) )
        {
            DefaultRegion = ToolDockRegion.Right
        } );
        services.AddSingleton( new PanelPlacement( SourcesPane, ReferenceCommandBindings.Import, 10 ) );
        services.AddSingleton( new PanelPlacement( SourcesPane, ReferenceCommandBindings.Bibliography, 20 ) );
        services.AddSingleton( new PanelPlacement( SourcesPane, ReferenceCommandBindings.Refresh, 30 ) );
    }
}
