using Avalonia.Input;
using Avalonia.Interactivity;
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

    IReadOnlyList<string> Samples { get; }

    Task OpenSampleAsync( string name );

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
        var help = host.Command( "command-search", ShellText.SearchCommands, "search", false );
        help.Classes.Add( StudioClasses.ApplicationCommand );
        help.Click += ( _, _ ) => _applicationMenu.Hide();
        actions.Children.Add( PropertySection( ShellText.BookHelp ) );
        actions.Children.Add( help );
        IInputElement? previousFocus = null;
        _applicationMenu.Opening += ( _, _ ) =>
        {
            previousFocus = TopLevel.GetTopLevel( trigger )?.FocusManager?.GetFocusedElement();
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
        columns.AddHandler( InputElement.KeyDownEvent,
            ( _, e ) =>
        {
            if ( e.Key != Key.Escape )
                return;
            e.Handled = true;
            var target = previousFocus;
            _applicationMenu.Hide();
            if ( target?.Focus() != true )
            {
                trigger.Focus();
            }
        },
            RoutingStrategies.Tunnel );
        _applicationMenu.Closed += ( _, _ ) => previousFocus = null;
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
            var matches = entries.Where( item => item.Path.Contains( query, StringComparison.OrdinalIgnoreCase ) );
            AddRecentSection( recent, ShellText.RecentProjects, matches.Where( item => item.Kind == RecentFileKind.Project ), !filtered, Reload );
            AddRecentSection( recent, ShellText.RecentFiles, matches.Where( item => item.Kind != RecentFileKind.Project ), !filtered, Reload );
            AddSamples( recent, query );
        }

        void Reload()
        {
            entries = recentFiles.Read();
            Refresh();
        }
    }

    private void AddSamples( Panel recent, string query )
    {
        var samples = new StackPanel();
        foreach ( var name in host.Samples.Where( name => name.Contains( query, StringComparison.OrdinalIgnoreCase ) ) )
        {
            var button = new Button
            {
                Content = Row( Glyph( "book" ), ChromeText( name, StudioClasses.Strong ) ),
                Classes = { StudioClasses.Command, StudioClasses.ApplicationRecentItem }
            };
            Describe( button, name );
            button.Click += ( _, _ ) =>
            {
                _applicationMenu.Hide();
                host.Start( SampleCommand( name ) );
            };
            samples.Children.Add( button );
        }

        if ( samples.Children.Count == 0 )
            return;
        recent.Children.Add( Text( ShellText.BookSamples, StudioClasses.ApplicationRecentTitle ) );
        recent.Children.Add( samples );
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
        for ( var index = 0; index < items.Length; index ++ )
        {
            var entry = items[ index ];
            var role = entry.Kind switch
            {
                RecentFileKind.Project => ShellText.BookProofProject,
                RecentFileKind.Original => ControlsText.Original,
                RecentFileKind.Revision => ControlsText.Revision,
                _ => ShellText.OpenOriginalPDF
            };
            var name = new StackPanel
            {
                Children =
                {
                    ChromeText( Path.GetFileNameWithoutExtension( entry.Path ), StudioClasses.Strong ),
                    ChromeText( ControlsText.Format( ControlsText.TwoPartDetail, role, Path.GetFileName( entry.Path ) ), StudioClasses.Muted )
                }
            };
            var button = new Button
            {
                Content = new Grid
                {
                    ColumnDefinitions = new( "Auto,*,Auto" ),
                    Children =
                    {
                        Glyph( entry.Pinned ? "pin" : entry.Kind == RecentFileKind.Project ? "document" : "book" ),
                        At( name, 0, 1 ),
                        At( Glyph( "chevron-right" ), 0, 2 )
                    }
                },
                Classes = { StudioClasses.Command, StudioClasses.ApplicationRecentItem }
            };
            button.ContextMenu = RecentOptions( items, index, reorder, reload );
            Describe( button, entry.Path, ControlsText.Format( ControlsText.TwoPartDetail, role, entry.Path ) );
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
        var entry = items[ index ];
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
                IsEnabled = reorder && target >= 0 && target < items.Length && items[ target ].Pinned == entry.Pinned
            };
            move.Click += ( _, _ ) =>
            {
                recentFiles.Move( entry, items[ target ] );
                reload();
            };
            menu.Items.Add( move );
        }
    }

    /// <summary>Opens the menu at its button, and a recent file by the kind it was opened as.</summary>
    public void Register( CommandRouter router, Func<RecentWorkspaceFile, Task> open )
    {
        router.Register( Command, () => _applicationMenu.ShowAt( _trigger! ) );
        router.RegisterPrefix( "sample:", id => host.Samples.FirstOrDefault( sample => SampleCommand( sample ) == id ) is { } name
            ? host.OpenSampleAsync( name )
            : Task.CompletedTask );
        router.RegisterPrefix( "recent:",
            async id =>
        {
            var entry = recentFiles.Read().FirstOrDefault( item => RecentCommand( item ) == id );
            if ( entry is null )
                return;
            await open( entry );
        } );
    }

    private static string SampleCommand( string name ) => $"sample:{name}";

    private static string RecentCommand( RecentWorkspaceFile entry ) => $"recent:{entry.Kind}:{entry.Path}";
}
