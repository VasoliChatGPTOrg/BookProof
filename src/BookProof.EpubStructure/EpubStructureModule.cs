using System.Resources;
using Avalonia.Styling;
using Microsoft.Extensions.DependencyInjection;
using Vipl.BookProof.EpubStructure.Themes;
using Vipl.BookProof.Ribbon;
using Vipl.BookProof.WorkspaceModel;

namespace Vipl.BookProof.EpubStructure;

/// <summary>Each view binds its file operations to the revision that opened the naming dialog.</summary>
public sealed class EpubStructureModule : IBookProofModule, ILocalizedModule, IStyledModule
{
    /// <summary>The docked pane of the book's contents, reading order and files (#463).</summary>
    public const string StructurePane = "module-structure";

    public ModuleDescriptor Descriptor { get; } = new( new( "epub-structure" ) );

    public ResourceManager Texts => EpubStructureText.Resources;

    public Styles CreateStyles() => new EpubStructureLayout();

    public void Register( IServiceCollection services )
    {
        services.AddScoped<ISessionParticipant<EditingSession>, EpubStructureSession>();
        services.AddSingleton<PanelDefinition>( new PanelDefinition<StructurePanel, Control>( StructurePane, () => EpubStructureText.StructurePane,
            panel => new( panel.Content, _ => panel.Refresh() ) )
        {
            DefaultRegion = ToolDockRegion.Bottom,
            MinimumHeight = "StructurePane.MinimumHeight"
        } );
    }
}
