namespace Vipl.BookProof.Core;

/// <summary>
/// One change of a preview shown in its source: a stretch of the resource's source before any change and the same
/// stretch as the accepted changes leave it, each with the range the change covers inside its stretch.
/// </summary>
/// <param name="Before">The source around the change before any rule ran.</param>
/// <param name="BeforeChange">The range in <paramref name="Before"/> the change reads.</param>
/// <param name="After">The same source as the accepted changes of its resource leave it.</param>
/// <param name="AfterChange">The range in <paramref name="After"/> that replaces <paramref name="BeforeChange"/>; equal text while the change is rejected.</param>
public sealed record TextTransformComparison( int Number, string Path, bool Accepted, string Before, SourceTextRange BeforeChange, string After, SourceTextRange AfterChange );

/// <summary>
/// The changes of one preview a reviewer accepts. A selection always holds every earlier change an accepted change reads,
/// so it can be applied as it stands: accepting a change accepts the changes it reads, and rejecting one rejects every
/// later change that reads it. Each edit returns a new selection.
/// </summary>
public sealed class TextTransformSelection : ITransformSelection<TextTransformSelection>
{
    public TextTransformPreview Preview { get; }

    /// <summary>The numbers of the accepted changes, in preview order.</summary>
    public ImmutableSortedSet<int> Accepted { get; }

    private TextTransformSelection( TextTransformPreview preview, ImmutableSortedSet<int> accepted )
    {
        Preview = preview;
        Accepted = accepted;
    }

    /// <summary>Every change of the preview accepted, as a dry run proposes them.</summary>
    public static TextTransformSelection All( TextTransformPreview preview )
    {
        ArgumentNullException.ThrowIfNull( preview );
        return new( preview, [ .. preview.Findings.Select( finding => finding.Number ) ] );
    }

    /// <summary>No change accepted.</summary>
    public static TextTransformSelection None( TextTransformPreview preview )
    {
        ArgumentNullException.ThrowIfNull( preview );
        return new( preview, [] );
    }

    public bool IsAccepted( int number ) => Accepted.Contains( number );

    public int ChangeCount => Preview.Findings.Length;

    public TextTransformSelection WithAll( bool accepted ) => accepted ? All( Preview ) : None( Preview );

    public ( int Changes, int Matches )? Found( string ruleId ) => Preview.RuleSummaries.Where( summary => summary.RuleId == ruleId ).Select( summary => ( ( int, int )? ) ( summary.Changes, summary.Matches ) ).FirstOrDefault();

    /// <summary>Accepts a change together with every earlier change whose written text it reads.</summary>
    public TextTransformSelection Accept( int number ) => Walk( number, true, finding => finding.DependsOn );

    /// <summary>Rejects a change together with every later change that reads its written text.</summary>
    public TextTransformSelection Reject( int number ) => Walk( number, false, finding => Preview.Readers[ finding.Number - 1 ] );

    /// <summary>
    /// The change in its source, with <paramref name="context"/> characters on each side: before any rule ran and as the
    /// accepted changes of its resource leave it. A change that reads only text earlier changes wrote is shown where the
    /// original text it derives from lies.
    /// </summary>
    public TextTransformComparison Compare( int number, int context, CancellationToken ct = default )
    {
        ArgumentOutOfRangeException.ThrowIfNegative( context );
        var finding = Finding( number );
        var resource = Preview.Resources.First( candidate => candidate.Path == finding.Path );
        var anchor = OriginalAnchor( finding );
        int[] accepted = [ .. Accepted.Where( change => Preview.Findings[ change - 1 ].Path == finding.Path ) ];
        var written = accepted.Length == 0 ? [] : Preview.Accept( accepted, ct );
        var after = written.IsEmpty ? resource.Before : written[ 0 ].After;
        IReadOnlyList<SourceCleanupChange> changes = written.IsEmpty ? [] : written[ 0 ].Stages[ 0 ].Changes;

        var ( start, end, shift, growth ) = ( anchor.Offset, anchor.Offset + anchor.Length, 0, 0 );
        foreach ( var change in changes )
        {
            var changeEnd = change.Start + change.Length;
            var overlaps = change.Length == 0 ? change.Start >= anchor.Offset && change.Start <= anchor.Offset + anchor.Length
                : change.Start < anchor.Offset + anchor.Length && changeEnd > anchor.Offset;
            var delta = change.After.Length - change.Length;
            if ( overlaps )
            {
                start = Math.Min( start, change.Start );
                end = Math.Max( end, changeEnd );
                growth += delta;
            }
            else if ( changeEnd <= anchor.Offset )
            {
                shift += delta;
            }
        }

        var ( before, beforeChange ) = Excerpt( resource.Before, start, end, context );
        var ( shown, afterChange ) = Excerpt( after, start + shift, end + shift + growth, context );
        return new( number, finding.Path, IsAccepted( number ), before, beforeChange, shown, afterChange );
    }

    private TextTransformSelection Walk( int number, bool accept, Func<TextTransformFinding, IEnumerable<int>> next ) =>
        new( Preview, TransformPipeline.Walk( Accepted, Preview.Findings.Length, number, accept, change => next( Preview.Findings[ change - 1 ] ) ) );

    private TextTransformFinding Finding( int number )
    {
        ArgumentOutOfRangeException.ThrowIfLessThan( number, 1 );
        ArgumentOutOfRangeException.ThrowIfGreaterThan( number, Preview.Findings.Length );
        return Preview.Findings[ number - 1 ];
    }

    /// <summary>The original range of a change, or of the earliest change it derives from when it reads only written text.</summary>
    private SourceTextRange OriginalAnchor( TextTransformFinding finding )
    {
        while ( finding.Original is null )
        {
            finding = Preview.Findings[ finding.DependsOn[ 0 ] - 1 ];
        }

        return finding.Original;
    }

    /// <summary>The stretch of <paramref name="source"/> around a range, never splitting a surrogate pair, and the range inside it.</summary>
    internal static ( string Text, SourceTextRange Range ) Excerpt( string source, int start, int end, int context )
    {
        var first = Math.Max( 0, start - context );
        var last = Math.Min( source.Length, end + context );
        if ( first > 0 && char.IsLowSurrogate( source[ first ] ) )
        {
            first --;
        }

        if ( last < source.Length && char.IsLowSurrogate( source[ last ] ) )
        {
            last ++;
        }

        return ( source[ first .. last ], new( start - first, end - start ) );
    }
}
