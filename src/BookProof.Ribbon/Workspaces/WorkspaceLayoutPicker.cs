using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.VisualTree;
using Vipl.BookProof.Ribbon.Rendering;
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
    GalleryActions Rows { get; }
    CustomWorkspace? Custom { get; }
    IEnumerable<( WorkspaceKind Kind, string Command, string Icon )> BuiltIn { get; }
    IEnumerable<CustomWorkspace> Templates { get; }
    IEnumerable<CustomWorkspace> Kept { get; }
    IEnumerable<NamedWorkspaceLayout> Saved { get; }
    IEnumerable<( string Command, string Title, string Icon )> Actions { get; }

    bool Available( WorkspaceKind kind );

    bool Available( WorkspaceLayoutKind kind );

    string Title( WorkspaceKind kind );

    string Title( WorkspaceLayoutKind kind );
}

/// <summary>The workspace and layout gallery uses the same ordering and selection model at every header width.</summary>
public sealed class WorkspaceLayoutPicker( Control owner, ILayoutPickerHost host, Func<string, string> text, string shortcut )
{
    public const string TemplatePrefix = "workspace-template:";
    public const string CustomWorkspacePrefix = "workspace-custom:";
    public const string NamedLayoutPrefix = "layout-named:";
    private const int WorkspaceChoiceColumns = 2;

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
        picker.AttachedToVisualTree += ( _, _ ) =>
        {
            Refresh();
            owner.AddHandler( InputElement.KeyDownEvent, OpenPicker, RoutingStrategies.Tunnel );
        };
        picker.DetachedFromVisualTree += ( _, _ ) => owner.RemoveHandler( InputElement.KeyDownEvent, OpenPicker );
        Refresh();
        return picker;

        void OpenPicker( object? sender, KeyEventArgs e )
        {
            if ( e is not { Key: Key.W, KeyModifiers: KeyModifiers.Alt } || !picker.IsEffectivelyVisible || !picker.IsEffectivelyEnabled )
                return;

            e.Handled = true;
            if ( !panel.IsOpen )
            {
                picker.Focus( NavigationMethod.Tab );
                panel.ShowAt( picker );
            }
        }
    }

    /// <summary>The picker's workspace section: the built-in workspaces, then installed templates and kept ones, with the open one marked.</summary>
    private UniformGrid WorkspaceChoices( Flyout flyout )
    {
        var grid = new UniformGrid
        {
            Columns = WorkspaceChoiceColumns
        };
        foreach ( var ( kind, command, icon ) in host.BuiltIn )
        {
            var row = WorkspaceChoice( command, host.Title( kind ), icon, flyout );
            row.Name = "StudioWorkspace" + kind;
            row.Classes.Set( StudioClasses.Selected, host.Custom is null && kind == host.Workspace );
            grid.Children.Add( row );
        }

        var templateSelected = false;
        foreach ( var template in host.Templates )
        {
            var selected = ReferenceEquals( template, host.Custom );
            templateSelected |= selected;
            AddChoice( template, TemplatePrefix, selected );
        }
        foreach ( var kept in host.Kept )
        {
            AddChoice( kept, CustomWorkspacePrefix, !templateSelected && kept.Id == host.Custom?.Id );
        }
        return grid;

        void AddChoice( CustomWorkspace workspace, string prefix, bool selected )
        {
            var row = WorkspaceChoice( prefix + workspace.Id, workspace.Name, "panels", flyout );
            row.Classes.Add( StudioClasses.Markers.CustomWorkspace );
            row.Classes.Set( StudioClasses.Selected, selected );
            row.IsEnabled = host.Available( workspace.Base );
            ToolTip.SetTip( row, ControlsText.Format( ControlsText.TwoPartDetail, workspace.Name, host.Title( workspace.Base ) ) );
            grid.Children.Add( row );
        }
    }

    private Button WorkspaceChoice( string command, string title, string icon, Flyout flyout )
    {
        var label = Text( title );
        label.TextWrapping = TextWrapping.Wrap;
        var content = new Grid
        {
            ColumnDefinitions = new( "Auto,*" ),
            ColumnSpacing = StudioLayout.Number( "Panel.InlineGap", owner ),
            Children = { Glyph( icon ), At( label, 0, 1 ) }
        };
        var row = host.Rows.Create( command, title, flyout, content );
        row.Classes.AddRange( [ StudioClasses.LayoutChoice, StudioClasses.Markers.WorkspaceChoice ] );
        return row;
    }

    private StackPanel LayoutPickerPanel( Flyout flyout )
    {
        var active = host.Active;
        var layouts = new StackPanel();
        foreach ( var choice in WorkspaceLayoutChoice.All )
        {
            var current = choice == active;
            var title = text( choice.TitleKey );
            var row = host.Rows.Create( choice.Id,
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
        foreach ( var saved in host.Saved )
        {
            var row = host.Rows.Create( NamedLayoutPrefix + saved.Name, saved.Name, "panels", flyout );
            row.IsEnabled = host.Available( saved.Kind );
            ToolTip.SetTip( row, ControlsText.Format( ControlsText.TwoPartDetail, saved.Name, host.Title( saved.Kind ) ) );
            row.Classes.AddRange( [ StudioClasses.LayoutChoice, StudioClasses.Markers.SavedLayout ] );
            layouts.Children.Add( row );
        }

        var actions = new StackPanel();
        foreach ( var ( command, title, icon ) in host.Actions )
        {
            actions.Children.Add( host.Rows.Create( command, title, icon, flyout ) );
        }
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
                WorkspaceChoices( flyout ),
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
        _layoutName.Text = host.Custom?.Name ?? ( workspace is WorkspaceKind.Edit or WorkspaceKind.Compare ? layout : host.WorkspaceTitle );
        if ( _layoutName.GetVisualAncestors().OfType<Button>().FirstOrDefault() is { } picker )
        {
            Explain( picker, ControlsText.Format( text( "WorkspacePickerHelp" ), host.WorkspaceTitle, layout, shortcut ) );
        }
    }
}
