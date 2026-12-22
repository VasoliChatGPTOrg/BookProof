using System.Xml;
using Vipl.BookProof.EpubNavigation;

namespace Vipl.BookProof.EpubStructure;

/// <summary>
/// The Structure pane (#463): the table of contents, the reading order and the files of the revision, with the blocks of the chosen document
/// and the links of the chosen file. One choice is followed across the lists, and the caret makes it too. A broken link is stated where it
/// stands. While the pane is shown it follows valid drafts, Undo and a new book. The commands and the editor of the structure make every
/// change, each one as one undoable step.
/// </summary>
public sealed class StructurePanel : DockedPane, IDisposable
{
    private const int MaximumColumns = 5;

    /// <summary>A list with the text that stands in its place while it has no rows.</summary>
    private sealed record Part( ListBox List, TextBlock Empty );

    private readonly IStructurePaneHost _host;
    private readonly IStructureEditor _editor;
    // Session: reset by Reset.
    private readonly LatestOperation _reading = new();
    // Session: reset by Reset.
    private readonly LatestOperation _following = new();
    // Session: reset by Reset.
    private readonly LatestOperation _dividing = new();
    private readonly TextBlock _note;
    private readonly TextBlock _drafts;
    private readonly StackPanel _structure;
    private readonly TextBlock _summary;
    private readonly TextBlock _details;
    private readonly Button _goTo;
    private readonly Button _nextProblem;
    private readonly Dictionary<StructureNodeKind, Part> _nodes;
    private readonly Part _blocks;
    private readonly Button _toPrevious;
    private readonly Button _toNext;
    private readonly Button _split;
    private readonly Part _links;

    /// <summary>The buttons that start a command, each with the command for what is chosen; null while there is nothing to act on.</summary>
    private readonly List<( Button Button, Func<string?> Command )> _commands = [];

    private StructureReading? _read;

    /// <summary>The chosen file, with the node that was chosen for it, or with a place in it that the caret or a block has given.</summary>
    private string? _path;
    private StructureNode? _node;
    private int? _offset;

    /// <summary>The blocks of the chosen document in the text that was read.</summary>
    private ChapterContent? _content;
    private ImmutableArray<( StructureRow Row, FileReference[] Places )> _linked = [];

    /// <summary>The list whose choice Go to opens, and how many places of one row of the links it has opened.</summary>
    private ListBox _last;
    private int _opened;

    /// <summary>While Go to opens a place, the caret goes there because of the choice, so the choice stays as it is.</summary>
    private readonly SuppressionScope _opening = new();

    /// <summary>The problem that was shown last.</summary>
    private string? _problem;

    /// <summary>The caret that was followed last, so the choice moves only when the caret does.</summary>
    private ( string Path, int? Offset )? _atCaret;

