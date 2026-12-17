using Vipl.BookProof.BookModel.Localization;
using System.Text.RegularExpressions;
using System.Xml;

namespace Vipl.BookProof.Preparation;

/// <summary>A resource a transform pipeline reads: its book-relative path and its current XHTML source.</summary>
public sealed record TransformSource( string Path, string Source )
{
    internal bool IsNavigationDocument { get; init; }

    internal bool IsNcxDocument { get; init; }
}

/// <summary>
/// The changes of one dry run a reviewer accepts, for any kind of rule. A selection can always be applied as it stands,
/// because accepting or rejecting a change takes the changes linked to it along; each edit returns a new selection.
/// </summary>
public interface ITransformSelection<out TSelection>
    where TSelection : ITransformSelection<TSelection>
{
    /// <summary>The numbers of the accepted changes, in preview order.</summary>
    ImmutableSortedSet<int> Accepted { get; }

    /// <summary>The number of changes the dry run lists.</summary>
    int ChangeCount { get; }

    TSelection Accept( int number );

    TSelection Reject( int number );

    /// <summary>Every change accepted, or none.</summary>
    TSelection WithAll( bool accepted );

    /// <summary>How many changes one rule proposes and how many places it matched, or null when the rule did not run.</summary>
    ( int Changes, int Matches )? Found( string ruleId );
}

/// <summary>What the changes of every kind of dry run share: a number and the earlier changes each one builds on.</summary>
public interface ITransformFinding
{
    /// <summary>The change's number in its preview, from 1.</summary>
    int Number { get; }

    /// <summary>The numbers of the earlier changes this change can be accepted only with.</summary>
    ImmutableArray<int> DependsOn { get; }
}

/// <summary>A dry run of transform rules of any kind whose accepted changes the session that made it can write.</summary>
public interface ITransformPreview
{
    /// <summary>The session whose revision the preview read, or null for a preview of loose sources.</summary>
    EditingSession? Owner { get; }

    ImmutableArray<SourceFileTransformation> AcceptAll( CancellationToken ct = default );

    ImmutableArray<SourceFileTransformation> Accept( IEnumerable<int> numbers, CancellationToken ct = default );
}

/// <summary>
/// Runs ordered transform rules as a dry run over copies of the given sources. Each enabled rule reads what the rules
/// before it wrote, so a later rule sees an earlier one's output, and each change is listed with its range in the
/// original source or with the earlier changes it reads. The sources given are never changed; the preview holds the
/// derived sources, and only an explicit apply makes any of its changes canonical.
/// </summary>
public static class TransformPipeline
{
    /// <summary>The longest one backtracking match may run before its rule is stopped and the preview refused.</summary>
    public const int MatchTimeoutMilliseconds = 500;

    /// <summary>The most matches one rule may have in one preview; a rule with more is refused rather than listed.</summary>
    public const int MaximumMatchesPerRule = 100_000;

    /// <param name="rules">The rules, run in the order listed.</param>
    /// <param name="documents">The XHTML content documents the rules may change, each under its own path.</param>
    /// <param name="ct">Cancels the dry run.</param>
    /// <exception cref="BookOperationRefusedException">An enabled rule cannot run, lists a resource that is not given, splits a character, runs too long or matches too often.</exception>
    /// <exception cref="InvalidDataException">A source in a rule's scope is not well-formed XML.</exception>
    public static TextTransformPreview Preview( TransformRuleSet rules, IReadOnlyList<TransformSource> documents, CancellationToken ct = default )
        => Run( rules, documents, null, ct );

    /// <summary>The documents of a dry run and their paths; every kind of rule reads documents that each have their own path.</summary>
    internal static ( ImmutableArray<TransformSource> Sources, HashSet<string> Paths ) Sources( IReadOnlyList<TransformSource> documents )
    {
        ArgumentNullException.ThrowIfNull( documents );
        ImmutableArray<TransformSource> sources = [ .. documents ];
        var paths = sources.Select( document => document.Path ).ToHashSet( StringComparer.Ordinal );
        return paths.Count == sources.Length ? ( sources, paths ) : throw new ArgumentException( PreparationText.TransformDocumentPathRepeated, nameof( documents ) );
    }

    /// <summary>Refuses a rule that lists a path which is not among the documents of the dry run.</summary>
    internal static void RequireListedDocuments( string rule, TransformScope scope, HashSet<string> paths )
    {
        if ( scope.Paths.FirstOrDefault( path => !paths.Contains( path ) ) is { } missing )
        {
            throw new BookOperationRefusedException( ErrorText.Format( PreparationText.TransformRuleResourceNotContent, rule, missing ) );
        }
    }

