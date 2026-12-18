using System.Globalization;
using static Vipl.BookProof.References.CslVocabulary;

namespace Vipl.BookProof.References;

/// <summary>One cited item of a citation cluster, with the locator, affixes and author suppression of that citation.</summary>
public sealed record CslCite( string ItemId, string? Locator = null, string? LocatorLabel = null, string? Prefix = null, string? Suffix = null,
    bool SuppressAuthor = false )
{
    /// <summary>The cite of a project citation item; its locator type is the CSL locator label (page, chapter, section …).</summary>
    public static CslCite FromCitationItem( CitationItem item ) =>
        new( CslItemData.IdOf( item.Key ), item.LocatorValue, item.LocatorType, item.Prefix, item.Suffix, item.SuppressAuthor );
}

/// <summary>
/// A citation cluster in reading order. A note style uses <see cref="NoteNumber"/> (1 or more) for near-note positions and the
/// first reference's note number; 0 means the cluster is not in a note.
/// </summary>
public sealed record CslCluster( string Id, ImmutableArray<CslCite> Cites, int NoteNumber = 0 )
{
    public static CslCluster FromOccurrence( CitationOccurrence occurrence, int noteNumber = 0 ) =>
        new( occurrence.Id.ToString( "D" ), [ .. occurrence.Items.Select( CslCite.FromCitationItem ) ], noteNumber );

    public bool Equals( CslCluster? other ) => other is not null && Id == other.Id && NoteNumber == other.NoteNumber && ContentEquality.Same( Cites, other.Cites );

    public override int GetHashCode() => HashCode.Combine( Id, NoteNumber, ContentEquality.Hash( Cites ) );
}

/// <summary>
/// What to render: the style, the items, and the citation clusters in reading order (the caller orders them by spine and
/// position). The bibliography holds the cited items and, after them, any explicitly included uncited items.
/// </summary>
public sealed record CslRenderRequest( CslStyle Style, ImmutableArray<CslItemData> Items, ImmutableArray<CslCluster> Clusters )
{
    /// <summary>The rendering language; null uses the style's default locale, or en-US.</summary>
    public string? Language { get; init; }

    /// <summary>A locale file the caller read, used instead of the bundled locale for the language.</summary>
    public CslLocale? Locale { get; init; }

    public ImmutableArray<string> UncitedItemIds { get; init; } = [];
}

/// <summary>A rendered citation cluster as a safe XHTML phrasing fragment and as plain text.</summary>
public sealed record CslRenderedCitation( string ClusterId, string Xhtml, string Text );

/// <summary>A rendered bibliography entry, in bibliography order, as a safe XHTML phrasing fragment and as plain text.</summary>
public sealed record CslBibliographyEntry( string ItemId, int CitationNumber, string Xhtml, string Text );

public sealed record CslRendering( string Language, ImmutableArray<CslRenderedCitation> Citations, ImmutableArray<CslBibliographyEntry> Bibliography,
    CslBibliographyLayout? BibliographyLayout, ImmutableArray<CslFinding> Findings );

/// <summary>
/// A deterministic CSL 1.0.2 processor for the subset that <see cref="CslVocabulary"/> lists. Rendering is a pure function of the
/// request: it reads no files and makes no network requests, its sorting uses <see cref="CslCollation"/> rather than the current
/// culture, and anything the style or data asks for that it does not render is reported in <see cref="CslRendering.Findings"/>.
/// It assigns citation numbers in bibliography order and positions (first, subsequent, ibid, ibid with locator, near note) in reading
/// order, disambiguates otherwise identical cites (<see cref="CslDisambiguation"/>), and groups and collapses the cites of a
/// cluster (<see cref="CslCiteGrouping"/>).
/// </summary>
public static class CslProcessor
{
    public static CslRendering Render( CslRenderRequest request, CancellationToken ct = default )
    {
        ct.ThrowIfCancellationRequested();
        if ( request.Items.Length > CslLimits.MaximumItems )
        {
            throw new InvalidDataException( ReferenceUiText.Format( ReferenceUiText.CslTooManyItems, CslLimits.MaximumItems ) );
        }
        return request.Clusters.Sum( cluster => ( long ) cluster.Cites.Length ) > CslLimits.MaximumCites
            ? throw new InvalidDataException( ReferenceUiText.Format( ReferenceUiText.CslTooManyCites, CslLimits.MaximumCites ) )
            : new CslRun( request, ct ).Render();
    }

