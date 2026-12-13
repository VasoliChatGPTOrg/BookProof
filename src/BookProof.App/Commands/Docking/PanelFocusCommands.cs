using Avalonia.Input;

namespace Vipl.BookProof.App.Commands;

/// <summary>Two groups keep the original palette order. Both bind only the declared panel IDs.</summary>
internal static class PanelFocusCommands
{
    private const string Prefix = "focus-";

    internal static ImmutableArray<CommandDefinition> Navigation => [
        new( "focus-changes", UiText.ChangesPanel, UiText.Panels ),
        new( "focus-book", UiText.BookExplorerPanel, UiText.Panels, Icon: "outline" )
    ];

    internal static ImmutableArray<CommandDefinition> Tools => [
        new( "focus-inspector", UiText.InspectorPanel, UiText.Panels, Icon: "inspector" ),
        new( "focus-correction", UiText.CorrectionPanel, UiText.Panels, Icon: "edit" ),
        new( "focus-validation", UiText.ValidationPanel, UiText.Panels, Icon: "validation" ),
        new( "focus-find", UiText.FindInEPUBPanel, UiText.Panels, new( Key.F, ShortcutKeys.Command ), Icon: "search" ),
        new( "focus-pdf-alignment", UiText.PDFAlignmentPanel, UiText.Panels, Icon: "page-anchor" )
    ];

    internal static void Register( CommandRouter router, Func<string, Task> focus )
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
