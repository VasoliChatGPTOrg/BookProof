using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.VisualTree;
using Vipl.BookProof.Modules;
using Vipl.BookProof.Ribbon.Localization;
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
    public const string ChooseCommand = "workspace-choose";
    private const int WorkspaceChoiceColumns = 2;

    private readonly TextBlock _workspaceName = ChromeText( "" );
    private Action? _open;

    /// <summary>The ribbon and command search open the same gallery as the header and Alt+W (#709).</summary>
    public void Register<T>( CommandRegistry<T> router ) where T : ICommandDeclaration =>
        router.Register( ChooseCommand, () => _open?.Invoke(), CommandExecutionMode.Picker );

    /// <summary>Open on tasks each time. Layouts are a separate view inside the same keyboard-accessible flyout.</summary>
    public Button Create()
    {
        var panel = new Flyout
        {
            Placement = PlacementMode.BottomEdgeAlignedRight,
            FlyoutPresenterClasses = { StudioClasses.GalleryFlyout }
        };
        panel.Opening += ( _, _ ) => panel.Content = PickerPanel( panel );
        panel.Closed += ( _, _ ) => panel.Content = null;
        var picker = new Button
        {
            Content = Row( Glyph( "layout" ), _workspaceName, Glyph( "chevron-down" ) ),
            Flyout = panel,
            Classes = { StudioClasses.Outline, StudioClasses.LayoutPicker }
        };
        Describe( picker, text( "Workspaces" ) );
        picker.AttachedToVisualTree += ( _, _ ) =>
        {
            Refresh();
            owner.AddHandler( InputElement.KeyDownEvent, OpenPicker, RoutingStrategies.Tunnel );
        };
        picker.DetachedFromVisualTree += ( _, _ ) => owner.RemoveHandler( InputElement.KeyDownEvent, OpenPicker );
        _open = Open;
        Refresh();
        return picker;

        void OpenPicker( object? sender, KeyEventArgs e )
        {
            if ( e is not { Key: Key.W, KeyModifiers: KeyModifiers.Alt } || !picker.IsEffectivelyVisible || !picker.IsEffectivelyEnabled )
                return;

            e.Handled = true;
            Open();
        }

        void Open()
        {
            if ( panel.IsOpen )
                return;

            // The clean screen hides the header, and the gallery still opens in the window.
            picker.Focus( NavigationMethod.Tab );
            panel.ShowAt( picker.IsEffectivelyVisible ? picker : owner );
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
            var row = WorkspaceChoice( command, host.Title( kind ), icon, flyout, Purpose( kind ) );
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

    private static string Purpose( WorkspaceKind kind ) => kind switch
    {
        WorkspaceKind.Edit => RibbonText.PurposeEdit,
        WorkspaceKind.Compare => RibbonText.PurposeCompare,
        WorkspaceKind.Reading => RibbonText.PurposeReading,
        WorkspaceKind.Print => RibbonText.PurposePrint,
        WorkspaceKind.Structure => RibbonText.PurposeStructure,
        WorkspaceKind.Review => RibbonText.PurposeReview,
        WorkspaceKind.Publishing => RibbonText.PurposePublishing,
        WorkspaceKind.Styles => RibbonText.PurposeStyles,
        WorkspaceKind.References => RibbonText.PurposeReferences,
        WorkspaceKind.Accessibility => RibbonText.PurposeAccessibility,
        WorkspaceKind.Automation => RibbonText.PurposeAutomation,
        WorkspaceKind.Designer => RibbonText.PurposeDesigner,
        _ => throw new ArgumentOutOfRangeException( nameof( kind ) )
    };

    private Button WorkspaceChoice( string command, string title, string icon, Flyout flyout, string? purpose = null )
    {
        var label = Text( title );
        label.TextWrapping = TextWrapping.Wrap;
        var captions = new StackPanel
        {
            Children = { label }
        };
        if ( purpose is not null )
        {
            var detail = Text( purpose, StudioClasses.Muted );
            detail.TextWrapping = TextWrapping.Wrap;
            captions.Children.Add( detail );
        }
        var content = new Grid
        {
            ColumnDefinitions = new( "Auto,*" ),
            ColumnSpacing = StudioLayout.Number( "Panel.InlineGap", owner ),
            Children = { Glyph( icon ), At( captions, 0, 1 ) }
        };
        var row = host.Rows.Create( command, title, flyout, content );
        if ( purpose is not null )
        {
            Describe( row, title, purpose );
        }
        row.Classes.AddRange( [ StudioClasses.LayoutChoice, StudioClasses.Markers.WorkspaceChoice ] );
        return row;
    }

    private StackPanel PickerPanel( Flyout flyout )
    {
        var inset = StudioLayout.Metric<Thickness>( "StyleGallery.Expanded.Padding", owner );
        var panel = new StackPanel
        {
            MaxWidth = Math.Max( 0, owner.Bounds.Width - 2 * ( inset.Left + inset.Right ) ),
            Classes = { StudioClasses.LayoutPanel }
        };
        Show( false, false );
        return panel;

        void Show( bool layouts, bool focus )
        {
            var title = layouts ? RibbonText.WorkspaceLayouts : RibbonText.Workspaces;
            var destination = layouts ? RibbonText.Workspaces : RibbonText.WorkspaceLayouts;
            var current = layouts
                ? ControlsText.Format( text( "CurrentLayoutFormat" ), text( host.Active.TitleKey ) )
                : ControlsText.Format( text( "CurrentWorkspaceFormat" ), WorkspaceName );
            var toggle = new Button
            {
                Name = layouts ? "StudioShowWorkspaces" : "StudioShowLayouts",
                Content = Row( Glyph( layouts ? "panels" : "layout" ), Text( destination ) ),
                Classes = { StudioClasses.Command, StudioClasses.GalleryListAction }
            };
            Describe( toggle, destination );
            toggle.Click += ( _, _ ) => Show( !layouts, true );
            panel.Children.Clear();
            panel.Children.Add( new StackPanel
            {
                Classes = { StudioClasses.GalleryHeader },
                Children =
                {
                    Text( title, StudioClasses.Strong ), Text( current, StudioClasses.Muted )
                }
            } );
            panel.Children.Add( toggle );
            panel.Children.Add( layouts ? LayoutChoices( flyout ) : WorkspaceChoices( flyout ) );
            if ( focus )
            {
                toggle.Focus( NavigationMethod.Tab );
            }
        }
    }

    private void CheckMode( Button row, WorkspaceLayoutKind kind )
    {
        if ( ( kind == WorkspaceLayoutKind.Edit ) == ( host.Active.Kind == WorkspaceLayoutKind.Edit ) )
            return;
        row.IsEnabled = false;
        ToolTip.SetTip( row, RibbonText.SwitchWorkspaceForLayout );
    }

    private StackPanel LayoutChoices( Flyout flyout )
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
            CheckMode( row, choice.Kind );
            layouts.Children.Add( row );
        }

        // Layouts the person saved follow the built-in ones; they are told apart by a plain panel glyph instead of a schematic.
        foreach ( var saved in host.Saved )
        {
            var row = host.Rows.Create( NamedLayoutPrefix + saved.Name, saved.Name, "panels", flyout );
            row.IsEnabled = host.Available( saved.Kind );
            ToolTip.SetTip( row, ControlsText.Format( ControlsText.TwoPartDetail, saved.Name, host.Title( saved.Kind ) ) );
            row.Classes.AddRange( [ StudioClasses.LayoutChoice, StudioClasses.Markers.SavedLayout ] );
            CheckMode( row, saved.Kind );
            layouts.Children.Add( row );
        }

        var actions = new StackPanel();
        foreach ( var ( command, title, icon ) in host.Actions )
        {
            actions.Children.Add( host.Rows.Create( command, title, icon, flyout ) );
        }
        layouts.Children.Add( new Border
        {
            Classes = { StudioClasses.GalleryFooter },
            Child = actions
        } );
        return layouts;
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

    private string WorkspaceName => host.Custom?.Name ?? host.WorkspaceTitle;

    public void Refresh()
    {
        var name = WorkspaceName;
        _workspaceName.Text = name;
        if ( _workspaceName.GetVisualAncestors().OfType<Button>().FirstOrDefault() is { } picker )
        {
            Describe( picker, ControlsText.Format( ControlsText.TwoPartDetail, text( "Workspaces" ), name ),
                ControlsText.Format( text( "WorkspacePickerHelp" ), name, text( host.Active.TitleKey ), shortcut ) );
        }
    }
}