    /// <summary>The state of one rendering request.</summary>
    private sealed class CslRun
    {
        private const int DefaultNearNoteDistance = 5;

        private readonly CslRenderRequest _request;
        private readonly CslStyle _style;
        private readonly CancellationToken _ct;
        private readonly CslFindingLog _findings = new();
        private readonly Dictionary<string, CslItemData> _items = new( StringComparer.Ordinal );
        private readonly CslLocaleChain _locale;
        private readonly CslEvaluator _evaluator;
        private readonly CslCollation _collation;

        internal CslRun( CslRenderRequest request, CancellationToken ct )
        {
            _request = request;
            _style = request.Style;
            _ct = ct;
            if ( request.Items.FirstOrDefault( item => !_items.TryAdd( item.Id, item ) ) is { } repeated )
            {
                throw new InvalidDataException( ReferenceUiText.Format( ReferenceUiText.CslDuplicateItem, repeated.Id ) );
            }
            _findings.AddRange( _style.Findings );
            _locale = CslLocaleChain.Build( _style, request.Language, request.Locale, _findings );
            _collation = CslCollation.For( _locale.Language );
            _evaluator = new( _style, _locale );
        }

        internal CslRendering Render()
        {
            var cited = CitedOrder();
            var included = new List<string>( cited );
            foreach ( var id in _request.UncitedItemIds )
            {
                if ( !_items.ContainsKey( id ) )
                {
                    _findings.Add( CslFindingKind.UnresolvedItem, id );
                }
                else if ( !included.Contains( id ) )
                {
                    included.Add( id );
                }
            }

            _evaluator.Numbers = Numbering( included );
            var bibliography = _style.Bibliography is { } element && element.Child( Elements.Sort ) is { } sort
                ? SortItems( included, sort, element )
                : included;
            _evaluator.Numbers = Numbering( bibliography );
            if ( CslDisambiguation.Applies( _style ) )
            {
                var citedItems = cited.ToHashSet( StringComparer.Ordinal );
                var disambiguation = new CslDisambiguation( _style, _items, [ .. bibliography.Where( citedItems.Contains ) ], DisambiguationForm, _ct );
                _evaluator.Disambiguation = disambiguation;
                _evaluator.YearSuffixes = disambiguation.Run();
            }

            var citations = RenderClusters();
            var entries = _style.Bibliography is null ? [] : RenderBibliography( bibliography );
            return new( _locale.Language, citations, entries, _style.BibliographyLayout, _findings.ToImmutable() );
        }

        private static Dictionary<string, int> Numbering( IReadOnlyList<string> order ) =>
            order.Select( ( id, index ) => ( id, index ) ).ToDictionary( entry => entry.id, entry => entry.index + 1, StringComparer.Ordinal );

        /// <summary>The cited items in the order of their first citation; a cite of an unknown item is reported.</summary>
        private List<string> CitedOrder()
        {
            var order = new List<string>();
            var seen = new HashSet<string>( StringComparer.Ordinal );
            foreach ( var cite in _request.Clusters.SelectMany( cluster => cluster.Cites ) )
            {
                if ( !_items.ContainsKey( cite.ItemId ) )
                {
                    _findings.Add( CslFindingKind.UnresolvedItem, cite.ItemId );
                }
                else if ( seen.Add( cite.ItemId ) )
                {
                    order.Add( cite.ItemId );
                }
            }
            return order;
        }