    /// <summary>
    /// The accepted numbers after one change is accepted or rejected together with every change linked to it: an accepted
    /// change takes along the changes it reads, and a rejected one the changes that read it.
    /// </summary>
    internal static ImmutableSortedSet<int> Walk( ImmutableSortedSet<int> selected, int count, int number, bool accept, Func<int, IEnumerable<int>> linked )
    {
        ArgumentOutOfRangeException.ThrowIfLessThan( number, 1 );
        ArgumentOutOfRangeException.ThrowIfGreaterThan( number, count );
        var accepted = selected.ToBuilder();
        var pending = new Stack<int>( [ number ] );
        while ( pending.TryPop( out var change ) )
        {
            if ( accept ? !accepted.Add( change ) : !accepted.Remove( change ) )
                continue;
            if ( accepted.Count == ( accept ? count : 0 ) )
                break;
            foreach ( var next in linked( change ) )
            {
                pending.Push( next );
            }
        }

        return accepted.ToImmutable();
    }

    /// <summary>
    /// Which changes of a preview a list of numbers accepts. A number outside the preview is a caller's error, and an
    /// accepted change that reads a change left out is refused with the message both kinds of preview name it by.
    /// </summary>
    private static bool[] Accepted( IEnumerable<int> numbers, int count, Func<int, ImmutableArray<int>> dependsOn, string needsEarlierChange )
    {
        ArgumentNullException.ThrowIfNull( numbers );
        var accepted = new bool[ count ];
        foreach ( var number in numbers )
        {
            ArgumentOutOfRangeException.ThrowIfLessThan( number, 1, nameof( numbers ) );
            ArgumentOutOfRangeException.ThrowIfGreaterThan( number, count, nameof( numbers ) );
            accepted[ number - 1 ] = true;
        }

        for ( var number = 1; number <= count; number ++ )
        {
            if ( accepted[ number - 1 ] && dependsOn( number ).FirstOrDefault( earlier => !accepted[ earlier - 1 ] ) is var missing and > 0 )
            {
                throw new BookOperationRefusedException( ErrorText.Format( needsEarlierChange, number, missing ) );
            }
        }

        return accepted;
    }

    /// <summary>Which changes of a preview a list of numbers accepts, by what each of its findings builds on.</summary>
    internal static bool[] Accepted<TFinding>( IEnumerable<int> numbers, ImmutableArray<TFinding> findings, string needsEarlierChange )
        where TFinding : ITransformFinding => Accepted( numbers, findings.Length, number => findings[ number - 1 ].DependsOn, needsEarlierChange );

    /// <summary>The numbers of the later changes that build on a change.</summary>
    internal static IEnumerable<int> Readers<TFinding>( ImmutableArray<TFinding> findings, int number )
        where TFinding : ITransformFinding => findings.Where( finding => finding.DependsOn.Contains( number ) ).Select( finding => finding.Number );

    /// <summary>The resources a rewrite changes, in resource order; a resource it leaves as it was is not listed.</summary>
    internal static ImmutableArray<SourceFileTransformation> Files( int resources, Func<int, SourceFileTransformation?> rewrite, CancellationToken ct )
    {
        var files = ImmutableArray.CreateBuilder<SourceFileTransformation>();
        for ( var resource = 0; resource < resources; resource ++ )
        {
            ct.ThrowIfCancellationRequested();
            if ( rewrite( resource ) is { } file )
            {
                files.Add( file );
            }
        }

        return files.ToImmutable();
    }

    /// <param name="rules">As for <see cref="Preview"/>.</param>
    /// <param name="documents">As for <see cref="Preview"/>.</param>
    /// <param name="owner">The session whose revision the documents come from; only it may apply the preview.</param>
    /// <param name="ct">Cancels the dry run.</param>
    internal static TextTransformPreview Run( TransformRuleSet rules, IReadOnlyList<TransformSource> documents, EditingSession? owner, CancellationToken ct )
    {
        ArgumentNullException.ThrowIfNull( rules );
        var ( sources, paths ) = Sources( documents );
        var matchers = rules.Rules
            .Where( rule => rule.Enabled )
            .Select( TextRuleMatcher.Compile )
            .ToArray();
        foreach ( var rule in matchers.Select( matcher => matcher.Rule ) )
        {
            RequireListedDocuments( rule.Name, rule.Scope, paths );
        }

        var run = new TransformRun( sources );
        foreach ( var matcher in matchers )
        {
            ct.ThrowIfCancellationRequested();
            run.Apply( matcher, ct );
        }

        return run.Complete( rules, owner );
    }

