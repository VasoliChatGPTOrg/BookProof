using System.Globalization;
using System.Text;
using static Vipl.BookProof.Core.CslVocabulary;

namespace Vipl.BookProof.Core;

/// <summary>How much of a given name a cite shows, from the family name alone to the full given name.</summary>
internal enum CslNameDetail
{
    Family, Initials, FullGiven
}

/// <summary>A name's place in an item: its name variable and its index in that variable's list.</summary>
internal readonly record struct CslNamePosition( string Variable, int Index );

/// <summary>What disambiguation added to the cites of one item: shown names, expanded given names and the disambiguate condition.</summary>
internal sealed record CslItemDisambiguation( int AddedNames, ImmutableDictionary<CslNamePosition, CslNameDetail> GivenNames, bool Condition )
{
    internal static readonly CslItemDisambiguation None = new( 0, ImmutableDictionary<CslNamePosition, CslNameDetail>.Empty, false );
}

/// <summary>
/// Disambiguates the cites of different items that would render alike, as CSL 1.0.2 "Disambiguation" orders the methods: names
/// hidden by et-al abbreviation are added one by one, given names are expanded by the givenname-disambiguation-rule, elements
/// with the disambiguate condition are rendered, and the cites that remain ambiguous get year suffixes in bibliography order.
/// A cite's ambiguity is decided on its subsequent form without locator or affixes, as the reference implementation does, so the
/// short form of a note style is disambiguated. The rules other than by-cite expand ambiguous names everywhere, before the other
/// methods. Names and given names change only cites; the disambiguate condition and the year suffix also apply in the
/// bibliography. Every step is a pure function of the style, the items and their order, within <see cref="CslLimits"/>.
/// </summary>
internal sealed class CslDisambiguation
{
    /// <summary>The fewest names an added-names step shows; the et-al rule shows at least one.</summary>
    private const int FirstAddedName = 2;

    private const int SuffixLetters = 26;

    /// <summary>The character that separates the parts of a name key; it does not occur in rendered names.</summary>
    private const char KeySeparator = '\u001f';

    /// <summary>The characters that separate given names and their initials: "J.-P. Sartre" has the given names J and P.</summary>
    private static readonly char[] GivenNameSeparators = [ ' ', '.', '-', '\u00a0' ];

    private readonly IReadOnlyDictionary<string, CslItemData> _items;
    private readonly ImmutableArray<string> _cited;
    private readonly Func<string, string> _render;
    private readonly CancellationToken _ct;
    private readonly bool _addNames;
    private readonly bool _addGivenNames;
    private readonly bool _addYearSuffix;
    private readonly bool _condition;
    private readonly bool _byCite;
    private readonly bool _primaryNamesOnly;
    private readonly bool _initialsOnly;
    private readonly Dictionary<string, CslItemDisambiguation> _states = new( StringComparer.Ordinal );
    private readonly Dictionary<string, CslNameDetail> _people = new( StringComparer.Ordinal );
    private readonly Dictionary<string, string> _texts = new( StringComparer.Ordinal );
    private readonly Dictionary<string, int> _textCounts = new( StringComparer.Ordinal );
    private int _renders;

    /// <param name="style">The CSL style whose disambiguation options apply.</param>
    /// <param name="items">The records indexed by their citation item IDs.</param>
    /// <param name="cited">The cited items in bibliography order, which orders the year suffixes.</param>
    /// <param name="render">The plain text of an item's cite in the form that decides ambiguity, with the current disambiguation.</param>
    /// <param name="ct">Cancels disambiguation work.</param>
    internal CslDisambiguation( CslStyle style, IReadOnlyDictionary<string, CslItemData> items, ImmutableArray<string> cited, Func<string, string> render,
        CancellationToken ct )
    {
        _items = items;
        _cited = cited;
        _render = render;
        _ct = ct;
        var citation = style.Citation;
        _addNames = citation.IsTrue( "disambiguate-add-names" );
        _addGivenNames = citation.IsTrue( "disambiguate-add-givenname" );
        _addYearSuffix = citation.IsTrue( "disambiguate-add-year-suffix" );
        _condition = style.UsesDisambiguateCondition;
        var stated = citation[ "givenname-disambiguation-rule" ];
        var rule = stated is not null && SupportedValues[ "givenname-disambiguation-rule" ].Contains( stated ) ? stated : ByCiteRule;
        _byCite = rule == ByCiteRule;
        _primaryNamesOnly = PrimaryNameRules.Contains( rule );
        _initialsOnly = InitialsOnlyRules.Contains( rule );
    }

