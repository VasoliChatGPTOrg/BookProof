using Vipl.BookProof.BookModel.Localization;
using System.Text;
using System.Xml;

namespace Vipl.BookProof.Preparation;

/// <summary>
/// One structural change a dry run proposes: an operation of a rule on one element.
/// </summary>
/// <param name="Before">What stands where the element's start tag stands, before this change and after the earlier ones.</param>
/// <param name="After">The same after this change; empty when the tags or the element go away.</param>
/// <param name="BrokenTarget">The id this change would take away although a link points to it, or null; such a change cannot be accepted.</param>
/// <param name="LinkedFrom">The document whose link points to <paramref name="BrokenTarget"/>.</param>
/// <param name="DependsOn">The numbers of the earlier changes of the same element, which this change builds on.</param>
public sealed record HtmlTransformFinding( int Number, string RuleId, string Path, string Element, HtmlElementOperationKind Operation, string Before, string After,
    string? BrokenTarget, string? LinkedFrom, ImmutableArray<int> DependsOn ) : IElementTransformFinding<HtmlTransformFinding>
{
    public bool Blocked => BrokenTarget is not null;

    public HtmlTransformFinding Numbered( int number, ImmutableArray<int> dependsOn ) => this with
    {
        Number = number,
        DependsOn = dependsOn
    };
}

/// <summary>
/// The result of a dry run of HTML transform rules: every proposed structural change, numbered in rule order and then
/// document order. Nothing is changed by a preview; <see cref="Accept"/> returns the documents as chosen changes
/// leave them, checked to be well-formed, for the caller to write explicitly.
/// </summary>
public sealed class HtmlTransformPreview : ElementTransformPreview<HtmlTransformRuleSet, HtmlTransformFinding>
{
    /// <summary>A change as it is replayed: the element it changes, among the preview's elements, and its operation.</summary>
    internal sealed record Step( int Element, HtmlElementOperation Operation );

    private readonly ImmutableArray<( int Resource, SourceElement Element )> _elements;
    private readonly ImmutableArray<Step> _steps;

    internal HtmlTransformNavigation? Navigation { get; init; }

    internal HtmlTransformPreview( EditingSession? owner, HtmlTransformRuleSet rules, ElementTransformResult<HtmlTransformFinding, Step> result,
        ImmutableArray<( int Resource, SourceElement Element )> elements )
        : base( owner, rules, result.Resources, result.Findings, result.Summaries )
    {
        _elements = elements;
        _steps = result.Steps;
    }

    /// <summary>The numbers of the changes that can be accepted: not blocked, and building only on changes that can be.</summary>
    public ImmutableSortedSet<int> Acceptable
    {
        get
        {
            var acceptable = ImmutableSortedSet.CreateBuilder<int>();
            foreach ( var finding in Findings.Where( finding => !finding.Blocked && finding.DependsOn.All( acceptable.Contains ) ) )
            {
                acceptable.Add( finding.Number );
            }

            return acceptable.ToImmutable();
        }
    }

    /// <summary>The resources as every change that can be accepted leaves them.</summary>
    public override ImmutableArray<SourceFileTransformation> AcceptAll( CancellationToken ct = default ) => Accept( Acceptable, ct );

    /// <summary>
    /// The resources as the accepted changes leave them, each with its source before and after and the rewritten tags
    /// between them; a resource the accepted changes leave as it was is not listed.
    /// </summary>
    /// <exception cref="BookOperationRefusedException">An accepted change would break a link, builds on a change left out, or the result is not well-formed.</exception>
    public override ImmutableArray<SourceFileTransformation> Accept( IEnumerable<int> numbers, CancellationToken ct = default )
    {
        var accepted = TransformPipeline.Accepted( numbers, Findings, PreparationText.HtmlRuleChangeNeedsEarlierChange );
        if ( Findings.FirstOrDefault( finding => finding.Blocked && accepted[ finding.Number - 1 ] ) is { } blocked )
        {
            throw new BookOperationRefusedException( ErrorText.Format( PreparationText.HtmlRuleChangeBreaksLink, blocked.Number, blocked.BrokenTarget, blocked.LinkedFrom ) );
        }

        return TransformPipeline.Files( Resources.Length, resource => Rewrite( resource, number => accepted[ number - 1 ] ), ct );
    }

    /// <summary>What stands where a change's start tag stands, in the source and as the accepted changes of its element leave it.</summary>
    internal ( string Before, string After ) Tag( int number, Func<int, bool> accepted )
    {
        var changed = _steps[ number - 1 ].Element;
        var ( resource, element ) = _elements[ changed ];
        var source = Resources[ resource ].Before;
        return ( source[ element.Start .. element.OpenEnd ], Edits( resource, accepted ).GetValueOrDefault( changed )?.Open() ?? source[ element.Start .. element.OpenEnd ] );
    }

