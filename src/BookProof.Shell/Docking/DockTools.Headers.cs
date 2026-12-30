using Avalonia.Controls.Primitives;
using static Vipl.BookProof.WorkspaceModel.WorkspaceDockingState;

namespace Vipl.BookProof.Shell.Docking;

public sealed partial class DockTools<TWindow> where TWindow : ContentControl, IFloatingTool
{
    private readonly List<Action> _dockHeaderUpdates = [];

    private static string ToolIcon( string id ) => id switch
    {
        BookPane => "tree",
        ChangesPane => "compare",
        InspectorPane => "inspector",
        ValidationPane => "validation",
        FindPane => "search",
        "styles" => "layers",
        "issues" => "warning",
        "bookmarks" => "bookmark",
        "source" => "code",
        "dictionaries" => "dictionary",
        "history" => "history",
        "notes" => "footnote",
        "publication" => "export-epub",
        "automation" => "skip",
        _ => "panels"
    };

    /// <summary>
    /// A side region under its header: the selected panel's icon and name, then Pin, the panel's docking options and
    /// Hide. The header follows the region's selection and disappears with its last panel.
    /// </summary>
    public Grid Frame( DockRegion region, TabControl tabs )
    {
        var icon = new ContentControl();
        var title = ChromeText( "", StudioClasses.Strong );
        var pin = new ToggleButton
        {
            Content = Glyph( "pin" ),
            Classes =
            {
                StudioClasses.CommandSurface, StudioClasses.Command, StudioClasses.IconCommand, StudioClasses.DockAction
            }
        };
        Describe( pin, ShellText.PinPanel );
        var options = HeaderAction( "more", ShellText.PanelOptions );
        var hide = HeaderAction( "close", ShellText.HidePanel );
        var header = RegisterControl( names,
            $"Studio{region}DockHeader",
            new Grid
            {
                ColumnDefinitions = new( "Auto,*,Auto" ),
                Classes = { StudioClasses.DockHeader },
                Children =
                {
                    icon, At( title, 0, 1 ), At( Row( pin, options, hide ), 0, 2 )
                }
            } );

        // The Inspector's region closes through its command, so the command's own button is this one.
        if ( region == DockRegion.Right )
        {
            host.Track( "hide-inspector", hide );
        }

        pin.Click += ( _, _ ) =>
        {
            if ( Selected() is { } id )
            {
                Layout!.Pin( id, !Layout.IsPinned( id ) );
            }
        };
        options.Click += ( _, _ ) =>
        {
            if ( Selected() is { } id )
            {
                Layout!.OpenPaneMenu( id, options );
            }
        };
        hide.Click += ( _, _ ) => events.Start( async () =>
        {
            if ( Selected() is not { } id )
                return;
            if ( id == InspectorPane )
            {
                await host.ExecuteAsync( "hide-inspector" );
                return;
            }
            Layout!.Hide( id );
        } );

        _dockHeaderUpdates.Add( Update );
        tabs.SelectionChanged += ( _, _ ) => Update();

        var frame = new Grid
        {
            RowDefinitions = new( "Auto,*" ),
            Children = { header }
        };
        Place( frame, tabs, 1 );
        return frame;

        string? Selected() => Layout?.SelectedId( region );

        void Update()
        {
            var id = Selected();
            header.IsVisible = id is not null;
            if ( id is null )
                return;
            icon.Content = Glyph( ToolIcon( id ) );
            // A narrow panel cuts its name.
            title.Text = host.ToolTitle( id );
            ToolTip.SetTip( title, title.Text );
            pin.IsChecked = Layout!.IsPinned( id );
        }
    }

    private static Button HeaderAction( string icon, string title )
    {
        var button = new Button
        {
            Content = Glyph( icon ),
            Classes = { StudioClasses.Command, StudioClasses.IconCommand, StudioClasses.DockAction }
        };
        Describe( button, title );
        return button;
    }

    private void UpdateDockHeaders()
    {
        foreach ( var update in _dockHeaderUpdates )
        {
            update();
        }
    }
}