    /// <summary>Whether the style asks for any disambiguation.</summary>
    internal static bool Applies( CslStyle style ) =>
        style.Citation.IsTrue( "disambiguate-add-names" ) || style.Citation.IsTrue( "disambiguate-add-givenname" ) ||
        style.Citation.IsTrue( "disambiguate-add-year-suffix" ) || style.UsesDisambiguateCondition;

    /// <summary>Disambiguates the cited items and returns their year suffixes by item ID.</summary>
    internal IReadOnlyDictionary<string, string> Run()
    {
        if ( _addGivenNames && !_byCite )
        {
            ExpandAmbiguousNamesEverywhere();
        }
        foreach ( var id in _cited )
        {
            Rerender( id );
        }

        if ( _addNames || _addGivenNames && _byCite )
        {
            foreach ( var group in AmbiguousGroups() )
            {
                AddNamesAndGivenNames( group );
            }
        }
        if ( _condition )
        {
            foreach ( var group in AmbiguousGroups() )
            {
                ApplyCondition( group );
            }
        }
        return _addYearSuffix ? YearSuffixes() : new Dictionary<string, string>();
    }

    internal int AddedNames( string id ) => State( id ).AddedNames;

    internal bool Condition( string id ) => State( id ).Condition;

    /// <summary>The detail a cite of the item shows for the name at the position: the most that any disambiguation step asked for.</summary>
    internal CslNameDetail Detail( string id, CslNamePosition position, CslName name )
    {
        var expandedEverywhere = _people.Count > 0 && ( !_primaryNamesOnly || position.Index == 0 ) && IsPersonal( name );
        var detail = expandedEverywhere && _people.TryGetValue( PersonKey( name ), out var everywhere ) ? everywhere : CslNameDetail.Family;
        return State( id ).GivenNames.TryGetValue( position, out var cite ) && cite > detail ? cite : detail;
    }

    /// <summary>
    /// The name options that show the detail: a short name becomes a long name with initials (when the style initializes) or
    /// with its given name, and initials become the given name, unless the rule limits expansion to initials.
    /// </summary>
    internal CslNameOptions Expand( CslNameOptions options, CslNameDetail detail )
    {
        var initializes = options is { Initialize: true, InitializeWith: not null };
        var styled = options.Form == "short" ? CslNameDetail.Family : initializes ? CslNameDetail.Initials : CslNameDetail.FullGiven;
        var wanted = _initialsOnly && detail > CslNameDetail.Initials ? CslNameDetail.Initials : detail;
        if ( wanted == CslNameDetail.Initials && !initializes )
        {
            wanted = _initialsOnly ? styled : CslNameDetail.FullGiven;
        }
        return wanted <= styled ? options : options with
        {
            Form = "long",
            Initialize = wanted == CslNameDetail.Initials
        };
    }

    private CslItemDisambiguation State( string id ) => _states.GetValueOrDefault( id ) ?? CslItemDisambiguation.None;

    /// <summary>
    /// The global rules: every name that shares its family name with another person of the cited items shows the least detail
    /// that tells it apart, whether or not its cite is ambiguous. The primary-name rules compare and expand only the first name of
    /// each list, so a co-author with the same family name does not expand it. A rule limited to initials leaves a name whose
    /// initials do not tell it apart as styled.
    /// </summary>
    private void ExpandAmbiguousNamesEverywhere()
    {
        var lists = _cited.SelectMany( id => _items[ id ].Names.Values ).ToList();
        List<CslName> expanded = _primaryNamesOnly
            ? [ .. lists.Where( list => !list.IsEmpty ).Select( list => list[ 0 ] ) ]
            : [ .. lists.SelectMany( list => list ) ];
        var detail = Distinguishing( expanded );
        foreach ( var name in expanded.Where( IsPersonal ) )
        {
            var needed = detail( name );
            if ( needed > CslNameDetail.Family && !( _initialsOnly && needed == CslNameDetail.FullGiven ) )
            {
                _people[ PersonKey( name ) ] = needed;
            }
        }
    }

