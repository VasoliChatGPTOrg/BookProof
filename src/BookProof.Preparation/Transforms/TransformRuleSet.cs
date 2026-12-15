namespace Vipl.BookProof.Preparation;

/// <summary>How a text rule reads its pattern: as literal text or as a .NET regular expression.</summary>
public enum TextMatchKind
{
    Literal, Regex
}

/// <summary>Which resources a rule reads: every XHTML content document of the book, or only the listed ones.</summary>
public enum TransformScopeKind
{
    AllContentDocuments, ListedResources
}

/// <summary>The resources a rule applies to; a listed scope names book-relative resource paths.</summary>
public sealed record TransformScope( TransformScopeKind Kind, ImmutableArray<string> Paths )
{
    public static TransformScope AllContentDocuments { get; } = new( TransformScopeKind.AllContentDocuments, [] );

    public ImmutableArray<string> Paths { get; } = Paths.IsDefault ? [] : Paths;

    public static TransformScope Listed( IEnumerable<string> paths ) => new( TransformScopeKind.ListedResources, [ .. paths ] );

    public bool Includes( string path ) => Kind == TransformScopeKind.AllContentDocuments || Paths.Contains( path, StringComparer.Ordinal );

    public bool Equals( TransformScope? other ) => other is not null && Kind == other.Kind && Paths.AsSpan().SequenceEqual( other.Paths.AsSpan() );

    public override int GetHashCode() => HashCode.Combine( Kind, Paths.Length );
}

/// <summary>
/// One ordered text rule. It finds literal text or a regular expression in the text of XHTML content documents and
/// replaces each match. A literal rule writes its replacement as given; a regular expression's replacement may write a
/// group of the match as $1 or ${name}, the whole match as $0 or $&amp;, and a dollar sign as $$.
/// </summary>
public sealed record TextTransformRule( string Id,
    string Name,
    bool Enabled,
    TextMatchKind Kind,
    string Pattern,
    string Replacement,
    bool MatchCase,
    bool WholeWord,
    TransformScope Scope )
{
    /// <summary>A new enabled rule with a fresh id that ignores case and reads every content document.</summary>
    public static TextTransformRule Create( string name, TextMatchKind kind, string pattern, string replacement ) =>
        new( TransformRuleSet.NewId(), name, true, kind, pattern, replacement, false, false, TransformScope.AllContentDocuments );
}

/// <summary>A rule that cannot run, with the reason in the interface language; the reason names the rule.</summary>
public sealed record TransformRuleProblem( string RuleId, string Message );

/// <summary>
/// An ordered set of transform rules, run in the order listed. The set is unlimited, and every edit returns a new set
/// that refuses a rule a rules file could not hold, so a set in memory can always be saved. Whether each rule can run
/// is a separate question <see cref="Validate"/> answers, so a set can be edited and kept while a rule is unfinished.
/// </summary>
public sealed class TransformRuleSet : IEquatable<TransformRuleSet>
{
    public const int MaximumIdLength = 64;
    public const int MaximumNameLength = 80;

    /// <summary>The longest pattern, and separately the longest replacement, one rule may hold.</summary>
    public const int MaximumTextLength = 4096;

    public static TransformRuleSet Empty { get; } = new( [] );

    public ImmutableArray<TextTransformRule> Rules { get; }

    /// <exception cref="InvalidDataException">A rule has a missing, unusable or repeated id, an unusable name or scope, or an overlong pattern or replacement.</exception>
    public TransformRuleSet( IEnumerable<TextTransformRule> rules )
    {
        ImmutableArray<TextTransformRule> listed = [ .. rules ];
        var ids = new HashSet<string>( StringComparer.Ordinal );
        foreach ( var rule in listed )
        {
            RequireStorable( rule );
            if ( !ids.Add( rule.Id ) )
            {
                throw new InvalidDataException( ErrorText.Format( PreparationText.TransformRuleIdNotValid, MaximumIdLength ) );
            }
        }

        Rules = listed;
    }

    public static string NewId() => Guid.NewGuid().ToString( "N" );

    public TextTransformRule? Find( string id ) => Rules.FirstOrDefault( rule => rule.Id == id );

    public TransformRuleSet Add( TextTransformRule rule ) => new( Rules.Add( rule ) );

    public TransformRuleSet Insert( int index, TextTransformRule rule ) => new( Rules.Insert( index, rule ) );

    public TransformRuleSet Remove( string id ) => new( Rules.RemoveAt( IndexOf( id ) ) );