    /// <summary>Each element the accepted changes change, as they leave it, by its place among the preview's elements.</summary>
    private Dictionary<int, HtmlElementEdit> Edits( int resource, Func<int, bool> accepted )
    {
        var source = Resources[ resource ].Before;
        var edits = new Dictionary<int, HtmlElementEdit>();
        for ( var change = 0; change < _steps.Length; change ++ )
        {
            var step = _steps[ change ];
            if ( !accepted( change + 1 ) || _elements[ step.Element ].Resource != resource )
                continue;
            if ( !edits.TryGetValue( step.Element, out var edit ) )
            {
                edits[ step.Element ] = edit = new( _elements[ step.Element ].Element, source );
            }

            edit.Apply( step.Operation );
        }

        return edits;
    }

    /// <summary>Rewrites the tags the accepted changes of one resource change, last first so earlier offsets stay true, and checks the result.</summary>
    private SourceFileTransformation? Rewrite( int resource, Func<int, bool> accepted )
    {
        var source = Resources[ resource ].Before;
        var edits = Edits( resource, accepted );
        if ( edits.Count == 0 )
            return null;
        ( int Start, int End )[] removed = [ .. edits.Values.Where( edit => edit.Removed ).Select( edit => ( edit.Element.Start, edit.Element.End ) ) ];
        var description = string.Join( ", ",
            RuleSummaries.Where( summary => Findings.Any( finding => finding.RuleId == summary.RuleId && accepted( finding.Number ) && finding.Path == Resources[ resource ].Path ) )
            .Select( summary => summary.Name ) );
        SourceCleanupChange[] changes = [ .. edits.Values
            .SelectMany( edit => edit.Replacements() )
            .Where( change => !removed.Any( range => range.Start <= change.Start && change.Start + change.Length <= range.End && ( range.Start, range.End ) != ( change.Start, change.Start + change.Length ) ) )
            .Where( change => source.AsSpan( change.Start, change.Length ) != change.Text )
            .OrderBy( change => change.Start )
            .ThenBy( change => change.Length )
            .Select( change => new SourceCleanupChange( change.Start, change.Length, source.Substring( change.Start, change.Length ), change.Text, description ) ) ];
        if ( changes.Length == 0 )
            return null;
        var after = new StringBuilder( source );
        foreach ( var change in changes.Reverse() )
        {
            after.Remove( change.Start, change.Length ).Insert( change.Start, change.After );
        }

        var written = after.ToString();
        try
        {
            using var reader = SourceText.ReadXml( written );
            while ( reader.Read() )
            {
            }
        }
        catch ( XmlException error )
        {
            throw new BookOperationRefusedException( ErrorText.Format( PreparationText.HtmlRuleResultNotWellFormed, Resources[ resource ].Path, FailureReason.Of( error ) ) );
        }

        return new( Resources[ resource ].Path, source, written, [ new SourceCleanupPreview( source, written, changes ) ] );
    }
}

/// <summary>
/// The changes of one HTML preview a reviewer accepts. A selection never holds a change that would break a link and
/// always holds the earlier changes an accepted change builds on, so it can be applied as it stands.
/// </summary>
public sealed class HtmlTransformSelection : ITransformSelection<HtmlTransformSelection>
{
    public HtmlTransformPreview Preview { get; }

    public ImmutableSortedSet<int> Accepted { get; }

    private HtmlTransformSelection( HtmlTransformPreview preview, ImmutableSortedSet<int> accepted )
    {
        Preview = preview;
        Accepted = accepted;
    }

    /// <summary>Every change that can be accepted, as a dry run proposes them.</summary>
    public static HtmlTransformSelection All( HtmlTransformPreview preview ) => new( preview, preview.Acceptable );

    public int ChangeCount => Preview.Findings.Length;

    public bool IsAccepted( int number ) => Accepted.Contains( number );

    public HtmlTransformSelection WithAll( bool accepted ) => new( Preview, accepted ? Preview.Acceptable : [] );

    /// <summary>Accepts a change together with the earlier changes it builds on; a change that cannot be accepted leaves the selection as it was.</summary>
    public HtmlTransformSelection Accept( int number ) => Preview.Acceptable.Contains( number )
        ? new( Preview, TransformPipeline.Walk( Accepted, ChangeCount, number, true, change => Preview.Findings[ change - 1 ].DependsOn ) )
        : this;

    /// <summary>Rejects a change together with every later change that builds on it.</summary>
    public HtmlTransformSelection Reject( int number ) => new( Preview, TransformPipeline.Walk( Accepted, ChangeCount, number, false, Preview.Readers ) );

    /// <summary>The changes a rule proposes and the elements it selected.</summary>
    public ( int Changes, int Matches )? Found( string ruleId ) => ElementTransformRuleSummary.Found( Preview.RuleSummaries, ruleId );

    /// <summary>What stands at the start tag of a change before any rule ran and as the accepted changes leave it.</summary>
    public TextTransformComparison Compare( int number )
    {
        ArgumentOutOfRangeException.ThrowIfLessThan( number, 1 );
        ArgumentOutOfRangeException.ThrowIfGreaterThan( number, ChangeCount );
        var ( before, after ) = Preview.Tag( number, IsAccepted );
        return new( Preview.Findings[ number - 1 ].Path, IsAccepted( number ), before, new( 0, before.Length ), after, new( 0, after.Length ) );
    }
}