    /// <summary>
    /// Adds hidden names to the ambiguous cites one at a time and, with the by-cite rule, expands their given names at each count.
    /// A cite that is still ambiguous when every name shows keeps the names and given names of the last step that told more cites
    /// of its group apart, or its earlier ones when no step did, and the later methods apply to it.
    /// </summary>
    private void AddNamesAndGivenNames( List<string> group )
    {
        var original = group.ToDictionary( id => id, State, StringComparer.Ordinal );
        var most = group.Max( id => _items[ id ].Names.Values.Select( list => list.Length ).DefaultIfEmpty().Max() );
        int[] counts = _addNames && most >= FirstAddedName ? [ .. Enumerable.Range( FirstAddedName, most - FirstAddedName + 1 ) ] : [ 0 ];

        var unresolved = group;
        var retained = original;
        var distinct = Distinct( group );
        foreach ( var count in counts )
        {
            if ( count > 0 )
            {
                foreach ( var id in unresolved )
                {
                    Set( id, State( id ) with
                    {
                        AddedNames = count
                    } );
                }
                unresolved = Ambiguous( unresolved );
            }
            if ( _addGivenNames && _byCite )
            {
                unresolved = ExpandGivenNames( unresolved );
            }
            if ( unresolved.Count == 0 )
                return;
            if ( Distinct( group ) > distinct )
            {
                distinct = Distinct( group );
                retained = unresolved.ToDictionary( id => id, State, StringComparer.Ordinal );
            }
        }
        foreach ( var id in unresolved )
        {
            Set( id, retained[ id ] );
        }
    }

    /// <summary>
    /// The by-cite rule: name position by position, the ambiguous cites show the least given-name detail that tells their names
    /// apart. An expansion that tells no more cites apart is taken back. Returns the cites that are still ambiguous.
    /// </summary>
    private List<string> ExpandGivenNames( List<string> unresolved )
    {
        var positions = unresolved
            .SelectMany( NamePositions )
            .Distinct()
            .OrderBy( position => position.Index )
            .ThenBy( position => position.Variable, StringComparer.Ordinal )
            .ToList();
        var distinct = Distinct( unresolved );
        foreach ( var position in positions )
        {
            if ( unresolved.Count == 0 )
                break;
            var detail = Distinguishing( unresolved.Select( id => NameAt( id, position ) ).OfType<CslName>() );
            var raised = new List<( string Id, CslItemDisambiguation Before )>();
            foreach ( var id in unresolved )
            {
                if ( NameAt( id, position ) is not { } name )
                    continue;
                var state = State( id );
                var needed = detail( name );
                if ( needed <= state.GivenNames.GetValueOrDefault( position ) )
                    continue;
                raised.Add( ( id, state ) );
                Set( id, state with
                {
                    GivenNames = state.GivenNames.SetItem( position, needed )
                } );
            }
            if ( raised.Count == 0 )
                continue;

            if ( Distinct( unresolved ) > distinct )
            {
                unresolved = Ambiguous( unresolved );
                distinct = Distinct( unresolved );
                continue;
            }
            foreach ( var ( id, before ) in raised )
            {
                Set( id, before );
            }
        }
        return unresolved;
    }

    /// <summary>The disambiguate condition holds for the ambiguous cites; a cite it does not disambiguate renders without it.</summary>
    private void ApplyCondition( List<string> group )
    {
        foreach ( var id in group )
        {
            Set( id, State( id ) with
            {
                Condition = true
            } );
        }
        foreach ( var id in Ambiguous( group ) )
        {
            Set( id, State( id ) with
            {
                Condition = false
            } );
        }
    }

    /// <summary>Year suffixes (a, b, … z, aa …) for the cites that remain ambiguous, in bibliography order within each group.</summary>
    private Dictionary<string, string> YearSuffixes()
    {
        var suffixes = new Dictionary<string, string>( StringComparer.Ordinal );
        foreach ( var group in AmbiguousGroups() )
        {
            for ( var index = 0; index < group.Count; index ++ )
            {
                suffixes[ group[ index ] ] = Letters( index );
            }
        }
        return suffixes;
    }

