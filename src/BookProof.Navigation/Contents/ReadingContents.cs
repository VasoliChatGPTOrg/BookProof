using Vipl.BookProof.DocumentNavigation;
using Vipl.BookProof.EpubNavigation;
using UiDispatcher = Avalonia.Threading.Dispatcher;

namespace Vipl.BookProof.Navigation;

/// <summary>A reading-contents row: where it leads and the draft revision its heading position was read from.</summary>
public sealed record ContentsTarget( DocumentLocation Location, string Label, int Revision )
{
    /// <summary>The entry's position in the unfiltered contents.</summary>
    public int Index { get; init; } = - 1;
}

/// <summary>What a list shows of an entry. A branch is open or folded; an entry with nothing below it is neither.</summary>
public sealed record ContentsRow( string Label, string Path, string? ElementId, int Depth, bool Missing, bool? Folded );

/// <summary>
/// The contents of the book that is being read (#414): its entries, the branches that the reader folded and the entry that the reading place stands under. The book
/// panel, the picker of the Reading ribbon and the clean screen show this one state.
/// </summary>
public sealed class ReadingContents
{
    private readonly IBookNavigationHost _host;
    private readonly ReadingHistory _history;
    private readonly Action<string> _report;

    // An entry is known by what it says and where it leads, and entries that agree in that by their order.
    private readonly HashSet<( ContentsEntry Entry, int Occurrence )> _folded = [];
    private ImmutableArray<( ContentsEntry Entry, int Occurrence )> _keys = [];
    private ImmutableArray<ContentsEntry> _entries = [];
    private ImmutableHashSet<int> _missing = [];
    private Book? _book;
    private string? _identity;

    // The entry that the reader chose stands for its place as long as the reader stays there, also when another entry leads to the same place.
    private int _chosen = - 1;
    private bool _going;

    private Beginnings? _beginnings;

    /// <param name="host">The window that shows the book.</param>
    /// <param name="history">The places that the reader has been to.</param>
    /// <param name="report">Tells the reader that an entry leads to a place the book does not have.</param>
    public ReadingContents( IBookNavigationHost host, ReadingHistory history, Action<string> report )
    {
        ( _host, _history, _report ) = ( host, history, report );
        history.Arrived += () => Follow( true );
    }

    /// <summary>The entries, the folded branches or the current entry changed.</summary>
    public event Action? Changed;

    public BookSide Side { get; private set; }

    /// <summary>Where the entries lead, in their order.</summary>
    public ImmutableArray<ContentsTarget> Targets { get; private set; } = [];

    /// <summary>The entry that the reading place stands under, or -1 before the first one and while the reader is in the other book.</summary>
    public int Current { get; private set; } = - 1;

    public bool HasLevels { get; private set; }

    public string? BookName => _book?.Name;

    /// <summary>Whether headings stand in for a missing table of contents.</summary>
    public bool FromHeadings { get; private set; }

    /// <summary>The entries that lead to the current one, outermost first, ending with it.</summary>
    public ImmutableArray<string> CurrentPath => [ .. ContentsNavigation.Breadcrumb( _entries, Current ).Select( index => _entries[ index ].Label ) ];

    /// <summary>Reads the contents of the book being read and marks the entry of the reading place without navigating.</summary>
    public void Refresh()
    {
        var session = _host.Session;
        var state = session.Workspace;
        Side = session.BookFor( state.ActiveSide ) is not null ? state.ActiveSide : session.Project.After is not null ? BookSide.Revision : BookSide.Original;
        _book = session.BookFor( Side );
        var entries = _book is null ? [] : BookContents.Read( _book, Source );
        FromHeadings = _book is not null && !BookContents.Listed( _book );
        var keys = Keys( entries );
        var identity = _book is null ? null : Side + "\n" + _book.Name;
        if ( identity != _identity )
        {
            _identity = identity;
            _folded.Clear();
            ( _chosen, _going ) = ( - 1, false );
            _history.Clear();
        }
        else if ( _chosen >= 0 && ( _chosen >= keys.Length || keys[ _chosen ] != _keys[ _chosen ] ) )
        {
            ( _chosen, _going ) = ( - 1, false );
        }

        ( _entries, _keys, _beginnings ) = ( entries, keys, null );
        _missing = entries.IsEmpty ? [] : ContentsNavigation.MissingTargets( entries, path => HasDocument( path ) ? Source( path ) : null );
        HasLevels = Enumerable.Range( 0, entries.Length ).Any( index => ContentsNavigation.HasBranch( entries, index ) );
        Targets = [ .. entries.Select( ( entry, index ) => new ContentsTarget( Location( entry ), entry.Label, session.FindBuffer( Side, entry.Path )?.Revision ?? 0 )
        {
            Index = index
        } ) ];
        Current = Locate();
        Changed?.Invoke();
    }