    /// <summary>Moves a rule so that it runs at <paramref name="index"/> of the resulting order.</summary>
    public TransformRuleSet Move( string id, int index )
    {
        var from = IndexOf( id );
        ArgumentOutOfRangeException.ThrowIfNegative( index );
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual( index, Rules.Length );
        return new( Rules.RemoveAt( from ).Insert( index, Rules[ from ] ) );
    }

    public TransformRuleSet SetEnabled( string id, bool enabled ) => Replace( Rules[ IndexOf( id ) ] with
    {
        Enabled = enabled
    } );

    /// <summary>Replaces the rule with the same id, keeping its place in the order.</summary>
    public TransformRuleSet Replace( TextTransformRule rule ) => new( Rules.SetItem( IndexOf( rule.Id ), rule ) );

    /// <summary>Each rule that cannot run, with the reason; enabled or not, so an editor can mark every unfinished rule.</summary>
    public ImmutableArray<TransformRuleProblem> Validate() => Problems( Rules.Select( rule => ( rule.Id, TextRuleMatcher.Problem( rule ) ) ) );

    /// <summary>The rules that cannot run among rules of any kind, each given with its id and its reason or null.</summary>
    internal static ImmutableArray<TransformRuleProblem> Problems( IEnumerable<( string Id, string? Problem )> rules ) => [ .. rules
        .Where( entry => entry.Problem is not null )
        .Select( entry => new TransformRuleProblem( entry.Id, entry.Problem! ) ) ];

    public bool Equals( TransformRuleSet? other ) => other is not null && Rules.SequenceEqual( other.Rules );

    public override bool Equals( object? obj ) => Equals( obj as TransformRuleSet );

    public override int GetHashCode() => Rules.Length;

    private int IndexOf( string id )
    {
        for ( var index = 0; index < Rules.Length; index ++ )
        {
            if ( Rules[ index ].Id == id )
                return index;
        }

        throw new ArgumentException( ErrorText.Format( PreparationText.TransformRuleIdUnknown, id ), nameof( id ) );
    }

    private static void RequireStorable( TextTransformRule rule )
    {
        ArgumentNullException.ThrowIfNull( rule );
        ArgumentNullException.ThrowIfNull( rule.Pattern );
        ArgumentNullException.ThrowIfNull( rule.Replacement );
        ArgumentNullException.ThrowIfNull( rule.Scope );
        if ( !Enum.IsDefined( rule.Kind ) || !Enum.IsDefined( rule.Scope.Kind ) )
        {
            throw new ArgumentOutOfRangeException( nameof( rule ) );
        }

        RequireStorable( rule.Id, rule.Name, rule.Scope );
        if ( rule.Pattern.Length > MaximumTextLength || rule.Replacement.Length > MaximumTextLength )
        {
            throw new InvalidDataException( ErrorText.Format( PreparationText.TransformRuleTextTooLong, rule.Name, MaximumTextLength ) );
        }
    }

    /// <summary>What every kind of rule needs to be kept in a rules file: a usable id, a name, and a scope whose kind and paths agree.</summary>
    /// <exception cref="InvalidDataException">The id, the name or the scope is not usable.</exception>
    internal static void RequireStorable( string id, string name, TransformScope scope )
    {
        ArgumentNullException.ThrowIfNull( scope );
        if ( !Enum.IsDefined( scope.Kind ) )
        {
            throw new ArgumentOutOfRangeException( nameof( scope ) );
        }

        if ( id is not { Length: > 0 and <= MaximumIdLength } || !id.All( character => char.IsAsciiLetterOrDigit( character ) || character is '-' or '_' ) )
        {
            throw new InvalidDataException( ErrorText.Format( PreparationText.TransformRuleIdNotValid, MaximumIdLength ) );
        }

        if ( string.IsNullOrWhiteSpace( name ) || name.Length > MaximumNameLength || name.Any( char.IsControl ) )
        {
            throw new InvalidDataException( ErrorText.Format( PreparationText.TransformRuleNameNotValid, MaximumNameLength ) );
        }

        var paths = scope.Paths;
        var listed = scope.Kind == TransformScopeKind.ListedResources;
        if ( ( !listed && !paths.IsEmpty ) || paths.Any( string.IsNullOrWhiteSpace ) || paths.Distinct( StringComparer.Ordinal ).Count() != paths.Length )
        {
            throw new InvalidDataException( ErrorText.Format( PreparationText.TransformRuleScopeNotValid, name ) );
        }
    }
}