        private List<string> SortItems( List<string> ids, CslElement sort, CslElement context )
        {
            var keys = ids.Select( id => SortValues( sort, context, _items[ id ], null ) ).ToList();
            return [ .. Enumerable.Range( 0, ids.Count ).Order( Comparer( keys, sort ) ).Select( index => ids[ index ] ) ];
        }

        private List<CslCiteState> SortCites( List<CslCiteState> states, CslElement sort )
        {
            var keys = states.Select( state => SortValues( sort, _style.Citation, _items[ state.Cite.ItemId ], state ) ).ToList();
            return [ .. Enumerable.Range( 0, states.Count ).Order( Comparer( keys, sort ) ).Select( index => states[ index ] ) ];
        }

        /// <summary>Compares by each key in turn, empty values last in either direction, then by the original order.</summary>
        private Comparer<int> Comparer( List<SortValue[]> keys, CslElement sort )
        {
            var descending = sort.ChildrenNamed( Elements.Key ).Select( key => key[ "sort" ] == "descending" ).ToArray();
            return Comparer<int>.Create( ( left, right ) =>
            {
                for ( var index = 0; index < descending.Length; index ++ )
                {
                    var a = keys[ left ][ index ];
                    var b = keys[ right ][ index ];
                    if ( a.IsEmpty || b.IsEmpty )
                    {
                        if ( a.IsEmpty != b.IsEmpty )
                            return a.IsEmpty ? 1 : - 1;
                        continue;
                    }
                    var order = a.CompareTo( b, _collation );
                    if ( order != 0 )
                        return descending[ index ] ? - order : order;
                }
                return left.CompareTo( right );
            } );
        }

        private SortValue[] SortValues( CslElement sort, CslElement context, CslItemData item, CslCiteState? cite )
        {
            _ct.ThrowIfCancellationRequested();
            return [ .. sort.ChildrenNamed( Elements.Key ).Select( key => SortValueOf( key, context, item, cite ) ) ];
        }

        private SortValue SortValueOf( CslElement key, CslElement context, CslItemData item, CslCiteState? cite )
        {
            var scope = new CslScope( item, cite, context, _ct )
            {
                SortKey = key,
                SuppressAuthorPending = false
            };
            if ( key[ "macro" ] is { } macro )
                return new( CslOutput.PlainText( _evaluator.Children( _style.Macros[ macro ].Children, scope ).Segments ), null, null );
            var variable = key[ "variable" ] ?? "";
            if ( item.Names.ContainsKey( variable ) )
            {
                var names = new CslElement( Elements.Names, ImmutableDictionary<string, string>.Empty.Add( "variable", variable ), [], "", key.Line );
                return new( CslOutput.PlainText( _evaluator.Render( names, scope ).Segments ), null, null );
            }
            if ( item.Dates.TryGetValue( variable, out var date ) )
                return new( null, null, CslDates.SortKey( date ) );
            if ( _evaluator.Variable( variable, scope ) is not { } value )
                return default;
            if ( long.TryParse( value, NumberStyles.None, CultureInfo.InvariantCulture, out var number ) )
                return new( null, number, null );
            return new( CslOutput.PlainText( CslOutput.RichText( value ) ), null, null );
        }

        /// <summary>The cite of an item that decides its ambiguity: its subsequent form without locator, affixes or author suppression.</summary>
        private string DisambiguationForm( string id ) => CslOutput.PlainText( Cite( new( new CslCite( id ), CslPosition.Subsequent, false, 0 ) ).Segments );

        /// <summary>A cite's output and the plain text of the first names it rendered.</summary>
        private ( List<CslSegment> Segments, string? Names ) Cite( CslCiteState state )
        {
            var scope = new CslScope( _items[ state.Cite.ItemId ], state, _style.Citation, _ct );
            var segments = _evaluator.Children( _style.Citation.Child( Elements.Layout )!.Children, scope ).Segments;
            return ( segments, scope.FirstNames );
        }

