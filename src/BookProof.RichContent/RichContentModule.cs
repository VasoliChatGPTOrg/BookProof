using System.Resources;
using Avalonia.Styling;
using Microsoft.Extensions.DependencyInjection;
using Vipl.BookProof.RichContent.Themes;

namespace Vipl.BookProof.RichContent;

/// <summary>Rich content actions are available in every workspace that can edit an XHTML source.</summary>
public sealed class RichContentModule : IBookProofModule, ILocalizedModule, IStyledModule, IEditorCommandSource
{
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
    }
}
