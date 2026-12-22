using System.Resources;
using Avalonia.Styling;
using Microsoft.Extensions.DependencyInjection;
using Vipl.BookProof.Ribbon;
using Vipl.BookProof.RichContent.Themes;
using Vipl.BookProof.WorkspaceModel;

namespace Vipl.BookProof.RichContent;

/// <summary>Rich content actions and the Index pane are available in every workspace that can edit an XHTML source.</summary>
public sealed class RichContentModule : IBookProofModule, ILocalizedModule, IStyledModule, IEditorCommandSource
{
    /// <summary>The docked pane of the book's index (#467).</summary>
    public const string IndexPane = "module-index";

    public ModuleDescriptor Descriptor { get; } = new( new( "rich-content" ) );

    public IEnumerable<string> EditorContextCommands =>
    [
        .. ListCommands.Definitions.Select( command => command.Id ),
        LinkCommands.Link,
        ImageCommands.Edit,
        ApparatusCommands.Footnote,
        MarkerCommands.Page,
        .. TableCommands.Actions.Select( action => action.Id )
    ];

    public ResourceManager Texts => RichContentText.Resources;

    public Styles CreateStyles() => new RichContentLayout();

    public void Register( IServiceCollection services )
    {
        // The commands work on the selection that the workspace gives them and keep nothing between two of them.
        services.AddSingleton<PanelDefinition>( new PanelDefinition<IndexPanel, Control>( IndexPane, () => RichContentText.IndexPane,
            panel => new( panel.Content, _ => panel.Refresh() ) )
        {
            DefaultRegion = ToolDockRegion.Right
        } );
        services.AddSingleton( new PanelPlacement( IndexPane, ApparatusCommands.IndexEntry, 10 ) );
        services.AddSingleton( new PanelPlacement( IndexPane, ApparatusCommands.Index, 20 ) );
    }
}
