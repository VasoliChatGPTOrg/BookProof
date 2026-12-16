using Avalonia.Input;
using Vipl.BookProof.Formatting.Localization;
using Vipl.BookProof.Ribbon;

namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    /// <summary>
    /// A group of commands in the Design text menu. A group with a caption opens as a submenu. A group with a target
    /// rule is shown only while the rule holds for what was clicked, so a paragraph does not offer table, image,
    /// proofing or review actions that have no target there; a group without one is always shown.
    /// </summary>
    private sealed record ContextCommandGroup( string? Caption, Func<bool>? HasTarget, params string[] Commands );

    private static KeyGesture MenuGesture( CommandShortcut shortcut ) => new( shortcut.Key,
        ( shortcut.Modifiers.HasFlag( ShortcutKeys.Command ) ? ShortcutConvention.Current.CommandKey : KeyModifiers.None )
        | ( shortcut.Modifiers.HasFlag( ShortcutKeys.Shift ) ? KeyModifiers.Shift : KeyModifiers.None )
        | ( shortcut.Modifiers.HasFlag( ShortcutKeys.Alt ) ? KeyModifiers.Alt : KeyModifiers.None ) );

    private bool AnyAvailable( params string[] commands ) => commands.Any( id => CommandUnavailable( id ) is null );

    private ContextCommandGroup[] DesignContextGroups() =>
    [
        new( null, null, "bold", "italic", "underline", "clear-formatting" ),
        new( ControlsText.Paragraph, null, "paragraph-properties", "list", "ordered-list", "indent-list", "outdent-list" ),
        new( FormattingText.Styles, null, "update-style-from-selection", "new-style", "modify-style" ),
        new( null, null, [ "element-language", .. StudioCommandCatalog.On( StudioCommandSurface.DesignText ).Select( command => command.Id ),
            "insert-link", "insert-footnote", "element-attributes" ] ),
        new( UiText.Table, () => ContextUnavailable( StudioRibbonTab.Table ) is null,
            "table-row-above", "table-row-below", "table-column-before", "table-column-after", "table-delete-row", "table-delete-column", "table-merge-cells", "table-split-cell", "table-caption" ),
        new( UiText.Image, () => AnyAvailable( "image-align", "replace-resource" ), "image-align", "replace-resource" ),
        new( null, () => AnyAvailable( "footnote-remove" ), "footnote-remove" ),
        // Adding a word is always possible, so the finding itself decides whether the proofing actions belong here.
        new( UiText.Proofing, () => AnyAvailable( "ignore-once" ), "replace-proof-issue", "ignore-once", "ignore-all", "add-project-word" ),
        new( ControlsText.Review, () => AnyAvailable( "accept", "restore", "skip-change", "mark-unresolved" ), "accept", "restore", "skip-change", "mark-unresolved" ),
        new( null, null, "view-code" )
    ];

    /// <summary>
    /// Adds the target-aware command groups to a Design text menu and returns the action that shows their state for the
    /// present target. The commands are the ribbon's own, with their names and shortcuts; the menu only chooses which
    /// of them belong beside the clicked text.
    /// </summary>
    private Action AddDesignContextCommands( ContextMenu menu, Action activate )
    {
        var groups = new List<( ContextCommandGroup Group, Separator Divider, MenuItem? Submenu, List<( MenuItem Item, string Id )> Items )>();
        foreach ( var group in DesignContextGroups() )
        {
            var divider = new Separator();
            menu.Items.Add( divider );
            var submenu = group.Caption is null ? null : new MenuItem
            {
                Header = group.Caption
            };
            if ( submenu is not null )
            {
                menu.Items.Add( submenu );
            }

            var items = new List<( MenuItem, string )>();
            foreach ( var id in group.Commands )
            {
                var definition = StudioCommandCatalog.Definitions.Single( entry => entry.Id == id );
                var item = new MenuItem
                {
                    Header = definition.Title,
                    Tag = id,
                    InputGesture = definition.Shortcut is { Scope: ShortcutScope.Workspace } shortcut ? MenuGesture( shortcut ) : null
                };
                item.Click += ( _, _ ) => Events.Start( async () =>
                {
                    activate();
                    await ExecuteAsync( id );
                } );
                ( submenu?.Items ?? menu.Items ).Add( item );
                items.Add( ( item, id ) );
            }

            groups.Add( ( group, divider, submenu, items ) );
        }

        return () =>
        {
            foreach ( var ( group, divider, submenu, items ) in groups )
            {
                foreach ( var ( item, id ) in items )
                {
                    item.IsEnabled = CommandUnavailable( id ) is null;
                }

                // A group without its target is absent; a general one stays, with the commands that do not apply disabled.
                var shown = group.HasTarget?.Invoke() ?? true;
                divider.IsVisible = shown;
                submenu?.IsVisible = shown;
                if ( submenu is not null )
                    continue;
                foreach ( var ( item, _ ) in items )
                {
                    item.IsVisible = shown;
                }
            }
        };
    }
}
