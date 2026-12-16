using System.Globalization;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.VisualTree;
using Vipl.BookProof.Core;
using Vipl.BookProof.UI.Controls;
using Vipl.BookProof.UI.Localization;
using Vipl.BookProof.UI.Themes;
using static Vipl.BookProof.UI.Controls.StudioControls;

namespace Vipl.BookProof.Ribbon.Workspaces;

public interface ILayoutPickerHost
{
    WorkspaceLayoutChoice Active { get; }
    WorkspaceKind Workspace { get; }
    string WorkspaceTitle { get; }
    string? CustomName { get; }

    Control WorkspaceChoices( Flyout flyout );

    Control Actions( Flyout flyout );

    Button Choice( string id, string title, Flyout flyout, Control content );

    IEnumerable<Button> SavedLayouts( Flyout flyout );
}

/// <summary>The workspace and layout gallery uses the same ordering and selection model at every header width.</summary>
public sealed class WorkspaceLayoutPicker( Control owner, ILayoutPickerHost host, Func<string, string> text )
{
    private readonly TextBlock _layoutName = ChromeText( "" );

    /// <summary>
    /// The header's workspace layout picker: the active layout's name beside its icon. Its panel lists every layout with
    /// a schematic and marks the current one, followed by Save, Manage, Reset and Maximize editor. A narrow header keeps
    /// the icon and the chevron.
    /// </summary>
    public Button Create()
    {
        var panel = new Flyout
        {
            Placement = PlacementMode.BottomEdgeAlignedRight,
            FlyoutPresenterClasses = { StudioClasses.GalleryFlyout }
        };
        panel.Opening += ( _, _ ) => panel.Content = LayoutPickerPanel( panel );
        panel.Closed += ( _, _ ) => panel.Content = null;
        var picker = new Button
        {
            Content = Row( Glyph( "layout" ), _layoutName, Glyph( "chevron-down" ) ),
            Flyout = panel,
            Classes = { StudioClasses.Outline, StudioClasses.LayoutPicker }
        };
        Describe( picker, text( "RibbonLayoutPreset" ) );
        Refresh();
        return picker;
    }

    private StackPanel LayoutPickerPanel( Flyout flyout )
    {
        var active = host.Active;
        var layouts = new StackPanel();
        foreach ( var choice in WorkspaceLayoutChoice.All )
        {
            var current = choice == active;
            var title = text( choice.TitleKey );
            var row = host.Choice( choice.Id,
                title,
                flyout,
                new Grid
                {
                    ColumnDefinitions = new( "Auto,*,Auto" ),
                    Children =
                    {
                        LayoutSchematic( choice ),
                        At( Text( title ), 0, 1 ),
                        At( new Border
                    {
                        Child = Glyph( "accept" ),
                        IsVisible = current
                    }, 0, 2 )
                    }
                } );
            row.Classes.Add( StudioClasses.LayoutChoice );
            row.Classes.Set( StudioClasses.Selected, current );
            layouts.Children.Add( row );
        }

        // Layouts the person saved follow the built-in ones; they are told apart by a plain panel glyph instead of a schematic.
        foreach ( var row in host.SavedLayouts( flyout ) )
        {
            row.Classes.AddRange( [ StudioClasses.LayoutChoice, StudioClasses.Markers.SavedLayout ] );
            layouts.Children.Add( row );
        }

        var actions = host.Actions( flyout );
        // Reserve the gallery inset inside and outside the flyout on narrow screens.
        var inset = StudioLayout.Metric<Thickness>( "StyleGallery.Expanded.Padding", owner );
        return new StackPanel
        {
            MaxWidth = Math.Max( 0, owner.Bounds.Width - 2 * ( inset.Left + inset.Right ) ),
            Classes = { StudioClasses.LayoutPanel },
            Children =
            {
                new StackPanel
                {
                    Classes = { StudioClasses.GalleryHeader },
                    Children =
                    {
                        Text( text( "Workspaces" ), StudioClasses.Strong ),
                        Text( ControlsText.Format( text( "CurrentWorkspaceFormat" ), host.WorkspaceTitle ), StudioClasses.Muted )
                    }
                },
                host.WorkspaceChoices( flyout ),
                new StackPanel
                {
                    Classes = { StudioClasses.GalleryHeader },
                    Children =
                    {
                        Text( text( "WorkspaceLayouts" ), StudioClasses.Strong ),
                        Text( string.Format( CultureInfo.CurrentCulture, text( "CurrentLayoutFormat" ), text( active.TitleKey ) ), StudioClasses.Muted )
                    }
                },
                layouts,
                new Border
                {
                    Classes = { StudioClasses.GalleryFooter },
                    Child = actions
                }
            }
        };
    }

    /// <summary>A small drawing of a layout: the header strip, then the navigator, editors and inspector over the tools.</summary>
    private static Border LayoutSchematic( WorkspaceLayoutChoice choice )
    {
        var columns = new List<string>();
        var middle = new Grid();

        if ( choice.Navigator )
        {
            Place( "panel", "Auto" );
        }
        for ( var editor = 0; editor < choice.Editors; editor ++ )
        {
            Place( "editor", "*" );
        }
        if ( choice.Inspector )
        {
            Place( "panel", "Auto" );
        }
        middle.ColumnDefinitions = new( string.Join( ',', columns ) );

        var drawing = new Grid
        {
            RowDefinitions = new( choice.Bottom ? "Auto,*,Auto" : "Auto,*" ),
            Children = { Block( "header" ), At( middle, 1 ) }
        };
        if ( choice.Bottom )
        {
            drawing.Children.Add( At( Block( "tools" ), 2 ) );
        }
        return new Border
        {
            Child = drawing,
            Classes = { StudioClasses.LayoutSchematic }
        };

        static Border Block( string kind ) => new()
        {
            Classes = { StudioClasses.Prefixes.LayoutSchematicKind + kind }
        };

        void Place( string kind, string width )
        {
            columns.Add( width );
            middle.Children.Add( At( Block( kind ), 0, columns.Count - 1 ) );
        }
    }

    public void Refresh()
    {
        var layout = text( host.Active.TitleKey );
        var workspace = host.Workspace;
        // Edit and Compare are told apart by their layouts; every other workspace is named itself.
        _layoutName.Text = host.CustomName ?? ( workspace is WorkspaceKind.Edit or WorkspaceKind.Compare ? layout : host.WorkspaceTitle );
        if ( _layoutName.GetVisualAncestors().OfType<Button>().FirstOrDefault() is { } picker )
        {
            AutomationProperties.SetHelpText( picker, ControlsText.Format( text( "WorkspacePickerHelp" ), host.WorkspaceTitle, layout ) );
        }
    }
}
