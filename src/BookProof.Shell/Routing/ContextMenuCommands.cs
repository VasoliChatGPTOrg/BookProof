using Avalonia.Input;

namespace Vipl.BookProof.Shell.Routing;

/// <summary>A target rule hides the whole group when the clicked text has no matching object.</summary>
public sealed record ContextCommandGroup( string? Caption, Func<bool>? HasTarget, params string[] Commands )
{
    /// <summary>Keep placement order and omit actions with no definition in this edition.</summary>
    public CommandDefinition[] Installed( IReadOnlyDictionary<string, CommandDefinition> catalog ) =>
        [ .. Commands.Select( id => catalog.GetValueOrDefault( id ) ).OfType<CommandDefinition>() ];
}

/// <summary>Present the router's captions and workspace shortcuts. The host activates the clicked surface before dispatch.</summary>
public static class ContextMenuCommands
{
    private static KeyGesture MenuGesture( CommandShortcut shortcut ) => new( shortcut.Key,
        ( shortcut.Modifiers.HasFlag( ShortcutKeys.Command ) ? ShortcutConvention.Current.CommandKey : KeyModifiers.None )
        | ( shortcut.Modifiers.HasFlag( ShortcutKeys.Shift ) ? KeyModifiers.Shift : KeyModifiers.None )
        | ( shortcut.Modifiers.HasFlag( ShortcutKeys.Alt ) ? KeyModifiers.Alt : KeyModifiers.None ) );

    /// <summary>Keep the outline refresh available in editions without EPUB editing.</summary>
    public static ContextMenu Explorer( IEnumerable<CommandDefinition> definitions, IEnumerable<( string Id, string Title )> actions,
        Action<string, Control> track )
    {
        var catalog = definitions.ToDictionary( definition => definition.Id, StringComparer.Ordinal );
        ContextMenu menu = new();
        if ( catalog.TryGetValue( PanelLayoutCommands.Refresh, out var refresh ) )
        {
            Add( refresh, ShellText.RefreshOutline );
        }

        var separate = menu.Items.Count > 0;
        foreach ( var ( id, title ) in actions )
        {
            if ( !catalog.TryGetValue( id, out var definition ) )
                continue;
            if ( separate )
            {
                menu.Items.Add( new Separator() );
                separate = false;
            }
            Add( definition, title );
        }

        return menu;

        void Add( CommandDefinition definition, string title )
        {
            MenuItem item = new()
            {
                Header = title,
                InputGesture = definition.Shortcut is { Scope: ShortcutScope.Explorer } shortcut ? MenuGesture( shortcut ) : null
            };
            track( definition.Id, item );
            menu.Items.Add( item );
        }
    }

    /// <summary>Attach the installed groups once and return the availability refresh for each opening.</summary>
    public static Action Attach( ContextMenu menu, IEnumerable<ContextCommandGroup> placements, IEnumerable<CommandDefinition> definitions,
        Func<string, string?> unavailable, Action<string> dispatch )
    {
        var catalog = definitions.ToDictionary( definition => definition.Id, StringComparer.Ordinal );
        var groups = new List<( ContextCommandGroup Group, Separator Divider, MenuItem? Submenu, List<( MenuItem Item, string Id )> Items )>();
        foreach ( var group in placements )
        {
            var included = group.Installed( catalog );
            if ( included.Length == 0 )
                continue;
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
            foreach ( var definition in included )
            {
                var id = definition.Id;
                var item = new MenuItem
                {
                    Header = definition.Title,
                    Tag = id,
                    InputGesture = definition.Shortcut is { Scope: ShortcutScope.Workspace } shortcut ? MenuGesture( shortcut ) : null
                };
                item.Click += ( _, _ ) => dispatch( id );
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
                    item.IsEnabled = unavailable( id ) is null;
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