        private ImmutableArray<CslRenderedCitation> RenderClusters()
        {
            var layout = _style.Citation.Child( Elements.Layout )!;
            var nearNoteDistance = _style.Citation.Integer( "near-note-distance" ) ?? DefaultNearNoteDistance;
            var cited = new HashSet<string>( StringComparer.Ordinal );
            var firstNote = new Dictionary<string, int>( StringComparer.Ordinal );
            var lastNote = new Dictionary<string, int>( StringComparer.Ordinal );
            CslCite? previous = null;
            var previousClusterSize = 0;
            var rendered = ImmutableArray.CreateBuilder<CslRenderedCitation>();
            foreach ( var cluster in _request.Clusters )
            {
                _ct.ThrowIfCancellationRequested();
                var cites = cluster.Cites.Where( cite => _items.ContainsKey( cite.ItemId ) ).ToList();
                var states = new List<CslCiteState>();
                for ( var index = 0; index < cites.Count; index ++ )
                {
                    var cite = cites[ index ];
                    var first = cited.Add( cite.ItemId );
                    var sameAsPrevious = previous?.ItemId == cite.ItemId && ( index > 0 || previousClusterSize == 1 );
                    var position = first ? CslPosition.First : sameAsPrevious ? IbidPosition( cite, previous! ) : CslPosition.Subsequent;
                    var nearNote = _style.IsNoteStyle && cluster.NoteNumber > 0 && lastNote.TryGetValue( cite.ItemId, out var last ) &&
                        cluster.NoteNumber - last <= nearNoteDistance;
                    states.Add( new( cite, position, nearNote, first ? 0 : firstNote.GetValueOrDefault( cite.ItemId ) ) );
                    if ( cluster.NoteNumber > 0 )
                    {
                        firstNote.TryAdd( cite.ItemId, cluster.NoteNumber );
                        lastNote[ cite.ItemId ] = cluster.NoteNumber;
                    }
                    previous = cite;
                }
                previousClusterSize = cites.Count;

                if ( _style.Citation.Child( Elements.Sort ) is { } sort )
                {
                    states = SortCites( states, sort );
                }
                var segments = CslCiteGrouping.Join( _style.Citation, layout[ "delimiter" ], [ .. states.Select( ClusterCite ) ], _evaluator.Numbers, _evaluator.YearSuffixes );
                if ( states.Count > 0 && CslOutput.IsEmpty( segments ) )
                {
                    _findings.Add( CslFindingKind.EmptyOutput, cluster.Id );
                }
                rendered.Add( Finish( cluster.Id, layout, segments, ( id, xhtml, text ) => new CslRenderedCitation( id, xhtml, text ) ) );
            }
            return rendered.ToImmutable();
        }

        /// <summary>
        /// The position of a cite of the item cited immediately before: ibid when neither or both have the same locator, ibid with
        /// locator when only this cite has one or the locators differ, and subsequent when only the previous cite had one.
        /// </summary>
        private static CslPosition IbidPosition( CslCite cite, CslCite previous )
        {
            if ( cite.Locator is null )
                return previous.Locator is null ? CslPosition.Ibid : CslPosition.Subsequent;
            var same = previous.Locator == cite.Locator && ( previous.LocatorLabel ?? Page ) == ( cite.LocatorLabel ?? Page );
            return same ? CslPosition.Ibid : CslPosition.IbidWithLocator;
        }

        private CslClusterCite ClusterCite( CslCiteState state )
        {
            var ( segments, names ) = Cite( state );
            var withoutNames = state with
            {
                Cite = state.Cite with
                {
                    SuppressAuthor = true
                }
            };
            return new( state, WithAffixes( state, segments ), state.Cite.SuppressAuthor ? null : names, () => WithAffixes( state, Cite( withoutNames ).Segments ) );
        }

