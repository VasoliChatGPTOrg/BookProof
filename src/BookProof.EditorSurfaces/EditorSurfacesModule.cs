using Avalonia.Styling;
using Microsoft.Extensions.DependencyInjection;
using Vipl.BookProof.EditorSurfaces.Themes;

namespace Vipl.BookProof.EditorSurfaces;

/// <summary>The panes that show and edit a document in Code and in Design; a host adds their looks with this module.</summary>
public sealed class EditorSurfacesModule : IBookProofModule, IStyledModule
{
    public ModuleDescriptor Descriptor { get; } = new( new( "editor-surfaces" ) );

    public Styles CreateStyles() => new EditorSurfacesLayout();

    public void Register( IServiceCollection services )
    {
        // The workspace creates the panes for its own book and layout, so there is no service to share.
    }
}