    /// <summary>Marks the entry that the reading place stands under now. A jump also opens the branches that hide it.</summary>
    public void Follow( bool jumped = false )
    {
        var current = Locate();
        var opened = jumped && Unfold( current );
        if ( current == Current && !opened )
            return;
        Current = current;
        Changed?.Invoke();
    }

    /// <summary>The entries that a list shows: the matches of a filter with the entries they stand under, otherwise what no folded branch hides.</summary>
    public ImmutableArray<int> Shown( string? filter ) => string.IsNullOrWhiteSpace( filter ) ? ContentsNavigation.Open( _entries, IsFolded ) : ContentsNavigation.Filter( _entries, filter );

    /// <param name="index">The entry's position in the unfiltered contents.</param>
    /// <param name="folds">Whether branches can be folded. A filter shows all of them open.</param>
    public ContentsRow Row( int index, bool folds )
    {
        var entry = _entries[ index ];
        return new( entry.Label, entry.Path, entry.ElementId, entry.Depth, _missing.Contains( index ), folds && ContentsNavigation.HasBranch( _entries, index ) ? IsFolded( index ) : null );
    }

    /// <summary>The entry or the nearest one above it that a list shows.</summary>
    public int Visible( int index, ImmutableArray<int> shown ) => ContentsNavigation.Breadcrumb( _entries, index ).LastOrDefault( entry => shown.BinarySearch( entry ) >= 0, - 1 );

    public void Fold( int index, bool folded )
    {
        if ( folded ? _folded.Add( _keys[ index ] ) : _folded.Remove( _keys[ index ] ) )
        {
            Changed?.Invoke();
        }
    }

    public void FoldAll( bool folded )
    {
        _folded.Clear();
        if ( folded )
        {
            _folded.UnionWith( Enumerable.Range( 0, _entries.Length ).Where( index => ContentsNavigation.HasBranch( _entries, index ) ).Select( index => _keys[ index ] ) );
        }

        Changed?.Invoke();
    }

    /// <summary>Opens the branches that hide the current entry.</summary>
    public void RevealCurrent()
    {
        if ( Unfold( Current ) )
        {
            Changed?.Invoke();
        }
    }

    /// <summary>
    /// Goes to an entry, which the lists mark at once. When the jump is refused, the mark returns to where the reader still is. An entry whose document is missing leads nowhere, and
    /// one whose element is missing leads to the beginning of its document; the reader is told of both.
    /// </summary>
    public async Task GoAsync( ContentsTarget target )
    {
        ( _chosen, _going ) = ( target.Index, true );
        // The jump can fill a list anew that is still telling about its new selection.
        await UiDispatcher.Yield();
        if ( _host.Closed || _chosen != target.Index )
            return;
        try
        {
            Follow( true );
            var missing = _missing.Contains( target.Index );
            // A heading without an identifier is found by its position in the revision it was read from.
            var arrived = !HasDocument( target.Location.Path ) ||
                await _history.GoAsync( target.Location.SourceOffset is null ? target.Location : new ExplorerHeading( target.Location, target.Label, target.Revision ) );
            if ( missing && arrived && _chosen == target.Index )
            {
                _report( ControlsText.Format( ControlsText.TwoPartDetail, ControlsText.Format( NavigationText.ContentsMissingAnchor, target.Label ), Named( target.Location ) ) );
            }
        }
        catch ( Exception failure )
        {
            _host.Report( failure, ControlsText.Contents );
        }
        finally
        {
            if ( _chosen == target.Index )
            {
                _going = false;
                Follow();
            }
        }
    }

