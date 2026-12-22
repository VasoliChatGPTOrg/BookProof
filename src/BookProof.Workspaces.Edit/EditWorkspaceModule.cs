using System.Resources;
using Microsoft.Extensions.DependencyInjection;
using Vipl.BookProof.Modules;
using Vipl.BookProof.Ribbon;
using Vipl.BookProof.Workspaces.Edit.Localization;

namespace Vipl.BookProof.Workspaces.Edit;

/// <summary>Contributes the default editing ribbon and the legacy editing layout.</summary>
public sealed class EditWorkspaceModule : IBookProofModule, ILocalizedModule
{
    public ModuleDescriptor Descriptor { get; } = new( new( "workspace.edit" ) );

    public ResourceManager Texts => EditWorkspaceText.Resources;

    public void Register( IServiceCollection services )
    {
        services.AddSingleton( WorkspaceCatalog.LegacyLayout( WorkMode.Edit ) );
        services.AddSingleton<WorkspaceRibbonFactory>( EditRibbon.Home );
        services.AddSingleton<WorkspaceRibbonFactory>( EditRibbon.Styles );
        services.AddSingleton<WorkspaceRibbonFactory>( EditRibbon.Design );
        services.AddSingleton<WorkspaceRibbonFactory>( EditRibbon.Insert );
    }
}