    public StructurePanel( IStructurePaneHost host, IStructureEditor editor, INameScope names ) : base( host, names, "StudioStructure" )
    {
        ArgumentNullException.ThrowIfNull( editor );
        ( _host, _editor ) = ( host, editor );
        _note = Named( "Note", Muted( EpubStructureText.StructureReading ) );
        _drafts = Named( "Drafts", Muted( "" ) );
        _summary = Named( "Summary", Muted( "" ) );
        _details = Named( "Details", Muted( "" ) );
        _goTo = Action( "GoTo", EpubStructureText.StructureOverviewGoTo, GoTo );
        _nextProblem = Action( "NextProblem", EpubStructureText.StructureNextProblem, ShowNextProblem );
        _nodes = new()
        {
            [ StructureNodeKind.Contents ] = List( "Contents", EpubStructureText.StructureOverviewContents, EpubStructureText.StructureNoContents, () => ChooseNode( StructureNodeKind.Contents ) ),
            [ StructureNodeKind.Spine ] = List( "Spine", EpubStructureText.StructureOverviewSpine, EpubStructureText.StructureOverviewEmpty, () => ChooseNode( StructureNodeKind.Spine ) ),
            [ StructureNodeKind.Manifest ] = List( "Files", EpubStructureText.StructureOverviewManifest, EpubStructureText.StructureOverviewEmpty, () => ChooseNode( StructureNodeKind.Manifest ) )
        };
        _blocks = List( "Blocks", EpubStructureText.StructureBlocks, EpubStructureText.StructureNoBlocks, ChooseBlocks );
        _blocks.List.SelectionMode = SelectionMode.Multiple;
        _toPrevious = Action( "BlocksToPrevious", EpubStructureText.MoveBlocksToPreviousDocument, () => MoveBlocks( - 1 ) );
        _toNext = Action( "BlocksToNext", EpubStructureText.MoveBlocksToNextDocument, () => MoveBlocks( 1 ) );
        _split = Action( "Split", EpubStructureText.SplitBeforeBlock, Split );
        _links = List( "Links", EpubStructureText.StructureLinks, EpubStructureText.StructureNoLinks, ChooseLinks );
        _last = _nodes[ StructureNodeKind.Spine ].List;
        _structure = new()
        {
            Classes = { StudioClasses.DialogForm },
            Children =
            {
                _summary,
                _details,
                Wrap( _goTo, _nextProblem ),
                Columns(
                    Column( EpubStructureText.StructureOverviewContents,
                        _nodes[ StructureNodeKind.Contents ],
                        Command( "EditContents", EpubStructureText.EditTableOfContents, () => ContentsCommands.Edit ),
                        Command( "GenerateContents", EpubStructureText.RibbonGenerateToc, () => ContentsCommands.Generate ),
                        Command( "PageList", EpubStructureText.RibbonPageList, () => ContentsCommands.PageList ) ),
                    Column( EpubStructureText.StructureOverviewSpine,
                        _nodes[ StructureNodeKind.Spine ],
                        Command( "MoveEarlier", EpubStructureText.MoveEarlierInSpine, () => HasNeighbor( - 1 ) ? ForFile( EpubFileCommands.MoveUp ) : null ),
                        Command( "MoveLater", EpubStructureText.MoveLaterInSpine, () => HasNeighbor( 1 ) ? ForFile( EpubFileCommands.MoveDown ) : null ),
                        Command( "Merge", EpubStructureText.MergeWithNextDocument, () => HasNeighbor( 1 ) ? ForFile( EpubFileCommands.MergeNext ) : null ),
                        Command( "Add", EpubStructureText.AddDocument, () => ForFile( EpubFileCommands.Add ) ) ),
                    Column( EpubStructureText.StructureOverviewManifest,
                        _nodes[ StructureNodeKind.Manifest ],
                        Command( "Rename", EpubStructureText.RenameFile, () => ForFile( EpubFileCommands.Rename ) ),
                        Command( "Remove", EpubStructureText.RemoveFile, () => ForFile( EpubFileCommands.Remove ) ),
                        Command( "EditManifest", EpubStructureText.StructureOverviewEditManifest, () => PackageCommands.Manifest ) ),
                    Column( EpubStructureText.StructureBlocks, _blocks, _toPrevious, _toNext, _split ),
                    Column( EpubStructureText.StructureLinks, _links ) )
            }
        };
        Content.Children.AddRange( [ _note, _drafts, _structure ] );
        ShowStructure( null, EpubStructureText.StructureReading );
    }

    protected override object Source => ( _host.Session, _host.Session.Project.After, _host.Session.ChangeVersion );

    /// <summary>The place that Go to opens; null when what is chosen leads nowhere.</summary>
    private DocumentLocation? Target
    {
        get
        {
            if ( _last == _links.List )
                return Links is { } places ? At( places[ _opened % places.Length ].From, places[ _opened % places.Length ].Start ) : null;
            if ( _last == _blocks.List )
                return Blocks is [ var block, .. ] ? At( _content!.Path, block.Start ) : null;
            var node = _nodes.Where( part => part.Value.List == _last ).Select( part => Chosen( part.Key ) ).FirstOrDefault();
            return ( node?.Path ?? _path ) is { } path && _read?.Book.FindResource( path ) is not null
                ? new( BookSide.Revision, path, node?.Problem is null ? node?.ElementId : null )
                : null;

            static DocumentLocation At( string path, int offset ) => new( BookSide.Revision, path )
            {
                SourceOffset = offset
            };
        }
    }

    /// <summary>The chosen blocks in document order.</summary>
    private SourceElement[] Blocks => _content is { } content ? [ .. _blocks.List.Selection.SelectedIndexes.Order().Select( index => content.Blocks[ index ] ) ] : [];

    /// <summary>The places of the chosen links.</summary>
    private FileReference[]? Links => _linked.ElementAtOrDefault( _links.List.SelectedIndex ).Places;

    private StructureNode? Chosen( StructureNodeKind kind ) => _read?.Structure.Of( kind ).ElementAtOrDefault( _nodes[ kind ].List.SelectedIndex );