    private bool HasDocument( string path ) => _book?.FindDocument( path ) is not null;

    private static string Named( DocumentLocation target ) => target.ElementId is null ? target.Path : target.Path + "#" + target.ElementId;

    private bool IsFolded( int index ) => _folded.Contains( _keys[ index ] );

    private bool Unfold( int index )
    {
        var before = _folded.Count;
        _folded.ExceptWith( ContentsNavigation.Breadcrumb( _entries, index ).Where( above => above != index ).Select( above => _keys[ above ] ) );
        return _folded.Count < before;
    }

    private string Source( string path ) => _host.Session.FindBuffer( Side, path )?.ValidPreview ?? _book!.GetDocumentSource( path );

    private DocumentLocation Location( ContentsEntry entry ) => new( Side, entry.Path, entry.ElementId )
    {
        SourceOffset = entry.SourceOffset
    };

    private static ImmutableArray<( ContentsEntry Entry, int Occurrence )> Keys( ImmutableArray<ContentsEntry> entries )
    {
        Dictionary<ContentsEntry, int> seen = [];
        var keys = ImmutableArray.CreateBuilder<( ContentsEntry Entry, int Occurrence )>( entries.Length );
        foreach ( var entry in entries )
        {
            var named = entry with
            {
                SourceOffset = null
            };
            var occurrence = seen.GetValueOrDefault( named );
            seen[ named ] = occurrence + 1;
            keys.Add( ( named, occurrence ) );
        }

        return keys.MoveToImmutable();
    }

    private int Locate()
    {
        var state = _host.Session.Workspace;
        if ( _going && _chosen >= 0 )
            return _chosen;
        if ( _book is null || Side != state.ActiveSide )
            return - 1;
        var ( path, place, _ ) = DocumentPosition.Resolve( state, Side, state.ActivePath, _host.IsReading( Side ) );
        if ( path is null )
            return - 1;
        if ( _chosen >= 0 && ReadingHistory.Reaches( Targets[ _chosen ].Location, place ) )
            return _chosen;
        if ( place is not null && !ReadingHistory.IsUnnamed( place ) && ContentsNavigation.Find( _entries, path, place.ElementId, place.SourceOffset ) is >= 0 and var exact )
            return exact;
        return _entries.Count( entry => entry.Path == path ) switch
        {
            0 => ContentsNavigation.Before( _entries, [ .. _book.Documents.Select( document => document.Path ) ], path ),
            > 1 when place is not null && _host.Session.FindBuffer( Side, path ) is { } buffer => EntryAt( buffer, place ),
            _ => ContentsNavigation.Current( _entries, path, null, _ => null )
        };
    }

    /// <summary>The entry among those of one document, by the paragraphs that they and the place begin with.</summary>
    private int EntryAt( SourceBuffer buffer, DocumentLocation place )
    {
        var model = _host.Model( buffer );
        if ( _beginnings is not { } beginnings || ( beginnings.Path, beginnings.Revision ) != ( buffer.Path, buffer.Revision ) )
        {
            _beginnings = beginnings = new( buffer.Path, buffer.Revision, [] );
        }

        return ContentsNavigation.Current( _entries, buffer.Path, model.BlockToRead( place ), Start );

        int? Start( int index )
        {
            if ( !beginnings.Blocks.TryGetValue( index, out var start ) )
            {
                beginnings.Blocks[ index ] = start = model.BlockToRead( Location( _entries[ index ] ) );
            }

            return start;
        }
    }

    /// <summary>The paragraphs that entries begin with in one revision of a document, as far as they were asked for.</summary>
    private sealed record Beginnings( string Path, int Revision, Dictionary<int, int?> Blocks );
}
