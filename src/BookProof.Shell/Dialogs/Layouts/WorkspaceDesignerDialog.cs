using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.VisualTree;
using Vipl.BookProof.Core;
using Vipl.BookProof.Modules;
using Vipl.BookProof.Modules.Localization;
using Vipl.BookProof.Ribbon;

namespace Vipl.BookProof.Shell.Dialogs;

/// <summary>
/// How the ribbon draws one of a workspace's own tabs, and how it lets go of a drawing that is no longer shown. The
/// editor previews with the ribbon's own renderer, so the preview is what the header will show.
/// </summary>
public sealed record WorkspaceRibbonPreview( Func<CustomRibbonTab, Control> Draw, Action<Control> Release );

/// <summary>
/// What the ribbon editor works on: the definition, the built-in workspace it is based on, the commands it may place, the
/// built-in tabs it names or its base has with their titles, the names other kept workspaces already use, and the
/// ribbon's renderer.
/// </summary>
public sealed record WorkspaceDesignRequest( CustomWorkspace Workspace,
    WorkspaceDescriptor Basis,
    IReadOnlyList<ISearchableCommand> Catalog,
    IReadOnlyList<( StudioRibbonTab Tab, string Title )> BuiltIn,
    IReadOnlyList<string> TakenNames,
    WorkspaceRibbonPreview? Preview = null )
{
    /// <summary>The tab's title, or its stable name when this application does not have the page.</summary>
    internal string TabTitle( StudioRibbonTab tab ) => BuiltIn.FirstOrDefault( entry => entry.Tab == tab ).Title ?? tab.ToString();
}

/// <summary>
/// Edits a workspace's name, the tab it opens with, the built-in tabs it shows and their order, and its own tabs, groups
/// and command placements. Every edit has a button, so nothing needs dragging, and an entry can also be dragged onto the place it
/// should take. The selected tab is previewed as the ribbon will draw it. Undo steps back through the edits, and
/// nothing is kept until the dialog is confirmed with a definition that validates.
/// </summary>
public sealed class WorkspaceDesignerDialog : DialogView
{
    private const string TabIndent = "", GroupIndent = "    ", CommandIndent = "        ";

    private readonly WorkspaceDesignRequest _request;
    private readonly Stack<( CustomWorkspace Workspace, RibbonEntry? Selected )> _undo = new();
    private readonly TextBox _name, _entryName, _search;
    private readonly ListBox _structure, _catalog;
    private readonly ComboBox _size, _initial;
    private readonly TextBlock _error;
    private readonly Border _preview;
    private RibbonEntry? _dragged;
    private readonly BuiltInTabsPage _builtIn;
    private readonly Button _save, _addGroup, _addCommand, _moveUp, _moveDown, _remove, _undoButton;
    private CustomWorkspace _workspace;
    private RibbonEntry? _selected;
    private readonly SuppressionScope _showing = new();

