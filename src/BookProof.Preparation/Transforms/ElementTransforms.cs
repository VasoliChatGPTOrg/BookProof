namespace Vipl.BookProof.Preparation;

/// <summary>What the rules that select elements have in common, whatever they change in the selected elements.</summary>
public interface IElementTransformRule
{
    string Id { get; }

    string Name { get; }

    bool Enabled { get; }

    /// <summary>The expression that chooses elements of XHTML content documents.</summary>
    string Selector { get; }

    TransformScope Scope { get; }
}

/// <summary>What one enabled rule did: the elements its selector chose and the changes it made among them.</summary>
public sealed record ElementTransformRuleSummary( string RuleId, string Name, int Elements, int Changes )
{
    /// <summary>The changes a rule proposes and the elements it selected, or null when the rule did not run.</summary>
    internal static ( int Changes, int Matches )? Found( ImmutableArray<ElementTransformRuleSummary> summaries, string ruleId ) =>
        summaries.FirstOrDefault( summary => summary.RuleId == ruleId ) is { } found ? ( found.Changes, found.Elements ) : null;
}

/// <summary>One resource a dry run of element rules read: its source before the first rule and its change count.</summary>
public sealed record ElementTransformResource( string Path, string Before, int Changes );

/// <summary>
/// An ordered set of rules that select elements, run in the order listed. A set refuses a rule a rules file could not
/// hold; whether each rule can run is a separate question <see cref="Validate"/> answers, so an unfinished rule can be kept.
/// </summary>
public abstract class ElementTransformRuleSet<TRule>
    where TRule : class, IElementTransformRule
{
    public ImmutableArray<TRule> Rules { get; }

    /// <param name="rules">The rules, run in the order listed.</param>
    /// <param name="maximumLength">The text length that the refusal of a too long rule names.</param>
    /// <param name="tooLong">Whether a rule holds more text than a rules file keeps for its kind.</param>
    /// <exception cref="InvalidDataException">A rule has a missing, unusable or repeated id, an unusable name or scope, or holds too much text.</exception>
    private protected ElementTransformRuleSet( IEnumerable<TRule> rules, int maximumLength, Func<TRule, bool> tooLong )
    {
        ImmutableArray<TRule> listed = [ .. rules ];
        var ids = new HashSet<string>( StringComparer.Ordinal );
        foreach ( var rule in listed )
        {
            ArgumentNullException.ThrowIfNull( rule );
            ArgumentNullException.ThrowIfNull( rule.Selector );
            TransformRuleSet.RequireStorable( rule.Id, rule.Name, rule.Scope );
            if ( tooLong( rule ) )
            {
                throw new InvalidDataException( ErrorText.Format( PreparationText.TransformRuleTextTooLong, rule.Name, maximumLength ) );
            }

            if ( !ids.Add( rule.Id ) )
            {
                throw new InvalidDataException( ErrorText.Format( PreparationText.TransformRuleIdNotValid, TransformRuleSet.MaximumIdLength ) );
            }
        }

        Rules = listed;
    }

    public TRule? Find( string id ) => Rules.FirstOrDefault( rule => rule.Id == id );

    /// <summary>Each rule that cannot run, with the reason; enabled or not, so an editor can mark every unfinished rule.</summary>
    public ImmutableArray<TransformRuleProblem> Validate() => TransformRuleSet.Problems( Rules.Select( rule => ( rule.Id, ProblemOf( rule ) ) ) );

    public override bool Equals( object? obj ) => obj is ElementTransformRuleSet<TRule> other && Rules.SequenceEqual( other.Rules );

    public override int GetHashCode() => Rules.Length;

    /// <summary>Why a rule cannot run, in the interface language and naming the rule, or null when it can.</summary>
    private protected abstract string? ProblemOf( TRule rule );

    /// <summary>Why a rule has nothing to select in: it has no selector, or lists no document.</summary>
    private protected static string? TargetProblem( TRule rule )
    {
        if ( rule.Selector.Trim().Length == 0 )
            return ErrorText.Format( PreparationText.CssRuleNeedsSelector, rule.Name );
        return rule.Scope is { Kind: TransformScopeKind.ListedResources, Paths.IsEmpty: true } ? ErrorText.Format( PreparationText.TransformRuleListsNoResources, rule.Name ) : null;
    }
}

/// <summary>A change a dry run of element rules proposes, which its preview numbers once every rule has run.</summary>
public interface IElementTransformFinding<out TFinding> : ITransformFinding
{
    /// <summary>The finding with its number and the numbers of the earlier changes it builds on.</summary>
    TFinding Numbered( int number, ImmutableArray<int> dependsOn );
}

/// <summary>What a completed dry run of element rules hands its preview: the numbered changes, how each is replayed, and what each resource and rule got.</summary>
internal sealed record ElementTransformResult<TFinding, TStep>( ImmutableArray<TFinding> Findings, ImmutableArray<TStep> Steps, ImmutableArray<ElementTransformResource> Resources,
    ImmutableArray<ElementTransformRuleSummary> Summaries );

