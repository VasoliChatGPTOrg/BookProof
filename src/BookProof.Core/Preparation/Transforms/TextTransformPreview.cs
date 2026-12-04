namespace Vipl.BookProof.Core;

/// <summary>One change a preview proposes: a match of one rule in one resource, the text it reads and the text it writes.</summary>
/// <param name="Number">The change's number in its preview, from 1: in rule order, then resource order, then source order.</param>
/// <param name="Original">The match's range in the resource's source before any rule ran, or null when it reads text an earlier change wrote.</param>
/// <param name="Before">The matched text as a reader sees it, with character references decoded.</param>
/// <param name="After">The replacement as a reader sees it; the source holds it XML-escaped.</param>
/// <param name="DependsOn">The earlier changes whose written text the match reads; this change can be accepted only with them.</param>
public sealed record TextTransformFinding( int Number, string RuleId, string Path, SourceTextRange? Original, string Before, string After,
    ImmutableArray<int> DependsOn )
{
    /// <summary>Whether the match reads only text earlier changes wrote or joined, so it has no range in the original source.</summary>
    public bool DerivedOnly => Original is null;
}

/// <summary>One resource the enabled rules change: its source before the first rule and after the last, and its change count.</summary>
public sealed record TextTransformResource( string Path, string Before, string After, int Changes );

/// <summary>What one enabled rule did: its non-empty matches, the changes among them and the empty matches it skipped.</summary>
public sealed record TextTransformRuleSummary( string RuleId, string Name, int Matches, int Changes, int EmptyMatches );

/// <summary>
/// The immutable result of a dry run. Any subset of its changes can be accepted, provided each accepted change comes
/// with the earlier changes it reads; accepting writes exactly those changes into copies of the previewed sources.
/// </summary>
public sealed class TextTransformPreview
{
    /// <summary>Where a change lies: its resource, the rule's place among the enabled rules, and its first and last characters.</summary>
    internal sealed record Step( int Resource, int Stage, TransformedSource.Origin First, TransformedSource.Origin Last );

    private readonly ImmutableArray<Step> _steps;
    private readonly ImmutableArray<string> _written;

    internal EditingSession? Owner { get; }

    public TransformRuleSet Rules { get; }
    public ImmutableArray<TextTransformResource> Resources { get; }
    public ImmutableArray<TextTransformFinding> Findings { get; }
    public ImmutableArray<TextTransformRuleSummary> RuleSummaries { get; }

    public int TotalMatches => RuleSummaries.Sum( summary => summary.Matches );

    /// <summary>The empty matches the rules counted and skipped, which a reviewer is told about but cannot accept.</summary>
    public int EmptyMatches => RuleSummaries.Sum( summary => summary.EmptyMatches );

    /// <summary>For each change, by number less one, the later changes that read the text it writes.</summary>
    internal ImmutableArray<ImmutableArray<int>> Readers
    {
        get
        {
            if ( field.IsDefault )
            {
                var readers = Findings.Select( _ => new List<int>() ).ToArray();
                foreach ( var finding in Findings )
                {
                    foreach ( var earlier in finding.DependsOn )
                    {
                        readers[ earlier - 1 ].Add( finding.Number );
                    }
                }

                field = [ .. readers.Select( later => later.ToImmutableArray() ) ];
            }

            return field;
        }
    }

    internal TextTransformPreview( EditingSession? owner, TransformRuleSet rules, ImmutableArray<TextTransformResource> resources,
        ImmutableArray<TextTransformFinding> findings, ImmutableArray<Step> steps, ImmutableArray<string> written,
        ImmutableArray<TextTransformRuleSummary> summaries )
    {
        Owner = owner;
        Rules = rules;
        Resources = resources;
        Findings = findings;
        _steps = steps;
        _written = written;
        RuleSummaries = summaries;
    }

    public ImmutableArray<SourceFileTransformation> AcceptAll( CancellationToken ct = default ) => Accept( Findings.Select( finding => finding.Number ), ct );

    /// <summary>
    /// The resources as the accepted changes leave them, each with its source before and after and the changes between
    /// them; a resource the accepted changes leave as it was is not listed.
    /// </summary>
    /// <exception cref="BookOperationRefusedException">An accepted change reads text that a change left out writes.</exception>
    public ImmutableArray<SourceFileTransformation> Accept( IEnumerable<int> numbers, CancellationToken ct = default )
    {
        ArgumentNullException.ThrowIfNull( numbers );
        var accepted = new bool[ Findings.Length ];
        foreach ( var number in numbers )
        {
            ArgumentOutOfRangeException.ThrowIfLessThan( number, 1, nameof( numbers ) );
            ArgumentOutOfRangeException.ThrowIfGreaterThan( number, Findings.Length, nameof( numbers ) );
            accepted[ number - 1 ] = true;
        }

        foreach ( var finding in Findings.Where( finding => accepted[ finding.Number - 1 ] ) )
        {
            if ( finding.DependsOn.FirstOrDefault( earlier => !accepted[ earlier - 1 ] ) is var missing and > 0 )
            {
                throw new BookOperationRefusedException( ErrorText.Format( ErrorText.TransformChangeNeedsEarlierChange, finding.Number, missing ) );
            }
        }

        var changes = Enumerable.Range( 0, Resources.Length ).Select( _ => new List<int>() ).ToArray();
        for ( var change = 0; change < _steps.Length; change ++ )
        {
            if ( accepted[ change ] )
            {
                changes[ _steps[ change ].Resource ].Add( change );
            }
        }

        var files = ImmutableArray.CreateBuilder<SourceFileTransformation>();
        for ( var resource = 0; resource < Resources.Length; resource ++ )
        {
            ct.ThrowIfCancellationRequested();
            if ( changes[ resource ].Count > 0 && Replay( Resources[ resource ], changes[ resource ], ct ) is { } file )
            {
                files.Add( file );
            }
        }

        return files.ToImmutable();
    }

    /// <summary>Writes the accepted changes of one resource rule by rule, finding each by the characters it covered in the preview.</summary>
    private SourceFileTransformation? Replay( TextTransformResource resource, List<int> changes, CancellationToken ct )
    {
        var source = new TransformedSource( resource.Before, _written );
        var edits = new List<TransformedSource.Edit>();
        var stage = - 1;
        var piece = 0;
        foreach ( var change in changes )
        {
            ct.ThrowIfCancellationRequested();
            var step = _steps[ change ];
            if ( step.Stage != stage )
            {
                source.Apply( edits );
                edits.Clear();
                stage = step.Stage;
                piece = 0;
            }

            var start = source.Locate( step.First, ref piece );
            edits.Add( new( start, source.Locate( step.Last, ref piece ) + 1, change ) );
        }

        source.Apply( edits );
        if ( source.Text == resource.Before )
            return null;
        var stages = new SourceCleanupPreview( resource.Before, source.Text, source.Changes( Describe ) );
        return new( resource.Path, resource.Before, source.Text, [ stages ] );
    }

    /// <summary>The names of the rules whose changes wrote one stretch of the result.</summary>
    private string Describe( IEnumerable<int> changes ) => string.Join( ", ", changes
        .Select( change => RuleSummaries.First( summary => summary.RuleId == Findings[ change ].RuleId ).Name )
        .Distinct( StringComparer.Ordinal ) );
}