    /// <summary>What one preview accumulates: each document's transformed source, the changes in order and what each rule did.</summary>
    private sealed class TransformRun
    {
        private readonly ImmutableArray<TransformSource> _documents;
        private readonly TransformedSource[] _sources;
        private readonly List<string> _written = [];
        private readonly List<TextTransformFinding> _findings = [];
        private readonly List<TextTransformPreview.Step> _steps = [];
        private readonly List<TextTransformRuleSummary> _summaries = [];

        internal TransformRun( ImmutableArray<TransformSource> documents )
        {
            _documents = documents;
            _sources = [ .. documents.Select( document => new TransformedSource( document.Source, _written ) ) ];
        }

        /// <summary>Runs one rule over the current text of every document in its scope, then writes its changes.</summary>
        internal void Apply( TextRuleMatcher matcher, CancellationToken ct )
        {
            var rule = matcher.Rule;
            var stage = _summaries.Count;
            var tally = new TransformRuleTally();
            for ( var document = 0; document < _documents.Length; document ++ )
            {
                var path = _documents[ document ].Path;
                if ( !rule.Scope.Includes( path ) )
                    continue;
                var edits = new List<TransformedSource.Edit>();
                try
                {
                    foreach ( var node in TransformTextNodes.Read( _sources[ document ].Text, ct ) )
                    {
                        foreach ( var match in matcher.Matches( node.Text, tally, ct ) )
                        {
                            if ( Change( matcher, document, stage, node, match, tally ) is { } edit )
                            {
                                edits.Add( edit );
                            }
                        }
                    }
                }
                catch ( RegexMatchTimeoutException )
                {
                    throw new BookOperationRefusedException( ErrorText.Format( PreparationText.TransformRuleTimedOut, rule.Name, path ) );
                }
                catch ( XmlException error )
                {
                    throw new InvalidDataException( ErrorText.Format( BookModelErrors.Message, path, error.Message ), error );
                }

                _sources[ document ].Apply( edits );
            }

            _summaries.Add( new( rule.Id, rule.Name, tally.Matches, tally.Changes, tally.EmptyMatches ) );
        }

        /// <summary>
        /// Lists a match as a change and returns its edit, or returns null for a match whose replacement reads the same: it
        /// counts as a match but changes nothing.
        /// </summary>
        private TransformedSource.Edit? Change( TextRuleMatcher matcher, int document, int stage, TransformTextNode node, Match match, TransformRuleTally tally )
        {
            var rule = matcher.Rule;
            var path = _documents[ document ].Path;
            var replacement = matcher.Replacement( match );
            if ( !node.IsCharacterBoundary( match.Index ) || !node.IsCharacterBoundary( match.Index + match.Length ) || !TextRuleMatcher.IsXmlText( replacement ) )
            {
                throw new BookOperationRefusedException( ErrorText.Format( PreparationText.TransformRuleSplitsCharacter, rule.Name, path ) );
            }

            if ( replacement == match.Value )
                return null;
            tally.Changes ++;
            var source = _sources[ document ];
            var start = node.SourceOffset( match.Index );
            var end = node.SourceOffset( match.Index + match.Length );
            var ( original, changes ) = source.Classify( start, end );
            var change = _findings.Count;
            // A parser reads a raw carriage return as a line feed, so one is written as a reference to read back as written.
            _written.Add( XmlSyntax.EscapeText( replacement ).Replace( "\r", "&#13;", StringComparison.Ordinal ) );
            _findings.Add( new( change + 1, rule.Id, path, original, match.Value, replacement, [ .. changes.Select( earlier => earlier + 1 ) ] ) );
            _steps.Add( new( document, stage, source.At( start ), source.At( end - 1 ) ) );
            return new( start, end, change );
        }

        /// <summary>The preview: every document a change touches, in the order given, with its source before and after.</summary>
        internal TextTransformPreview Complete( TransformRuleSet rules, EditingSession? owner )
        {
            var counts = new int[ _documents.Length ];
            foreach ( var step in _steps )
            {
                counts[ step.Resource ] ++;
            }

            var resources = ImmutableArray.CreateBuilder<TextTransformResource>();
            var positions = new int[ _documents.Length ];
            for ( var document = 0; document < _documents.Length; document ++ )
            {
                positions[ document ] = resources.Count;
                if ( counts[ document ] > 0 )
                {
                    resources.Add( new( _documents[ document ].Path, _documents[ document ].Source, _sources[ document ].Text ) );
                }
            }

            ImmutableArray<TextTransformPreview.Step> steps = [ .. _steps.Select( step => step with
            {
                Resource = positions[ step.Resource ]
            } ) ];
            return new( owner, rules, resources.ToImmutable(), [ .. _findings ], steps, [ .. _written ], [ .. _summaries ] );
        }
    }
}
