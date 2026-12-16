using System.Globalization;
using Avalonia.Automation;
using Avalonia.VisualTree;
using Vipl.BookProof.Proofing.Localization;
using Vipl.BookProof.Ribbon;
using Vipl.BookProof.Ribbon.Workspaces;

namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private readonly TextBlock _layoutName = ChromeText( "" );

    private Button ProofingDictionariesMenu() => RibbonIconMenu( ProofingText.RibbonDictionaries,
        "dictionary",
        [ .. StudioCommandCatalog.On( StudioCommandSurface.ProofingDictionaries ).Select( command => ( command.Title, command.Id ) ),
            ( ProofingText.RibbonManageDictionaries, "manage-dictionaries" ),
            ( ControlsText.RibbonImport, "import-dictionary" ),
            ( ControlsText.RibbonExport, "export-dictionary" ) ] );

    private void RememberEditingArrangement( string command ) =>
        State.EditingArrangement = WorkspaceLayoutChoice.ArrangementFor( command );

    private WorkspaceLayoutChoice ActiveLayout() => WorkspaceLayoutChoice.Active( WorkspaceLayouts.Current( State ), State.EditingArrangement );

    /// <summary>
    /// The header's workspace layout picker: the active layout's name beside its icon. Its panel lists every layout with
    /// a schematic and marks the current one, followed by Save, Manage, Reset and Maximize editor. A narrow header keeps
    /// the icon and the chevron.
    /// </summary>
    private Button WorkspaceLayoutPicker()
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
        Describe( picker, UiText.RibbonLayoutPreset );
        ShowActiveLayoutName();
        return picker;
    }

    private StackPanel LayoutPickerPanel( Flyout flyout )
    {
        var active = ActiveLayout();
        var layouts = new StackPanel();
        foreach ( var choice in WorkspaceLayoutChoice.All )
        {
            var current = choice == active;
            var title = UiText.Lookup( choice.TitleKey );
            var row = GalleryListAction( choice.Id,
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
        foreach ( var saved in SavedLayouts() )
        {
            var row = GalleryListAction( NamedLayoutPrefix + saved.Name, saved.Name, "panels", flyout );
            row.Classes.AddRange( [ StudioClasses.LayoutChoice, StudioClasses.Markers.SavedLayout ] );
            row.IsEnabled = WorkspaceLayoutUnavailable( LayoutCommand( saved.Kind ) ) is null;
            ToolTip.SetTip( row, UiText.Format( ControlsText.TwoPartDetail, saved.Name, LayoutTitle( saved.Kind ) ) );
            layouts.Children.Add( row );
        }

        var actions = new StackPanel
        {
            Children =
            {
                GalleryListAction( SaveLayoutAsCommand, UiText.SaveCurrentLayoutCommand, "save", flyout ),
                GalleryListAction( ManageLayoutsCommand, UiText.ManageLayoutsCommand, "settings", flyout ),
                GalleryListAction( "layout-reset", UiText.RibbonResetLayout, "reset-layout", flyout ),
                GalleryListAction( CustomizeWorkspaceCommand, UiText.CustomizeRibbonCommand, "panels", flyout ),
                GalleryListAction( ImportWorkspaceCommand, UiText.ImportWorkspaceCommand, "open", flyout ),
                GalleryListAction( ExportWorkspaceCommand, UiText.ExportWorkspaceCommand, "save", flyout ),
                GalleryListAction( "maximize-editor", DocumentSurfacesText.MaximizeEditor, "document", flyout )
            }
        };
        // Reserve the gallery inset inside and outside the flyout on narrow screens.
        var inset = StudioLayout.Metric<Thickness>( "StyleGallery.Expanded.Padding", this );
        return new StackPanel
        {
            MaxWidth = Math.Max( 0, Bounds.Width - 2 * ( inset.Left + inset.Right ) ),
            Classes = { StudioClasses.LayoutPanel },
            Children =
            {
                new StackPanel
                {
                    Classes = { StudioClasses.GalleryHeader },
                    Children =
                    {
                        Text( UiText.Workspaces, StudioClasses.Strong ),
                        Text( UiText.Format( UiText.CurrentWorkspaceFormat, StudioWorkspaces.Title( ActiveWorkspace.Kind ) ), StudioClasses.Muted )
                    }
                },
                WorkspaceChoices( flyout ),
                new StackPanel
                {
                    Classes = { StudioClasses.GalleryHeader },
                    Children =
                    {
                        Text( UiText.WorkspaceLayouts, StudioClasses.Strong ),
                        Text( string.Format( CultureInfo.CurrentCulture, UiText.CurrentLayoutFormat, UiText.Lookup( active.TitleKey ) ), StudioClasses.Muted )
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

    private void ShowActiveLayoutName()
    {
        var layout = UiText.Lookup( ActiveLayout().TitleKey );
        var workspace = ActiveWorkspace.Kind;
        // Edit and Compare are told apart by their layouts; every other workspace is named itself.
        _layoutName.Text = CustomTabs.Workspace?.Name ?? ( workspace is WorkspaceKind.Edit or WorkspaceKind.Compare ? layout : StudioWorkspaces.Title( workspace ) );
        if ( _layoutName.GetVisualAncestors().OfType<Button>().FirstOrDefault() is { } picker )
        {
            AutomationProperties.SetHelpText( picker, UiText.Format( UiText.WorkspacePickerHelp, StudioWorkspaces.Title( workspace ), layout ) );
        }
    }
}
