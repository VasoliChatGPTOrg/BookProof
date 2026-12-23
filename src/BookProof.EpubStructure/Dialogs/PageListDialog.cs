using Vipl.BookProof.EpubNavigation;

namespace Vipl.BookProof.EpubStructure;

/// <summary>The page list as read, the entries the book's page markers propose and the problems of a candidate list.</summary>
public sealed record PageListDialogRequest( ImmutableArray<PageListEntry> Entries, ImmutableArray<PageListEntry> Markers,
    Func<IReadOnlyList<PageListEntry>, ImmutableArray<PageListRow>> Describe );

/// <summary>
/// Edits the page list as ordered rows of page label and marker link. Build from markers replaces the rows with the book's page markers
/// in reading order; Apply stays disabled while a row has a problem, and Cancel changes nothing.
/// </summary>
public sealed class PageListDialog : DialogView
{
    private readonly List<PageListEntry> _entries;
    private readonly PageListDialogRequest _request;
    private readonly StackPanel _rows = new()
    {
        Classes = { StudioClasses.DialogForm }
    };
    private readonly TextBlock _summary;
    private readonly Button _apply;

    public PageListDialog( PageListDialogRequest request )
    {
        _request = request;
        _entries = [ .. request.Entries ];
        CanResize = true;
        Classes.Add( StudioClasses.PackageListDialog );
        Title = EpubStructureText.RibbonPageList;
        _summary = Forms.Register( "PageListSummary", WrappedText( string.Empty ) );
        _apply = Forms.Register( "PageListApply", Forms.PrimaryButton( EpubStructureText.ApplyPageList, () => _entries.ToImmutableArray() ) );
        var build = Forms.ActionButton( "PageListBuild", EpubStructureText.BuildPageListFromMarkers, () => Replace( _request.Markers ) );
        var add = Forms.ActionButton( "PageListAdd", EpubStructureText.AddPageListEntry, () => Replace( [ .. _entries, new PageListEntry( "", "" ) ] ) );
        Content = Forms.ScrollingForm( [ DialogTitle( Title ), WrappedText( EpubStructureText.PageListHelp ), Row( build, add ), _summary ], _apply, _rows );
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
            var label = Forms.Register( "PageListLabel-" + index, new TextBox
            {
                Text = rows[ index ].Entry.Label
            }, EpubStructureText.PageListLabel );
            var target = Forms.Register( "PageListTarget-" + index, new TextBox
            {
                Text = rows[ index ].Entry.Href
            }, EpubStructureText.PageListTarget );
            label.LostFocus += ( _, _ ) => Update( position, _entries[ position ] with
            {
                Label = label.Text ?? ""
            } );
            target.LostFocus += ( _, _ ) => Update( position, _entries[ position ] with
            {
                Href = target.Text ?? ""
            } );
            var remove = Forms.ActionButton( "PageListRemove-" + index, EpubStructureText.RemovePageListEntry, () =>
            {
                _entries.RemoveAt( position );
                Rebuild();
            } );
            _rows.Children.Add( InColumns( "PageList.Columns", StudioClasses.InlineRow, label, target, remove ) );
            if ( rows[ index ].Problem is { } problem )
            {
                _rows.Children.Add( Forms.Register( "PageListProblem-" + index, WrappedText( problem ) ) );
            }
        }

        var problems = rows.Count( row => row.Problem is not null );
        _summary.Text = ControlsText.Format( EpubStructureText.PageListSummary, rows.Length, problems );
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