    private static string Letters( int index )
    {
        var letters = new StringBuilder();
        for ( var remaining = index + 1; remaining > 0; remaining = ( remaining - 1 ) / SuffixLetters )
        {
            letters.Insert( 0, ( char ) ( 'a' + ( remaining - 1 ) % SuffixLetters ) );
        }
        return letters.ToString();
    }

    /// <summary>The cited items whose cites render alike, in bibliography order of their first item and within each group.</summary>
    private List<List<string>> AmbiguousGroups() =>
    [
        .. _cited
            .GroupBy( id => _texts[ id ], StringComparer.Ordinal )
            .Where( group => group.Skip( 1 ).Any() )
            .Select( group => group.ToList() )
    ];

    /// <summary>How many different cites the items render.</summary>
    private int Distinct( List<string> ids ) => ids
        .Select( id => _texts[ id ] )
        .Distinct( StringComparer.Ordinal )
        .Count();

    private List<string> Ambiguous( List<string> ids ) => [ .. ids.Where( id => _textCounts[ _texts[ id ] ] > 1 ) ];

    private void Set( string id, CslItemDisambiguation state )
    {
        _states[ id ] = state;
        Rerender( id );
    }

    private void Rerender( string id )
    {
        _ct.ThrowIfCancellationRequested();
        _renders ++;
        if ( _renders > CslLimits.MaximumDisambiguationRenders )
        {
            throw new InvalidDataException( ErrorText.Format( ErrorText.CslDisambiguationBudgetExceeded, CslLimits.MaximumDisambiguationRenders ) );
        }
        if ( _texts.TryGetValue( id, out var previous ) )
        {
            _textCounts[ previous ] --;
        }
        var text = _render( id );
        _texts[ id ] = text;
        _textCounts[ text ] = _textCounts.GetValueOrDefault( text ) + 1;
    }

    private IEnumerable<CslNamePosition> NamePositions( string id ) =>
        _items[ id ].Names.SelectMany( pair => Enumerable.Range( 0, pair.Value.Length ).Select( index => new CslNamePosition( pair.Key, index ) ) );

    private CslName? NameAt( string id, CslNamePosition position ) =>
        _items[ id ].Names.TryGetValue( position.Variable, out var list ) && position.Index < list.Length ? list[ position.Index ] : null;

    /// <summary>
    /// For each of the names, the least detail that tells it apart from every other person among them: the family name when no one
    /// else has it, initials when no namesake shares them, and otherwise the full given name. A literal name is never expanded.
    /// </summary>
    private static Func<CslName, CslNameDetail> Distinguishing( IEnumerable<CslName> names )
    {
        var people = names
            .Where( IsPersonal )
            .DistinctBy( PersonKey, StringComparer.Ordinal )
            .ToList();
        var families = people.CountBy( FamilyKey, StringComparer.Ordinal ).ToDictionary( StringComparer.Ordinal );
        var initials = people.CountBy( InitialsKey, StringComparer.Ordinal ).ToDictionary( StringComparer.Ordinal );
        return name =>
        {
            if ( !IsPersonal( name ) || families.GetValueOrDefault( FamilyKey( name ) ) <= 1 )
                return CslNameDetail.Family;
            return initials.GetValueOrDefault( InitialsKey( name ) ) <= 1 ? CslNameDetail.Initials : CslNameDetail.FullGiven;
        };
    }

    private static bool IsPersonal( CslName name ) => !name.IsEmpty && string.IsNullOrWhiteSpace( name.Literal );

    private static string FamilyKey( CslName name ) => name.NonDroppingParticle + KeySeparator + name.Family;

    /// <summary>The first letter of each given name, so that "J. J." and "J.J." have the same initials.</summary>
    private static string InitialsKey( CslName name ) =>
        FamilyKey( name ) + KeySeparator + string.Concat( GivenNames( name ).Select( part => StringInfo.GetNextTextElement( part ).ToUpperInvariant() ) );

    /// <summary>A person's identity for disambiguation: the parts of the name, with the given names apart from spacing and periods.</summary>
    private static string PersonKey( CslName name ) =>
        string.Join( KeySeparator, FamilyKey( name ), string.Join( ' ', GivenNames( name ) ), name.DroppingParticle, name.Suffix );

    private static string[] GivenNames( CslName name ) => ( name.Given ?? "" ).Split( GivenNameSeparators, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries );
}