    public WorkspaceDesignerDialog( WorkspaceDesignRequest request )
    {
        _request = request;
        _workspace = request.Workspace;
        Title = ShellText.CustomizeRibbonTitle;
        Classes.Add( StudioClasses.WorkspaceDesignerDialog );
        CanResize = true;
        _name = Forms.TextField( "WorkspaceDesignerName", _workspace.Name, ShellText.WorkspaceName );
        _name.MaxLength = CustomWorkspaces.MaximumNameLength;
        _initial = Forms.Register( "WorkspaceDesignerInitial", new ComboBox
        {
            HorizontalAlignment = HorizontalAlignment.Stretch
        }, ShellText.WorkspaceOpensWith );
        _builtIn = new( Forms, request, Change );
        _structure = Forms.Register( "WorkspaceDesignerStructure", new ListBox(), ShellText.WorkspaceOwnTabs );
        _entryName = Forms.TextField( "WorkspaceDesignerEntryName", "", ShellText.WorkspaceEntryName );
        _entryName.MaxLength = CustomWorkspaces.MaximumNameLength;
        _size = Forms.ChoiceField( "WorkspaceDesignerSize",
            [ new( RibbonCommandSize.Large, ShellText.CommandSizeLarge ), new( RibbonCommandSize.Small, ShellText.CommandSizeSmall ), new( RibbonCommandSize.Icon, ShellText.CommandSizeIcon ) ],
            RibbonCommandSize.Small,
            ShellText.CommandSize );
        _search = Forms.TextField( "WorkspaceDesignerSearch", "", ShellText.SearchCommands );
        _search.PlaceholderText = ShellText.SearchCommands;
        _catalog = Forms.Register( "WorkspaceDesignerCatalog", new ListBox(), ShellText.CommandCatalog );
        _error = Forms.Register( "WorkspaceDesignerError", WrappedText( "" ) );
        _error.Classes.Add( StudioClasses.FileError );

        var addTab = Forms.ActionButton( "WorkspaceDesignerAddTab", ShellText.AddRibbonTab, () => Edit( () => Selecting( CustomRibbonEditing.AddTab( _workspace, ShellText.NewRibbonTabName ) ) ) );
        _addGroup = Forms.ActionButton( "WorkspaceDesignerAddGroup", ShellText.AddRibbonGroup,
            () => Edit( () => _selected is { } at ? Selecting( CustomRibbonEditing.AddGroup( _workspace, at, ShellText.NewRibbonGroupName ) ) : null ) );
        _addCommand = Forms.ActionButton( "WorkspaceDesignerAddCommand",
            ShellText.PlaceCommand,
            () => Edit( () => _selected is { } at && _catalog.SelectedItem is DialogOption<string> command
                ? Selecting( CustomRibbonEditing.AddCommand( _workspace, at, command.Value, RibbonCommandSize.Small ) )
                : null ) );
        _moveUp = Forms.ActionButton( "WorkspaceDesignerMoveUp", ShellText.MoveEntryEarlier, () => Move( - 1 ) );
        _moveDown = Forms.ActionButton( "WorkspaceDesignerMoveDown", ShellText.MoveEntryLater, () => Move( 1 ) );
        _remove = Forms.ActionButton( "WorkspaceDesignerRemove", ShellText.RibbonDelete, () => Edit( () => _selected is { } at ? CustomRibbonEditing.Remove( _workspace, at ) : null ) );
        _undoButton = Forms.ActionButton( "WorkspaceDesignerUndo", ShellText.Undo, Undo );
        _save = Forms.Register( "WorkspaceDesignerSave", Forms.PrimaryButton( ControlsText.Save, Candidate ) );

        _structure.SelectionChanged += ( _, _ ) =>
        {
            if ( _showing.Suppressed )
                return;
            _selected = ( _structure.SelectedItem as DialogOption<RibbonEntry> )?.Value;
            ShowDesign();
        };
        _entryName.TextChanged += ( _, _ ) => Change( at => CustomRibbonEditing.Rename( _workspace, at, _entryName.Text ?? "" ) );
        _size.SelectionChanged += ( _, _ ) => Change( at => _size.SelectedItem is DialogOption<RibbonCommandSize> size ? CustomRibbonEditing.Resize( _workspace, at, size.Value ) : null );
        _initial.SelectionChanged += ( _, _ ) => Change( _initial.SelectedItem is DialogOption<string> opening
            ? _workspace with
            {
                InitialTab = opening.Value
            }
            : null );
        _name.TextChanged += ( _, _ ) => Validate();
        _search.TextChanged += ( _, _ ) => ShowCatalog();
        _catalog.SelectionChanged += ( _, _ ) => ShowDesign();

        _preview = Forms.Register( "WorkspaceDesignerPreview", new Border
        {
            Classes = { StudioClasses.WorkspaceDesignerPreview },
            IsHitTestVisible = false,
            IsVisible = request.Preview is not null
        }, ShellText.WorkspaceRibbonPreview );
        _structure.AddHandler( PointerPressedEvent, ( _, pressed ) => _dragged = EntryAt( pressed ), RoutingStrategies.Tunnel );
        _structure.AddHandler( PointerReleasedEvent,
            ( _, released ) =>
            {
                if ( _dragged is { } from && EntryAt( released ) is { } onto )
                {
                    DropEntry( from, onto );
                }

                _dragged = null;
            },
            RoutingStrategies.Tunnel );
        _structure.PointerCaptureLost += ( _, _ ) => _dragged = null;

        var own = new DockPanel
        {
            Classes = { StudioClasses.WorkspaceDesignerColumn },
            Children =
            {
                Docked( Text( ShellText.WorkspaceOwnTabs, StudioClasses.Strong ), Dock.Top ),
                Docked( WrappingRow( _moveUp, _moveDown, _remove ), Dock.Bottom ),
                Docked( Pair( ShellText.WorkspaceEntryName, _entryName, ShellText.CommandSize, _size ), Dock.Bottom ),
                Docked( WrappingRow( addTab, _addGroup ), Dock.Bottom ),
                _structure
            }
        };
        var commands = new DockPanel
        {
            Classes = { StudioClasses.WorkspaceDesignerColumn },
            Children =
            {
                Docked( Text( ShellText.CommandCatalog, StudioClasses.Strong ), Dock.Top ),
                Docked( _search, Dock.Top ),
                Docked( Row( _addCommand ), Dock.Bottom ),
                _catalog
            }
        };
        var columns = new Grid
        {
            ColumnDefinitions = new( "*,*" ),
            Classes = { StudioClasses.DialogPair },
            Children = { own }
        };
        Place( columns, commands, 0, 1 );
        var ownTabs = new DockPanel
        {
            Children = { Docked( _preview, Dock.Top ), columns }
        };
        var pages = Forms.Register( "WorkspaceDesignerPages", new TabControl
        {
            Classes = { StudioClasses.WorkspaceDesignerTabs },
            Items =
            {
                Page( ShellText.WorkspaceBuiltInTabs, _builtIn.View ), Page( ShellText.WorkspaceOwnTabsPage, ownTabs )
            }
        } );
        Content = Forms.PreviewForm( [ DialogTitle( Title ), Pair( ShellText.WorkspaceName, _name, ShellText.WorkspaceOpensWith, _initial ), _error ], _save, pages, _undoButton );
        ShowCatalog();
        ShowDesign();
        return;

        static TabItem Page( string title, Control content ) => new()
        {
            Header = title,
            Content = content
        };
    }