/// <summary>
/// The immutable result of a dry run of element rules: every proposed change, numbered in rule order, then resource
/// order, then document order. A preview changes nothing; accepting returns copies of the previewed sources.
/// </summary>
public abstract class ElementTransformPreview<TRules, TFinding> : ITransformPreview
    where TFinding : IElementTransformFinding<TFinding>
{
    private EditingSession? Owner { get; }

    EditingSession? ITransformPreview.Owner => Owner;

    public TRules Rules { get; }

    public ImmutableArray<ElementTransformResource> Resources { get; }

    public ImmutableArray<TFinding> Findings { get; }

    public ImmutableArray<ElementTransformRuleSummary> RuleSummaries { get; }

    private protected ElementTransformPreview( EditingSession? owner, TRules rules, ImmutableArray<ElementTransformResource> resources, ImmutableArray<TFinding> findings,
        ImmutableArray<ElementTransformRuleSummary> summaries )
    {
        Owner = owner;
        Rules = rules;
        Resources = resources;
        Findings = findings;
        RuleSummaries = summaries;
    }

    public abstract ImmutableArray<SourceFileTransformation> AcceptAll( CancellationToken ct = default );

    public abstract ImmutableArray<SourceFileTransformation> Accept( IEnumerable<int> numbers, CancellationToken ct = default );

    /// <summary>The numbers of the later changes that build on a change.</summary>
    internal IEnumerable<int> Readers( int number ) => TransformPipeline.Readers( Findings, number );
}

/// <summary>A change of an element before its preview numbers it: where it sorts, what it shows, how it is replayed and the earlier changes it builds on.</summary>
internal sealed record ElementChange<TFinding, TStep>( int Rule, int Document, int Sequence, TFinding Finding, TStep Step, ImmutableArray<ElementChange<TFinding, TStep>> Earlier );

/// <summary>
/// What one dry run of element rules accumulates, whatever the rules change: the enabled rules, how many elements each
/// selected, and the changes in the order found, which <see cref="Complete"/> numbers in rule order, then document order.
/// </summary>
internal sealed class ElementTransformRun<TRule, TFinding, TStep>
    where TRule : class, IElementTransformRule
    where TFinding : IElementTransformFinding<TFinding>
{
    private readonly List<ElementChange<TFinding, TStep>> _changes = [];
    private readonly int[] _selected;

    internal ImmutableArray<TRule> Rules { get; }

    /// <param name="rules">The rules of the set in order; only the enabled ones run.</param>
    /// <param name="problem">Why a rule cannot run, or null.</param>
    /// <param name="paths">The paths of the documents of the dry run.</param>
    /// <exception cref="BookOperationRefusedException">An enabled rule cannot run or lists a resource that is not given.</exception>
    internal ElementTransformRun( IEnumerable<TRule> rules, Func<TRule, string?> problem, HashSet<string> paths )
    {
        Rules = [ .. rules.Where( rule => rule.Enabled ) ];
        foreach ( var rule in Rules )
        {
            if ( problem( rule ) is { } reason )
            {
                throw new BookOperationRefusedException( reason );
            }

            TransformPipeline.RequireListedDocuments( rule.Name, rule.Scope, paths );
        }

        _selected = new int[ Rules.Length ];
    }

    /// <summary>Reads each document that some enabled rule has in its scope, in the order given.</summary>
    internal void ReadEach( ImmutableArray<TransformSource> sources, Action<int, TransformSource> read, CancellationToken ct )
    {
        for ( var document = 0; document < sources.Length; document ++ )
        {
            ct.ThrowIfCancellationRequested();
            var source = sources[ document ];
            if ( Rules.Any( rule => rule.Scope.Includes( source.Path ) ) )
            {
                read( document, source );
            }
        }
    }

    /// <summary>The enabled rules that read a document, by their place in the order they run.</summary>
    internal IEnumerable<int> InScope( string path ) => Enumerable.Range( 0, Rules.Length ).Where( rule => Rules[ rule ].Scope.Includes( path ) );

    /// <summary>Counts one more element a rule selected.</summary>
    /// <exception cref="BookOperationRefusedException">The rule selected more elements than one preview lists.</exception>
    internal void Select( int rule, CancellationToken ct )
    {
        ct.ThrowIfCancellationRequested();
        if ( ++ _selected[ rule ] > TransformPipeline.MaximumMatchesPerRule )
        {
            throw new BookOperationRefusedException( ErrorText.Format( PreparationText.TransformRuleTooManyMatches, Rules[ rule ].Name, TransformPipeline.MaximumMatchesPerRule ) );
        }
    }

    internal ElementChange<TFinding, TStep> Add( int rule, int document, TFinding finding, TStep step, IEnumerable<ElementChange<TFinding, TStep>> earlier )
    {
        var change = new ElementChange<TFinding, TStep>( rule, document, _changes.Count, finding, step, [ .. earlier ] );
        _changes.Add( change );
        return change;
    }

    /// <summary>The numbered changes with what each resource and each rule got.</summary>
    internal ElementTransformResult<TFinding, TStep> Complete( ImmutableArray<TransformSource> sources )
    {
        ElementChange<TFinding, TStep>[] ordered = [ .. _changes.OrderBy( change => change.Rule ).ThenBy( change => change.Document ).ThenBy( change => change.Sequence ) ];
        var numbers = new Dictionary<ElementChange<TFinding, TStep>, int>( ReferenceEqualityComparer.Instance );
        foreach ( var change in ordered )
        {
            numbers[ change ] = numbers.Count + 1;
        }

        return new( [ .. ordered.Select( change => change.Finding.Numbered( numbers[ change ], [ .. change.Earlier.Select( earlier => numbers[ earlier ] ).Order() ] ) ) ],
            [ .. ordered.Select( change => change.Step ) ],
            [ .. sources.Select( ( source, document ) => new ElementTransformResource( source.Path, source.Source, ordered.Count( change => change.Document == document ) ) ) ],
            [ .. Rules.Select( ( rule, index ) => new ElementTransformRuleSummary( rule.Id, rule.Name, _selected[ index ], ordered.Count( change => change.Rule == index ) ) ) ] );
    }
}
