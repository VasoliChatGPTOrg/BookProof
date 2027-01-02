using Avalonia.Input;
using Avalonia.Interactivity;
using Vipl.BookProof.Core;
using Vipl.BookProof.Ribbon;
using Vipl.BookProof.Shell.Preferences;
using Vipl.BookProof.Shell.Routing;

namespace Vipl.BookProof.Shell.Panels;

public interface IQuickAccessHost
{
    CommandDefinition Definition( string id );

    Button Command( string id, string label, string? icon, bool primary );

    Button Icon( string id, string label, string icon );

    Button Settings( string title );

    bool Enabled( string id );

    void Start( string id );
}

/// <summary>The application menu rechecks commands and refreshes recent files on each opening.</summary>
public sealed class QuickAccessMenu( IQuickAccessHost host, RecentWorkspaceFiles recentFiles )
{
    internal const string Command = "application-menu";

    private Button? _trigger;

    private readonly Flyout _applicationMenu = new()
    {
        Placement = PlacementMode.BottomEdgeAlignedLeft,
        FlyoutPresenterClasses = { StudioClasses.GalleryFlyout }
    };

    /// <summary>
    /// Quick access commands that a phone leaves to their other places (#573): Redo in the History panel and command
    /// search, Save in the application menu; both keep their shortcuts.
    /// </summary>
    public IReadOnlyList<Control> Secondary { get; private set; } = [];

    public StackPanel Attach( InputElement owner, Button trigger, Control mark, IApplicationMenu menu )
    {
        _trigger = trigger;
        trigger.Content = Row( mark, Glyph( "chevron-down" ) );
        var actions = new StackPanel
        {
            Classes = { StudioClasses.ApplicationCommands }
        };
        foreach ( var section in menu.Sections )
        {
            actions.Children.Add( PropertySection( section.Caption() ) );
            foreach ( var placement in menu.Commands( section.Id ) )
            {
                actions.Children.Add( placement.Command == ApplicationMenuSection.Settings
                    ? host.Settings( placement.Label() )
                    : ApplicationMenuCommand( placement.Command, placement.Label() ) );
            }
        }

        var recent = new StackPanel
        {
            Classes = { StudioClasses.ApplicationRecent }
        };
        var showRecent = PrepareRecentList( recent );
        _applicationMenu.Opening += ( _, _ ) =>
        {
            foreach ( var action in actions.Children.OfType<Button>() )
            {
                if ( action.Tag is string id )
                {
                    action.IsEnabled = host.Enabled( id );
                }
            }
            showRecent();
        };
        var columns = new Grid
        {
            ColumnDefinitions = new( "Auto,Auto,*" ),
            Classes = { StudioClasses.ApplicationMenu },
            Children =
            {
                actions,
                At( new Border
                {
                    Classes = { StudioClasses.ApplicationDivider }
                }, 0, 1 ),
                At( recent, 0, 2 )
            }
        };
        _applicationMenu.Content = new ScrollViewer
        {
            Content = columns
        };
        owner.AddHandler( InputElement.KeyDownEvent, OnKeyDown, RoutingStrategies.Tunnel );
        Secondary = [ host.Icon( "redo", ShellText.Redo, "redo" ), host.Icon( "save", ShellText.SaveProject, "save" ) ];
        return Row( [ trigger, host.Icon( "undo", ShellText.Undo, "undo" ), .. Secondary ] );
    }

    private Action PrepareRecentList( StackPanel recent )
    {
        var search = new TextBox
        {
            PlaceholderText = ShellText.SearchRecentItems
        };
        Describe( search, ShellText.SearchRecentItems );
        recent.Children.Add( search );
        RecentWorkspaceFile[] entries = [];
        search.TextChanged += ( _, _ ) => Refresh();
        return () =>
        {
            search.Text = "";
            Reload();
        };

        void Refresh()
        {
            while ( recent.Children.Count > 1 )
            {
                recent.Children.RemoveAt( recent.Children.Count - 1 );
            }
            var query = search.Text?.Trim() ?? "";
            var filtered = query.Length > 0;
            var matches = entries.Where( item => !filtered || item.Path.Contains( query, StringComparison.OrdinalIgnoreCase ) );
            AddRecentSection( recent, ShellText.RecentProjects, matches.Where( item => item.Kind == RecentFileKind.Project ), !filtered, Reload );
            AddRecentSection( recent, ShellText.RecentFiles, matches.Where( item => item.Kind != RecentFileKind.Project ), !filtered, Reload );
        }

        void Reload()
        {
            entries = recentFiles.Read();
            Refresh();
        }
    }

    private void OnKeyDown( object? sender, KeyEventArgs e )
    {
        if ( e is not { Key: Key.F, KeyModifiers: KeyModifiers.Alt } )
            return;
        e.Handled = true;
        host.Start( Command );
    }