    /// <summary>The definition as it would be kept now, or null while it does not validate or its name is taken.</summary>
    public CustomWorkspace? Candidate()
    {
        try
        {
            var valid = CustomWorkspaces.Validate( _workspace with
            {
                Name = _name.Text ?? ""
            }, _ => true ).Workspace;
            if ( _request.TakenNames.Contains( valid.Name, StringComparer.OrdinalIgnoreCase ) )
            {
                _error.Text = ShellText.WorkspaceNameTaken;
                return null;
            }

            _error.Text = "";
            return valid;
        }
        catch ( InvalidDataException invalid )
        {
            _error.Text = invalid.Message;
            return null;
        }
    }

    private static ( CustomWorkspace, RibbonEntry? )? Selecting( ( CustomWorkspace Workspace, RibbonEntry Selected )? edit ) =>
        edit is { } done ? ( done.Workspace, done.Selected ) : null;

    /// <summary>Carries a dragged entry to the place of the entry it was released on; a drop that does not apply changes nothing.</summary>
    private void DropEntry( RibbonEntry from, RibbonEntry onto ) => Edit( () => Selecting( CustomRibbonEditing.Drop( _workspace, from, onto ) ) );

    /// <summary>The entry whose row is under the pointer, wherever the press that started the drag was captured.</summary>
    private RibbonEntry? EntryAt( PointerEventArgs pointer ) =>
        ( ( _structure.InputHitTest( pointer.GetPosition( _structure ) ) as Visual )?.FindAncestorOfType<ListBoxItem>( includeSelf: true )?.DataContext as DialogOption<RibbonEntry> )?.Value;

    protected override void Dispose( bool disposing )
    {
        if ( disposing && !IsClosed )
        {
            ShowPreview( null );
        }
        base.Dispose( disposing );
    }

    /// <summary>Draws the tab with the ribbon's renderer in place of the drawing shown before, which the ribbon lets go of.</summary>
    private void ShowPreview( CustomRibbonTab? tab )
    {
        if ( _request.Preview is not { } preview )
            return;
        if ( _preview.Child is { } shown )
        {
            _preview.Child = null;
            preview.Release( shown );
        }

        if ( tab is not null )
        {
            _preview.Child = preview.Draw( tab );
        }
    }

    private void Move( int direction ) => Edit( () => _selected is { } at ? Selecting( CustomRibbonEditing.Move( _workspace, at, direction ) ) : null );

    /// <summary>Applies an edit of the selected entry that keeps the selection, such as a new name or size typed into a field.</summary>
    private void Change( Func<RibbonEntry, CustomWorkspace?> edit ) => Change( _selected is { } at ? edit( at ) : null );

    private void Change( CustomWorkspace? changed )
    {
        if ( !_showing.Suppressed && changed is not null )
        {
            Edit( () => ( changed, _selected ) );
        }
    }

    /// <summary>Applies an edit when it applies, remembering the definition before it for Undo.</summary>
    private void Edit( Func<( CustomWorkspace Workspace, RibbonEntry? Selected )?> edit )
    {
        if ( _showing.Suppressed || edit() is not { } done || ReferenceEquals( done.Workspace, _workspace ) || done.Workspace == _workspace )
            return;
        _undo.Push( ( _workspace, _selected ) );
        ( _workspace, _selected ) = done;
        ShowDesign();
    }

    private void Undo()
    {
        if ( _undo.Count == 0 )
            return;
        ( _workspace, _selected ) = _undo.Pop();
        ShowDesign();
    }