        private static List<CslSegment> WithAffixes( CslCiteState state, List<CslSegment> segments ) =>
            CslOutput.IsEmpty( segments ) ? segments : [ .. CslOutput.RichText( state.Cite.Prefix ?? "" ), .. segments, .. CslOutput.RichText( state.Cite.Suffix ?? "" ) ];

        private ImmutableArray<CslBibliographyEntry> RenderBibliography( List<string> order )
        {
            var bibliography = _style.Bibliography!;
            var layout = bibliography.Child( Elements.Layout )!;
            var entries = ImmutableArray.CreateBuilder<CslBibliographyEntry>();
            _evaluator.AuthorSubstitution = CslAuthorSubstitution.For( bibliography );
            try
            {
                foreach ( var id in order )
                {
                    entries.Add( RenderEntry( id, bibliography, layout ) );
                    _evaluator.AuthorSubstitution?.NextEntry();
                }
            }
            finally
            {
                _evaluator.AuthorSubstitution = null;
            }
            return entries.ToImmutable();
        }

        /// <summary>One bibliography entry, rendered after the entry before it so that subsequent-author-substitute can compare their names.</summary>
        private CslBibliographyEntry RenderEntry( string id, CslElement bibliography, CslElement layout )
        {
            _ct.ThrowIfCancellationRequested();
            var scope = new CslScope( _items[ id ], null, bibliography, _ct );
            List<CslSegment> segments;
            if ( bibliography[ "second-field-align" ] is not null && layout.Children.Length > 0 )
            {
                var field = _evaluator.Render( layout.Children[ 0 ], scope ).Segments;
                var rest = _evaluator.Children( layout.Children.Skip( 1 ), scope ).Segments;
                CslOutput.Display( field, "left-margin" );
                CslOutput.Display( rest, "right-inline" );
                segments = [ .. field, .. rest ];
            }
            else
            {
                segments = _evaluator.Children( layout.Children, scope ).Segments;
            }
            if ( CslOutput.IsEmpty( segments ) )
            {
                _findings.Add( CslFindingKind.EmptyOutput, id );
            }
            var number = _evaluator.Numbers[ id ];
            return Finish( id, layout, segments, ( item, xhtml, text ) => new CslBibliographyEntry( item, number, xhtml, text ) );
        }

        /// <summary>Applies the layout's formatting and affixes, then finishes punctuation and serializes the output.</summary>
        private T Finish<T>( string id, CslElement layout, List<CslSegment> segments, Func<string, string, string, T> create )
        {
            if ( !CslOutput.IsEmpty( segments ) )
            {
                CslOutput.Format( segments, layout );
                CslOutput.Affix( segments, layout[ "prefix" ], layout[ "suffix" ] );
            }
            var finished = CslOutput.Finish( segments, _locale.PunctuationInQuote, _locale.Term( "close-quote" ) ?? "" );
            return create( id, CslOutput.Xhtml( finished ), CslOutput.Text( finished ) );
        }
    }

    /// <summary>One sort key value: text compared by the collation, a number, or an ordinal key such as a date; all null when empty.</summary>
    private readonly record struct SortValue( string? Text, long? Number, string? Ordinal )
    {
        internal bool IsEmpty => string.IsNullOrEmpty( Text ) && Number is null && string.IsNullOrEmpty( Ordinal );

        internal int CompareTo( SortValue other, CslCollation collation )
        {
            if ( Number is { } number && other.Number is { } otherNumber )
                return number.CompareTo( otherNumber );
            if ( Ordinal is not null && other.Ordinal is not null )
                return string.CompareOrdinal( Ordinal, other.Ordinal );
            if ( Text is not null && other.Text is not null )
                return collation.Compare( Text, other.Text );
            return Kind.CompareTo( other.Kind );
        }

        private int Kind => Number is not null ? 0 : Ordinal is not null ? 1 : 2;
    }
}
