using AngleSharp.Dom;

namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private RichContentHost RichContentWork => field ??= new( this );

    private RichContentCommands<Window> RichContent => field ??= new( RichContentWork );

    private IndexPanel BookIndex => field ??= _owned.Add( new IndexPanel( RichContentWork, _names ) );

    private void RegisterRichContentCommands()
    {
        RichContent.Register( _commandRouter );
        ContentControlsChanged += RichContent.ShowLists;
        SessionViews.Add( ResetBookIndex );
    }

    private void ResetBookIndex() => BookIndex.Reset();

    private StackPanel ListEditingControls() => Row( ListCommands.Definitions
        .Select( command => IconCommand( command.Id, UiText.Lookup( command.TitleKey ), command.Icon,
            checkable: command.Id is ListCommands.Bulleted or ListCommands.Numbered ) ).ToArray() );

    /// <summary>The Inspector's table actions, shown only while the selection is inside a table.</summary>
    private StackPanel TableEditingControls()
    {
        var actions = Named( "StudioInspectorTableActions", new StackPanel
        {
            IsVisible = false,
            Children =
            {
                Cmd( "table-row-below", RichContentText.AddTableRowBelow, "table" ), Cmd( "table-column-after", RichContentText.AddTableColumnAfter, "table" )
            }
        } );
        ContentControlsChanged += () => actions.IsVisible = RichContent.InTable;
        return actions;
    }

    private sealed class RichContentHost( StudioWindow window ) : FeatureHost( window ), IRichContentHost<Window>, IIndexHost
    {
        public Window Owner => Window;

        public IRichContentDialogs<Window> Dialogs => Window.Dialogs;

        public IElement? SelectedElement => Window.RibbonElement();

        public ListSelectionState SelectedLists => Window.SelectedContent() is var ( model, range ) ? ListSelectionState.Read( model, range ) : ListSelectionState.Empty;

        public string? ElementsUnavailable( string[] elements ) => Window.SourceDraftActions.ProfileElementsUnavailable( elements );

        public async Task<string[]> PrintedLabelsAsync( int scanPage )
        {
            var map = await Window.GetNavigationMapAsync( CancellationToken.None );
            return [ .. map.PrintedPagesOn( scanPage, Session.Project.PageMapping ).Select( page => page.Label ) ];
        }

        public void ShowDesignRange( SourceBuffer buffer ) => Linked.HighlightDesignSelection( buffer, expandCaretElement: false );

        public void ShowToggle( string command, bool? shown ) => Window.ShowCommandToggle( command, shown );

        public Task OpenAsync( DocumentLocation location ) => Window.OpenExplorerLocationAsync( location );
    }
}
