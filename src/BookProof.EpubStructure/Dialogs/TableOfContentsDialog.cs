using Avalonia.Automation;
using Vipl.BookProof.EpubNavigation;

namespace Vipl.BookProof.EpubStructure;

/// <summary>
/// The contents editor's input: the table as read, a description of edited entries against the revision, and the
/// documents and headings an entry can link to.
/// </summary>
public sealed record TocDialogRequest( TocForm Current, Func<IReadOnlyList<TocEntry>, ImmutableArray<TocRow>> Describe, ImmutableArray<string> Targets );

/// <summary>
/// Edits the table of contents as a hierarchy: each row shows its label, target, spine position, whether it comes
/// before the previous entry in reading order, and any problem. Apply stays disabled while an entry has a new problem;
/// Cancel changes nothing.
/// </summary>
public sealed class TableOfContentsDialog : DialogView
{
    private readonly TocDialogRequest _request;
    private readonly List<TocEntry> _entries;
    private readonly ListBox _list;
    private readonly TextBox _label;
    private readonly AutoCompleteBox _target;
    private readonly TextBlock _problem;
    private readonly Button _apply;
    private bool _updating;

    public TableOfContentsDialog( TocDialogRequest request )
    {
        _request = request;
        _entries = [ .. request.Current.Entries ];
        Classes.Add( StudioClasses.ContentsDialog );
        Title = EpubStructureText.TableOfContents;
        _list = Forms.Register( "ContentsEntries", new ListBox(), EpubStructureText.TableOfContents );
        _label = Forms.TextField( "ContentsLabel", "", EpubStructureText.ContentsEntryLabel );
        _target = Forms.Register( "ContentsTarget", new AutoCompleteBox
        {
            ItemsSource = request.Targets,
            FilterMode = AutoCompleteFilterMode.Contains,
            MinimumPrefixLength = 0
        }, EpubStructureText.ContentsEntryTarget );
        _problem = Forms.Register( "ContentsProblem", new TextBlock
        {
            TextWrapping = TextWrapping.Wrap,
            Classes = { StudioClasses.FileError }
        } );
        _apply = new Button
        {
            Content = EpubStructureText.ApplyTableOfContents,
            IsDefault = true,
            Classes = { StudioClasses.Primary }
        };
        _apply.Click += ( _, _ ) => Close( Candidate() );
        _list.SelectionChanged += ( _, _ ) => ShowSelected();
        _label.WhenTextChanges( () =>
        {
            EditSelected( entry => entry with
            {
                Label = _label.Text ?? ""
            } );
        } );
        _target.PropertyChanged += ( _, change ) =>
        {
            if ( change.Property == AutoCompleteBox.TextProperty )
            {
                EditSelected( entry => entry with
                {
                    Href = _target.Text ?? ""
                } );
            }
        };
        Content = Forms.PreviewForm(
            [
                DialogTitle( Title ),
                WrappedText( EpubStructureText.TableOfContentsExplanation ),
                WrappingRow( Forms.ActionButton( "ContentsAdd", EpubStructureText.AddContentsEntry, Add ),
                    Forms.ActionButton( "ContentsRemove", EpubStructureText.RemoveContentsEntry, Remove ),
                    Forms.ActionButton( "ContentsUp", EpubStructureText.MoveContentsEntryUp, () => Move( - 1 ) ),
                    Forms.ActionButton( "ContentsDown", EpubStructureText.MoveContentsEntryDown, () => Move( 1 ) ),
                    Forms.ActionButton( "ContentsOutdent", EpubStructureText.OutdentContentsEntry, () => Shift( - 1 ) ),
                    Forms.ActionButton( "ContentsIndent", EpubStructureText.IndentContentsEntry, () => Shift( 1 ) ) )
            ],
            _apply,
            new DockPanel
            {
                Classes = { StudioClasses.DialogDetailList },
                Children =
                {
                    Docked( _problem, Dock.Bottom ),
                    Docked( Pair( EpubStructureText.ContentsEntryLabel, _label, EpubStructureText.ContentsEntryTarget, _target ), Dock.Bottom ),
                    _list
                }
            } );
        Refresh( _entries.Count > 0 ? 0 : - 1 );
    }