    private ( string Path, int? Offset )? Caret => _read is { } read && _host.Caret is { } caret && read.Book.FindResource( caret.Path ) is not null
        ? ( caret.Path, read.Book.GetResourceSource( caret.Path ) == caret.Source ? caret.Offset : null )
        : null;

    /// <summary>Lets go of a replaced book, so none of its files and places is offered while those of the next one are read.</summary>
    public void Reset()
    {
        _reading.Cancel();
        _following.Cancel();
        ( _atCaret, _problem ) = ( null, null );
        ShowStructure( null, EpubStructureText.StructureReading );
        ReadAgain();
    }

    protected override Task ReadAsync() => _reading.RunAsync( ReadStructureAsync );

    private async Task ReadStructureAsync( LatestOperation.Ticket ticket )
    {
        if ( _read is not null )
        {
            await _host.WaitForPauseAsync( ticket.Token );
        }

        var session = _host.Session;
        if ( session.Project.After is not { IsEpub: true } revision )
        {
            ShowStructure( null, EpubStructureText.OpenAnEPUBRevisionToChangeItsFiles );
            return;
        }

        var read = await StructureReading.ReadAsync( session, revision, _read, ticket.Token );
        if ( ticket.IsCurrent )
        {
            ShowStructure( read, "" );
            Follow();
        }
    }

    /// <summary>
    /// Shows what was read, or says why there is nothing to show. What was chosen stays chosen, and a file also under another name: it is found
    /// again by the ID it has in the manifest.
    /// </summary>
    private void ShowStructure( StructureReading? read, string without )
    {
        var file = ( _nodes[ StructureNodeKind.Manifest ].List.SelectedItem as StructureRow )?.Id;
        _read = read;
        ( _node, _offset ) = ( read?.Structure.Nodes.FirstOrDefault( node => node.Id == _node?.Id ), null );
        _note.Text = without;
        _note.IsVisible = read is null;
        _structure.IsVisible = read is not null;
        ShowDrafts();
        ShowFile( _node is null ? ( read?.Structure.Manifest.FirstOrDefault( node => node.Id == file ) ?? read?.Structure.Spine.FirstOrDefault() )?.Path : _node.Path );
        _summary.Text = read is null ? "" : ControlsText.Format( EpubStructureText.StructureOverviewSummary, read.Structure.Contents.Length, read.Structure.Spine.Length, read.Structure.Manifest.Length, Problems().Length );
    }

    private void ShowDrafts()
    {
        var invalid = _host.Session.Buffers.Where( buffer => buffer is { Side: BookSide.Revision, Error: not null } ).Select( buffer => buffer.Path ).ToArray();
        _drafts.Text = invalid.Length > 0 ? ControlsText.Format( EpubStructureText.StructureDraftInvalid, string.Join( ", ", invalid ) )
            : _read?.Refusal is { } refusal ? ControlsText.Format( EpubStructureText.StructureDraftOfPackage, refusal )
            : "";
        _drafts.IsVisible = _read is not null && _drafts.Text.Length > 0;
    }

    private void ChooseNode( StructureNodeKind kind )
    {
        _last = _nodes[ kind ].List;
        ( _node, _offset ) = ( Chosen( kind ), null );
        ShowFile( _node?.Path );
    }

    private void ChooseBlocks()
    {
        _last = _blocks.List;
        ( _node, _offset ) = ( null, Blocks.FirstOrDefault()?.Start );
        ShowNodes();
        ShowAvailability();
    }

    private void ChooseLinks()
    {
        ( _last, _opened ) = ( _links.List, 0 );
        ShowAvailability();
    }

    /// <summary>Follows a file across the lists, and then its blocks as soon as they are read.</summary>
    private void ShowFile( string? path )
    {
        _dividing.Cancel();
        var other = path != _path;
        _path = path;
        _linked = _read is { } read && path is not null ? StructureRows.Links( read, path ) : [];
        StructureRow[] links = [ .. _linked.Select( link => link.Row ) ];
        Show( _links, links, other ? 0 : Kept( _links, links ) );
        if ( other )
        {
            ( _content, _opened ) = ( null, 0 );
        }

        ShowPlace();
        if ( _read?.Book.FindDocument( path )?.Serialize() is { } source && source != _content?.Source )
        {
            _host.Events.Start( () => _dividing.RunAsync( ticket => ReadBlocksAsync( path!, source, ticket ) ) );
        }
    }

