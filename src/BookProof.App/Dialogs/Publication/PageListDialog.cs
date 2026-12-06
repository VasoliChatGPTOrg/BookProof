namespace Vipl.BookProof.App.Dialogs.Publication;

/// <summary>The page list as read, the entries the book's page markers propose and the problems of a candidate list.</summary>
internal sealed record PageListDialogRequest( ImmutableArray<PageListEntry> Entries, ImmutableArray<PageListEntry> Markers,
    Func<IReadOnlyList<PageListEntry>, ImmutableArray<PageListRow>> Describe );

/// <summary>
/// Edits the page list as ordered rows of page label and marker link. Build from markers replaces the rows with the book's page markers
/// in reading order; Apply stays disabled while a row has a problem, and Cancel changes nothing.
/// </summary>
internal sealed class PageListDialog : StudioDialog
{
    private readonly List<PageListEntry> _entries;
    private readonly PageListDialogRequest _request;
    private readonly StackPanel _rows = new()
    {
        Classes = { "studio-dialog-form" }
    };
    private readonly TextBlock _summary;
    private readonly Button _apply;

    internal PageListDialog( PageListDialogRequest request )
    {
        _request = request;
        _entries = [ .. request.Entries ];
        Title = UiText.RibbonPageList;
        Classes.Add( "studio-page-list-dialog" );
        _summary = Register( "PageListSummary", StudioControls.WrappedText( string.Empty ) );
        _apply = Register( "PageListApply", PrimaryButton( UiText.ApplyPageList, () => _entries.ToImmutableArray() ) );
        var build = ActionButton( "PageListBuild", UiText.BuildPageListFromMarkers, () => Replace( _request.Markers ) );
        var add = ActionButton( "PageListAdd", UiText.AddPageListEntry, () => Replace( [ .. _entries, new PageListEntry( "", "" ) ] ) );
        Content = ScrollingForm( [ DialogTitle( Title ), StudioControls.WrappedText( UiText.PageListHelp ), StudioControls.Row( build, add ), _summary ], _apply, _rows );
        Rebuild();
    }

    private void Replace( IEnumerable<PageListEntry> entries )
    {
        _entries.Clear();
        _entries.AddRange( entries );
        Rebuild();
    }

    private void Rebuild()
    {
        _rows.Children.Clear();
        var rows = _request.Describe( _entries );
        for ( var index = 0; index < rows.Length; index ++ )
        {
            var position = index;
            var label = Register( "PageListLabel-" + index, new TextBox
            {
                Text = rows[ index ].Entry.Label
            }, UiText.PageListLabel );
            var target = Register( "PageListTarget-" + index, new TextBox
            {
                Text = rows[ index ].Entry.Href
            }, UiText.PageListTarget );
            label.LostFocus += ( _, _ ) => Update( position, _entries[ position ] with
            {
                Label = label.Text ?? ""
            } );
            target.LostFocus += ( _, _ ) => Update( position, _entries[ position ] with
            {
                Href = target.Text ?? ""
            } );
            var remove = ActionButton( "PageListRemove-" + index, UiText.RemovePageListEntry, () =>
            {
                _entries.RemoveAt( position );
                Rebuild();
            } );
            _rows.Children.Add( StudioControls.Row( label, target, remove ) );
            if ( rows[ index ].Problem is { } problem )
            {
                _rows.Children.Add( Register( "PageListProblem-" + index, StudioControls.WrappedText( problem ) ) );
            }
        }

        var problems = rows.Count( row => row.Problem is not null );
        _summary.Text = UiText.Format( UiText.PageListSummary, rows.Length, problems );
        _apply.IsEnabled = problems == 0;
    }

    private void Update( int index, PageListEntry entry )
    {
        if ( _entries[ index ] == entry )
            return;
        _entries[ index ] = entry;
        Rebuild();
    }
}