    /// <summary>The table the dialog describes; the Core edit validates it again before writing.</summary>
    public TocForm Candidate() => _request.Current with
    {
        Entries = [ .. _entries ]
    };

    private int Selected => _list.SelectedIndex < _entries.Count ? _list.SelectedIndex : - 1;

    /// <summary>Adds an empty entry after the selected one, at its level.</summary>
    private void Add()
    {
        var index = Selected + 1;
        _entries.Insert( index, new( "", "", index > 0 ? _entries[ index - 1 ].Depth : 0 ) );
        Refresh( index );
        _label.Focus();
    }

    /// <summary>Removes the selected entry; the entries nested under it move up one level instead of being removed.</summary>
    private void Remove()
    {
        var index = Selected;
        if ( index < 0 )
            return;
        var depth = _entries[ index ].Depth;
        _entries.RemoveAt( index );
        for ( var child = index; child < _entries.Count && _entries[ child ].Depth > depth; child ++ )
        {
            _entries[ child ] = _entries[ child ] with
            {
                Depth = _entries[ child ].Depth - 1
            };
        }

        Refresh( Math.Min( index, _entries.Count - 1 ) );
    }

    private void Move( int offset )
    {
        var index = Selected;
        if ( index < 0 || index + offset < 0 || index + offset >= _entries.Count )
            return;
        ( _entries[ index ], _entries[ index + offset ] ) = ( _entries[ index + offset ], _entries[ index ] );
        Refresh( index + offset );
    }

    private void Shift( int levels )
    {
        var index = Selected;
        if ( index < 0 )
            return;
        _entries[ index ] = _entries[ index ] with
        {
            Depth = Math.Max( 0, _entries[ index ].Depth + levels )
        };
        Refresh( index );
    }

    private void EditSelected( Func<TocEntry, TocEntry> change )
    {
        var index = Selected;
        if ( _updating || index < 0 )
            return;
        _entries[ index ] = change( _entries[ index ] );
        Refresh( index );
    }

    /// <summary>Describes every entry again and keeps the selection; Apply waits until no entry has a new problem.</summary>
    private void Refresh( int selected )
    {
        _updating = true;
        var rows = _request.Describe( _entries );
        _list.ItemsSource = rows.Select( RowView ).ToArray();
        _list.SelectedIndex = selected;
        var blocked = rows.Select( ( row, index ) => ( Row: row, Index: index ) ).FirstOrDefault( entry => entry.Row.Blocking );
        _apply.IsEnabled = blocked.Row is null;
        _problem.Text = blocked.Row is { } blockingRow ? ControlsText.Format( EpubStructureText.ContentsEntryProblem, blocked.Index + 1, blockingRow.Problem ) : "";
        _updating = false;
        ShowSelected();
    }

    private void ShowSelected()
    {
        if ( _updating )
            return;
        _updating = true;
        var entry = Selected >= 0 ? _entries[ Selected ] : null;
        _label.Text = entry?.Label ?? "";
        _target.Text = entry?.Href ?? "";
        _label.IsEnabled = entry is not null;
        _target.IsEnabled = entry is not null;
        _updating = false;
    }

    private Control RowView( TocRow row )
    {
        var details = ControlsText.Format( row.SpineIndex is not null ? EpubStructureText.ContentsRowTargetInSpine : EpubStructureText.ContentsRowTarget, row.Entry.Href, row.SpineIndex ?? 0 );
        var view = new StackPanel
        {
            Margin = new( row.Entry.Depth * StudioLayout.Number( "ContentsDialog.LevelIndent", this ), 0, 0, 0 ),
            Children =
            {
                Text( row.Entry.Label.Length > 0 ? row.Entry.Label : EpubStructureText.ContentsEntryWithoutLabel ),
                Text( row.BeforePreviousInSpine ? ControlsText.Format( EpubStructureText.ContentsRowBeforePrevious, details ) : details, StudioClasses.Muted )
            }
        };
        if ( row.Problem is { } problem )
        {
            view.Children.Add( Text( problem, row.Blocking ? StudioClasses.FileError : StudioClasses.Muted ) );
        }

        AutomationProperties.SetName( view, ControlsText.Format( EpubStructureText.ContentsRowAccessibleName, row.Entry.Label, row.Entry.Depth + 1, details, row.Problem ?? "" ) );
        return view;
    }
}