    private async Task ReadBlocksAsync( string path, string source, LatestOperation.Ticket ticket )
    {
        var content = await Task.Run( Read, ticket.Token );
        if ( ticket.IsCurrent )
        {
            _content = content;
            ShowPlace();
        }

        return;

        // A document that is not well-formed has no blocks to work with.
        ChapterContent? Read()
        {
            try
            {
                return ChapterContent.Read( path, source, ticket.Token );
            }
            catch ( XmlException )
            {
                return null;
            }
        }
    }

    /// <summary>Shows the chosen file and place in the lists.</summary>
    private void ShowPlace()
    {
        ShowNodes();
        var place = _offset ?? ( _node is { ElementId: { } id } ? _content?.OffsetOf( id ) : null );
        var block = place is { } offset ? _content?.BlocksAt( offset, offset ).FirstOrDefault() : null;
        StructureRow[] blocks = _content is null ? [] : StructureRows.Blocks( _content );
        Show( _blocks, blocks, block is null ? Kept( _blocks, blocks ) : _content!.Blocks.IndexOf( block ) );
        _details.Text = _read is null || _path is null ? "" : StructureRows.Details( _read, _path, _content );
        ShowAvailability();
    }

    private void ShowNodes()
    {
        foreach ( var ( kind, part ) in _nodes )
        {
            var chosen = _node?.Kind == kind ? _node : Leading( kind, part.List.SelectedItem as StructureRow );
            Show( part, _read is null ? [] : StructureRows.Nodes( _read, kind ), chosen is null ? - 1 : _read!.Structure.Of( kind ).IndexOf( chosen ) );
        }
    }

    /// <summary>The row that stays chosen when others take the place of the rows; the first one when it is gone.</summary>
    private static int Kept( Part part, StructureRow[] rows ) => Math.Max( 0, Array.FindIndex( rows, row => row.Id == ( part.List.SelectedItem as StructureRow )?.Id ) );

    /// <summary>
    /// The node that leads to the chosen file, first of all the one that is chosen already. Of several entries in the contents it is the last one
    /// at or before the chosen place.
    /// </summary>
    private StructureNode? Leading( StructureNodeKind kind, StructureRow? chosen )
    {
        StructureNode[] leading = [ .. _read?.Structure.Leading( kind, _path ) ?? [] ];
        return kind == StructureNodeKind.Contents && _offset is { } offset && _content is { } content
            ? leading.Where( node => content.OffsetOf( node.ElementId ) <= offset ).MaxBy( node => content.OffsetOf( node.ElementId ) )
            : leading.FirstOrDefault( node => node.Id == chosen?.Id ) ?? leading.FirstOrDefault();
    }

    protected override void Follow()
    {
        ShowDrafts();
        ShowAvailability();
        if ( _read is not null )
        {
            _host.Events.Start( () => _following.RunAsync( FollowCaretAsync ) );
        }
    }

    /// <summary>Chooses the document and the place that the caret has moved to. In a text that was not read yet only the document is known.</summary>
    private async Task FollowCaretAsync( LatestOperation.Ticket ticket )
    {
        await _host.WaitForPauseAsync( ticket.Token );
        if ( _opening.Suppressed || Caret is not { } caret || caret == _atCaret )
            return;
        _atCaret = caret;
        ( _node, _offset ) = ( null, caret.Offset );
        ShowFile( caret.Path );
    }

    private void ShowAvailability()
    {
        foreach ( var ( button, command ) in _commands )
        {
            Offer( button, command() );
        }

        var current = Blocks.Length > 0 && _host.Session.StillHolds( _content!.Path, _content.Source );
        _toPrevious.IsEnabled = current && HasNeighbor( - 1 );
        _toNext.IsEnabled = current && HasNeighbor( 1 );
        _split.IsEnabled = current && !_blocks.List.Selection.SelectedIndexes.Contains( 0 );
        _goTo.IsEnabled = Target is not null;
        _nextProblem.IsEnabled = Problems().Length > 0;
    }

    private bool HasNeighbor( int direction ) => _path is { } path && _read is { } read && BookFiles.Neighbor( read.Book, path, direction ) is not null;

    private string? ForFile( string command ) => _path is { } path ? EpubFileCommands.For( command, path ) : null;

