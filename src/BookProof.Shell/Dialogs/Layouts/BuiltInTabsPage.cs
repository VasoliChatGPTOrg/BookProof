using Vipl.BookProof.Core;
using Vipl.BookProof.Ribbon;

namespace Vipl.BookProof.Shell.Dialogs;

/// <summary>
/// The designer's page of built-in tabs: the header's tabs in order, those under More tabs, then the hidden ones the base
/// workspace has. The selected tab can move among its neighbours or change where it is shown, and the definition can
/// start again blank or from its built-in workspace.
/// </summary>
internal sealed class BuiltInTabsPage
{
    /// <summary>The layout metric of the height that a list of the designer asks for.</summary>
    internal const string ListHeight = "WorkspaceDesigner.ListHeight";

    private readonly WorkspaceDesignRequest _request;
    private readonly ListBox _tabs;
    private readonly ComboBox _place;
    private readonly Button _earlier, _later;
    private readonly SuppressionScope _showing = new();
    private CustomWorkspace _workspace;

    // The designer applies each changed definition and can undo it; null changes nothing.
    public BuiltInTabsPage( DialogForms forms, WorkspaceDesignRequest request, Action<CustomWorkspace?> change )
    {
        _request = request;
        _workspace = request.Workspace;
        _tabs = forms.Register( "WorkspaceDesignerBuiltInTabs", new ListBox(), ShellText.WorkspaceBuiltInTabs );
        _place = forms.ChoiceField( "WorkspaceDesignerTabPlace",
            [ .. Enum.GetValues<BuiltInTabPlace>().Select( place => new DialogOption<BuiltInTabPlace>( place, PlaceTitle( place ) ) ) ],
            BuiltInTabPlace.Header,
            ShellText.WorkspaceTabPlace );
        _earlier = forms.ActionButton( "WorkspaceDesignerTabEarlier", ShellText.MoveEntryEarlier, () => Move( - 1 ) );
        _later = forms.ActionButton( "WorkspaceDesignerTabLater", ShellText.MoveEntryLater, () => Move( 1 ) );
        var blank = forms.ActionButton( "WorkspaceDesignerBlank", ShellText.StartBlankWorkspace, () => change( CustomRibbonEditing.Blank( _workspace ) ) );
        var reset = forms.ActionButton( "WorkspaceDesignerReset", ShellText.ResetWorkspaceTabs, () => change( CustomRibbonEditing.Reset( _workspace, request.Basis ) ) );
        _tabs.SelectionChanged += ( _, _ ) =>
        {
            if ( !_showing.Suppressed )
            {
                ShowSelected();
            }
        };
        _place.SelectionChanged += ( _, _ ) =>
        {
            if ( !_showing.Suppressed && Selected is { } tab && _place.SelectedItem is DialogOption<BuiltInTabPlace> place )
            {
                change( CustomRibbonEditing.PlaceBuiltIn( _workspace, tab, place.Value ) );
            }
        };
        var actions = new StackPanel
        {
            Classes = { StudioClasses.DialogForm },
            Children =
            {
                WrappedText( ShellText.WorkspaceTabPlace ), _place, WrappingRow( _earlier, _later ), WrappedText( ShellText.WorkspaceTabsHelp ), WrappingRow( blank, reset )
            }
        };
        View = Columns( new ListFrame( ListHeight, _tabs ), actions );
        return;

        void Move( int direction ) => change( Selected is { } tab ? CustomRibbonEditing.MoveBuiltIn( _workspace, tab, direction ) : null );
    }

    public DialogPanes View { get; }

    private StudioRibbonTab? Selected => ( _tabs.SelectedItem as DialogOption<StudioRibbonTab> )?.Value;

    /// <summary>Shows the tabs of the definition as it is now and keeps the same tab selected.</summary>
    public void Show( CustomWorkspace workspace )
    {
        var selected = Selected;
        _workspace = workspace;
        using ( _showing.Enter() )
        {
            DialogOption<StudioRibbonTab>[] rows = [ .. workspace.Tabs.Concat( workspace.Optional )
                .Union( _request.BuiltIn.Select( entry => entry.Tab ) )
                .Select( tab => new DialogOption<StudioRibbonTab>( tab,
                    ControlsText.Format( ControlsText.TwoPartDetail, _request.TabTitle( tab ), PlaceTitle( CustomRibbonEditing.PlaceOf( workspace, tab ) ) ) ) ) ];
            _tabs.ItemsSource = rows;
            _tabs.SelectedItem = rows.FirstOrDefault( row => row.Value == selected ) ?? rows.FirstOrDefault();
        }

        ShowSelected();
    }

    /// <summary>The two columns of a page, one under the other on a phone.</summary>
    internal static DialogPanes Columns( Control first, Control second ) => new( "WorkspaceDesigner.Columns", StackedPanes.OwnHeights, ( null, first ), ( null, second ) )
    {
        Classes = { StudioClasses.WorkspaceDesignerColumns }
    };

    private void ShowSelected()
    {
        using ( _showing.Enter() )
        {
            var selected = Selected;
            _place.IsEnabled = selected is not null;
            if ( selected is { } tab )
            {
                var place = CustomRibbonEditing.PlaceOf( _workspace, tab );
                _place.SelectedItem = _place.Items.OfType<DialogOption<BuiltInTabPlace>>().First( option => option.Value == place );
            }

            _earlier.IsEnabled = selected is { } up && CustomRibbonEditing.MoveBuiltIn( _workspace, up, - 1 ) is not null;
            _later.IsEnabled = selected is { } down && CustomRibbonEditing.MoveBuiltIn( _workspace, down, 1 ) is not null;
        }
    }

    private static string PlaceTitle( BuiltInTabPlace place ) => place switch
    {
        BuiltInTabPlace.Header => ShellText.TabInHeader,
        BuiltInTabPlace.MoreTabs => ShellText.TabUnderMoreTabs,
        _ => ShellText.TabHidden
    };
}