    /// <summary>A menu row: the command's icon and name, and its shortcut at the right edge when it has one.</summary>
    private Button ApplicationMenuCommand( string id, string label )
    {
        var definition = host.Definition( id );
        // Export remains the emphasized action of the menu.
        var button = host.Command( id, label, definition.Icon, primary: id == "export" );
        button.Classes.Add( StudioClasses.ApplicationCommand );
        if ( definition.Shortcut?.ToString() is { Length: > 0 } shortcut )
        {
            // The icon and name leave the button before they join the row that also holds the shortcut.
            var name = ( Control ) button.Content!;
            button.Content = null;
            button.Content = new Grid
            {
                ColumnDefinitions = new( "*,Auto" ),
                Children =
                {
                    name, At( Text( shortcut, StudioClasses.Muted ), 0, 1 )
                }
            };
        }

        button.Click += ( _, _ ) => _applicationMenu.Hide();
        return button;
    }

    private void AddRecentSection( Panel panel, string label, IEnumerable<RecentWorkspaceFile> entries, bool reorder, Action reload )
    {
        panel.Children.Add( Text( label, StudioClasses.ApplicationRecentTitle ) );
        var items = entries.ToArray();
        if ( items.Length == 0 )
        {
            panel.Children.Add( Text( ShellText.NoRecentFiles, StudioClasses.Muted ) );
        }
        for ( var index = 0; index < items.Length; index++ )
        {
            var entry = items[index];
            var project = entry.Kind == RecentFileKind.Project;
            var name = new StackPanel
            {
                Children =
                {
                    ChromeText( Path.GetFileNameWithoutExtension( entry.Path ), StudioClasses.Strong ),
                    ChromeText( project ? ShellText.BookProofProject : Path.GetFileName( entry.Path ), StudioClasses.Muted )
                }
            };
            var button = new Button
            {
                Content = new Grid
                {
                    ColumnDefinitions = new( "Auto,*,Auto" ),
                    Children =
                    {
                        Glyph( entry.Pinned ? "pin" : project ? "document" : "book" ), At( name, 0, 1 ), At( Glyph( "chevron-right" ), 0, 2 )
                    }
                },
                Classes = { StudioClasses.Command, StudioClasses.ApplicationRecentItem }
            };
            button.ContextMenu = RecentOptions( items, index, reorder, reload );
            Describe( button, entry.Path );
            button.Click += ( _, _ ) =>
            {
                _applicationMenu.Hide();
                host.Start( RecentCommand( entry ) );
            };
            panel.Children.Add( button );
        }
    }

    private ContextMenu RecentOptions( RecentWorkspaceFile[] items, int index, bool reorder, Action reload )
    {
        var entry = items[index];
        var menu = new ContextMenu();
        var pin = new MenuItem
        {
            Header = entry.Pinned ? ShellText.Unpin : ShellText.Pin
        };
        pin.Click += ( _, _ ) =>
        {
            recentFiles.TogglePin( entry );
            reload();
        };
        menu.Items.Add( pin );
        AddMove( ShellText.MoveRecentUp, index - 1 );
        AddMove( ShellText.MoveRecentDown, index + 1 );
        return menu;

        void AddMove( string title, int target )
        {
            var move = new MenuItem
            {
                Header = title,
                IsEnabled = reorder && target >= 0 && target < items.Length && items[target].Pinned == entry.Pinned
            };
            move.Click += ( _, _ ) =>
            {
                recentFiles.Move( entry, items[target] );
                reload();
            };
            menu.Items.Add( move );
        }
    }

    /// <summary>Opens the menu at its button, and a recent file by the kind it was opened as.</summary>
    public void Register( CommandRouter router, Func<string, Task> project, Func<string, Task> pdf, Func<BookSide, string, Task> book )
    {
        router.Register( Command, () => _applicationMenu.ShowAt( _trigger! ) );
        router.RegisterPrefix( "recent:",
            async id =>
        {
            var entry = recentFiles.Read().FirstOrDefault( item => RecentCommand( item ) == id );
            if ( entry is null )
                return;
            await ( entry.Kind switch
            {
                RecentFileKind.Project => project( entry.Path ),
                RecentFileKind.Pdf => pdf( entry.Path ),
                RecentFileKind.Original => book( BookSide.Original, entry.Path ),
                RecentFileKind.Revision => book( BookSide.Revision, entry.Path ),
                _ => throw new ArgumentOutOfRangeException( nameof( id ) )
            } );
        } );
    }

    private static string RecentCommand( RecentWorkspaceFile entry ) => $"recent:{entry.Kind}:{entry.Path}";
}