    private ( StructureNodeKind Kind, StructureRow Row )[] Problems() => [ .. _nodes.SelectMany( part => part.Value.List.Items.OfType<StructureRow>(), ( part, row ) => ( part.Key, row ) ).Where( item => item.row.Problem is not null ) ];

    /// <summary>Chooses the next node with a problem; after the last one it starts again. For a file with broken links it is the first of them.</summary>
    private void ShowNextProblem()
    {
        var problems = Problems();
        if ( problems.Length == 0 )
            return;
        var ( kind, row ) = problems[ ( Array.FindIndex( problems, problem => problem.Row.Id == _problem ) + 1 ) % problems.Length ];
        _problem = row.Id;
        ( _path, _offset ) = ( null, null );
        _node = _read!.Structure.Of( kind ).First( node => node.Id == row.Id );
        _last = ( _node.Problem is null ? _links : _nodes[ kind ] ).List;
        ShowFile( _node.Path );
    }

    private void GoTo()
    {
        if ( Target is not { } location )
            return;
        if ( !_read!.IsCurrent( location ) )
        {
            _host.Report( ControlsText.Format( EpubStructureText.StructurePlaceChanged, location.Path ) );
            return;
        }

        _host.Events.Start( OpenAsync );
        return;

        async Task OpenAsync()
        {
            using var opening = _opening.Enter();
            _opened += _last == _links.List ? 1 : 0;
            await _editor.OpenAsync( location );
            _atCaret = Caret;
        }
    }

    private void MoveBlocks( int direction )
    {
        if ( Blocks is [ var first, .. ] blocks )
        {
            _host.Events.Start( () => _editor.MoveBlocksAsync( new( _content!.Path, _content.Source, first.Start ), blocks[ ^ 1 ].End, direction ) );
        }
    }

    private void Split()
    {
        if ( Blocks is [ var first, .. ] )
        {
            _host.Events.Start( () => _editor.SplitAsync( new( _content!.Path, _content.Source, first.Start ) ) );
        }
    }

    private Part List( string name, string label, string empty, Action chosen )
    {
        var list = Rows<StructureRow>( name, StudioLayout.Number( "StructurePane.ListHeight" ), label, chosen, GoTo, View );
        list.Classes.Add( StudioClasses.StructureList );

        // The row may be chosen already in the list that the reader turns to.
        list.GotFocus += ( _, _ ) =>
        {
            _last = list;
            ShowAvailability();
        };
        return new( list, Named( name + "Empty", Muted( empty ) ) );

        static StackPanel View( StructureRow row )
        {
            var view = new StackPanel
            {
                Margin = new( row.Depth * StudioLayout.Number( "StructurePane.LevelIndent" ), 0, 0, 0 ),
                Children = { WrappedText( row.Text ) }
            };
            if ( row.Problem is not null )
            {
                var problem = WrappedText( row.Problem );
                problem.Classes.Add( StudioClasses.FileError );
                view.Children.Add( problem );
            }

            return view;
        }
    }

    private void Show( Part part, StructureRow[] rows, int selected )
    {
        Show( part.List, rows, selected );
        part.List.IsVisible = rows.Length > 0;
        part.Empty.IsVisible = rows.Length == 0;
    }

    private Button Command( string name, string label, Func<string?> command )
    {
        var button = Action( name, label, () => Start( command() ) );
        _commands.Add( ( button, command ) );
        return button;
    }

    private static StackPanel Column( string title, Part part, params Control[] actions ) => new()
    {
        Classes = { StudioClasses.DialogForm },
        Children =
        {
            Heading( title ), part.Empty, part.List, Wrap( actions )
        }
    };

    /// <summary>As many columns side by side as there is room for, so the pane can be docked at the bottom as well as at a side.</summary>
    private static WrapPanel Columns( params Control[] columns )
    {
        var gap = StudioLayout.Number( "StructurePane.ColumnGap" );
        var panel = new WrapPanel
        {
            ItemSpacing = gap,
            LineSpacing = gap
        };
        panel.Children.AddRange( columns );
        panel.SizeChanged += ( _, args ) =>
        {
            var width = args.NewSize.Width + gap;
            var fitting = Math.Floor( width / ( StudioLayout.Number( "StructurePane.ColumnWidth" ) + gap ) );
            panel.ItemWidth = Math.Floor( width / Math.Clamp( fitting, 1, MaximumColumns ) - gap );
        };
        return panel;
    }

    public void Dispose()
    {
        _reading.Dispose();
        _following.Dispose();
        _dividing.Dispose();
    }
}
