namespace Vipl.BookProof.References;

/// <summary>
/// CSL 1.0.2 subsequent-author-substitute on the bibliography (#687, transferred #391 open point): the names of the first
/// cs:names element an entry renders are compared, name by name as rendered, with those of the entry before, and the matching
/// ones are replaced by the substitute as the rule says. It owns the names of the entry before, so the entries must be rendered
/// one after another in bibliography order.
/// <list type="bullet">
/// <item>complete-all (the default): when every rendered name matches, the whole name list, with its delimiters, "and" and
/// et al., becomes the substitute once; the affixes of the cs:names element and its label stay.</item>
/// <item>complete-each: on the same complete match, each name becomes the substitute.</item>
/// <item>partial-each: each name from the first up to the first that differs becomes the substitute.</item>
/// <item>partial-first: the first name becomes the substitute when it matches.</item>
/// </list>
/// </summary>
internal sealed class CslAuthorSubstitution( string substitute, string rule )
{
    internal const string CompleteAll = "complete-all", CompleteEach = "complete-each", PartialEach = "partial-each", PartialFirst = "partial-first";

    internal static readonly string[] Rules = [ CompleteAll, CompleteEach, PartialEach, PartialFirst ];

    private ImmutableArray<string> _previous = [];
    private ImmutableArray<string> _current = [];
    private bool _started;

    /// <summary>The substitution a bibliography element states, or null when it states none.</summary>
    internal static CslAuthorSubstitution? For( CslElement bibliography ) =>
        bibliography[ "subsequent-author-substitute" ] is { } substitute ? new( substitute, bibliography[ "subsequent-author-substitute-rule" ] ?? CompleteAll ) : null;

    internal string Substitute => substitute;

    /// <summary>Whether a complete match replaces the whole name list once rather than each name.</summary>
    internal bool ReplacesWholeList => rule == CompleteAll;

    /// <summary>
    /// Decides for the names element a bibliography entry renders first, from its rendered names in order, how many names from
    /// the first the substitute replaces: all on a complete match, the leading matching ones for partial-each, the first for
    /// partial-first, and none for any later names element of the entry, which keeps its names.
    /// </summary>
    internal int Replaced( ImmutableArray<string> names )
    {
        if ( _started )
            return 0;
        _started = true;
        _current = names;
        var leading = 0;
        while ( leading < names.Length && leading < _previous.Length && names[ leading ] == _previous[ leading ] )
        {
            leading ++;
        }
        return rule switch
        {
            PartialEach => leading,
            PartialFirst => Math.Min( leading, 1 ),
            _ => leading == names.Length && names.Length == _previous.Length ? leading : 0
        };
    }

    /// <summary>Moves to the next entry: the names this entry rendered first are what the next one is compared with.</summary>
    internal void NextEntry()
    {
        _previous = _current;
        _current = [];
        _started = false;
    }
}
