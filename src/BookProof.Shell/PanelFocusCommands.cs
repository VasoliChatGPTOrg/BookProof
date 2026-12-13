using System.Collections.Immutable;
using Vipl.BookProof.Core;
using Vipl.BookProof.Modules;

namespace Vipl.BookProof.Shell;

/// <summary>Two groups keep the original palette order. Both bind only the declared panel IDs.</summary>
public static class PanelFocusCommands
{
    private const string Prefix = "focus-";

    public static ImmutableArray<PanelCommand> Navigation { get; } = [
        new( "focus-changes", "ChangesPanel" ),
        new( "focus-book", "BookExplorerPanel", "outline" )
    ];

    public static ImmutableArray<PanelCommand> Tools { get; } = [
        new( "focus-inspector", "InspectorPanel", "inspector" ),
        new( "focus-correction", "CorrectionPanel", "edit" ),
        new( "focus-validation", "ValidationPanel", "validation" ),
        new( "focus-find", "FindInEPUBPanel", "search", ConsoleKey.F ),
        new( "focus-pdf-alignment", "PDFAlignmentPanel", "page-anchor" )
    ];

    public static void Register<T>( CommandRegistry<T> router, Func<string, Task> focus ) where T : ICommandDeclaration
    {
        foreach ( var command in Navigation.Concat( Tools ) )
        {
            if ( DefaultPane( command.Id ) is { } pane )
            {
                router.Register( command.Id, () => focus( pane ) );
            }
        }
    }

    // Leave invalid declarations unbound so the startup catalog check reports them.
    private static string? DefaultPane( string id )
    {
        if ( !id.StartsWith( Prefix, StringComparison.Ordinal ) )
            return null;
        var pane = id[ Prefix.Length .. ];
        return WorkspaceDockingState.KnownPane( pane ) && !WorkspaceDockingState.StartsHidden( pane ) ? pane : null;
    }
}