    private string CommandTitle( string id ) => _request.Catalog.FirstOrDefault( definition => definition.Id == id )?.Title ?? ControlsText.Format( ShellText.UnresolvedWorkspaceCommand, id );

    private void ShowCatalog()
    {
        var query = _search.Text?.Trim() ?? "";
        _catalog.ItemsSource = _request.Catalog
            .Where( definition => query.Length == 0 || definition.Title.Contains( query, StringComparison.CurrentCultureIgnoreCase ) || definition.Id.Contains( query, StringComparison.OrdinalIgnoreCase ) )
            .OrderBy( definition => definition.Title, InterfaceOrder.Captions )
            .Select( definition => new DialogOption<string>( definition.Id, ControlsText.Format( ControlsText.TwoPartDetail, definition.Title, definition.Category ) ) )
            .ToArray();
    }

    /// <summary>Shows the definition: its tabs, groups and placements as an indented list, the selected entry's fields and what each button can do now.</summary>
    private void ShowDesign()
    {
        using ( _showing.Enter() )
        {
            var rows = new List<DialogOption<RibbonEntry>>();
            for ( var tab = 0; tab < _workspace.Ribbons.Length; tab ++ )
            {
                rows.Add( new( new( tab ), TabIndent + _workspace.Ribbons[ tab ].Name ) );
                for ( var group = 0; group < _workspace.Ribbons[ tab ].Groups.Length; group ++ )
                {
                    var entry = _workspace.Ribbons[ tab ].Groups[ group ];
                    rows.Add( new( new( tab, group ), GroupIndent + entry.Name ) );
                    rows.AddRange( entry.Commands.Select( ( placement, command ) => new DialogOption<RibbonEntry>( new( tab, group, command ),
                        CommandIndent + ControlsText.Format( ControlsText.TwoPartDetail, CommandTitle( placement.Command ), SizeTitle( placement.Size ) ) ) ) );
                }
            }

            _structure.ItemsSource = rows;
            var selected = rows.FirstOrDefault( row => row.Value == _selected );
            _structure.SelectedItem = selected;
            _selected = selected?.Value;
            _builtIn.Show( _workspace );
            DialogOption<string>[] openings = [ .. _workspace.Tabs.Select( tab => new DialogOption<string>( tab.ToString(), _request.TabTitle( tab ) ) ),
                .. _workspace.Ribbons.Select( ribbon => new DialogOption<string>( ribbon.Id, ribbon.Name ) ) ];
            _initial.ItemsSource = openings;
            _initial.SelectedItem = openings.FirstOrDefault( opening => opening.Value == _workspace.InitialTab );

            var placement = _selected is { Command: { } index, Group: { } inGroup } at ? _workspace.Ribbons[ at.Tab ].Groups[ inGroup ].Commands[ index ] : null;
            var named = _selected is { IsCommand: false } entryAt
                ? entryAt.Group is { } groupIndex ? _workspace.Ribbons[ entryAt.Tab ].Groups[ groupIndex ].Name : _workspace.Ribbons[ entryAt.Tab ].Name
                : null;
            _entryName.IsEnabled = named is not null;
            if ( _entryName.Text != ( named ?? "" ) )
            {
                _entryName.Text = named ?? "";
            }

            _size.IsEnabled = placement is not null;
            if ( placement is not null )
            {
                _size.SelectedItem = _size.Items.OfType<DialogOption<RibbonCommandSize>>().First( option => option.Value == placement.Size );
            }

            _addGroup.IsEnabled = _selected is not null;
            _addCommand.IsEnabled = _selected?.Group is not null && _catalog.SelectedItem is not null;
            _remove.IsEnabled = _selected is not null;
            _moveUp.IsEnabled = _selected is { } up && CustomRibbonEditing.Move( _workspace, up, - 1 ) is not null;
            _moveDown.IsEnabled = _selected is { } down && CustomRibbonEditing.Move( _workspace, down, 1 ) is not null;
            _undoButton.IsEnabled = _undo.Count > 0;
        }

        ShowPreview( _workspace.Ribbons.IsEmpty ? null : _workspace.Ribbons[ _selected?.Tab ?? 0 ] );

        Validate();
    }

    private void Validate() => _save.IsEnabled = Candidate() is not null;

    private static string SizeTitle( RibbonCommandSize size ) => size switch
    {
        RibbonCommandSize.Large => ShellText.CommandSizeLarge,
        RibbonCommandSize.Icon => ShellText.CommandSizeIcon,
        _ => ShellText.CommandSizeSmall
    };
}
