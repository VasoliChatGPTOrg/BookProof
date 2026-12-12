using System.Text.RegularExpressions;
using AngleSharp.Dom;

namespace Vipl.BookProof.References;

/// <summary>Whether a scan marker's context was found in the revision.</summary>
public enum ScanMarkerPlacementStatus
{
    /// <summary>The words after the marker occur once, in an element with an ID.</summary>
    Placed,

    /// <summary>The marker has too few words after it to be placed.</summary>
    TooFewWords,

    /// <summary>The words occur nowhere in the revision, for example because of OCR errors or an edited text.</summary>
    NotFound,

    /// <summary>The words occur more than once; no place is chosen.</summary>
    Ambiguous,

    /// <summary>The words occur once, but in no element with an ID that a stable anchor could name.</summary>
    NoElementId
}

/// <summary>A marker's place in the revision: a #383 anchor of the words after it, or why there is none.</summary>
public sealed record ScanMarkerPlacement( ScanMarkerPlacementStatus Status, CitationAnchor? Anchor = null );

/// <summary>
/// Places a scan marker in the revision by the words that follow it on the scan page (#607). The words are matched in order, ignoring
/// case, punctuation and line breaks, in the text of the innermost elements with an ID; the anchor quotes the matched text exactly as
/// the revision has it. An unmatched, repeated or unnamed place is reported and left unplaced rather than guessed. Nothing is written.
/// </summary>
public static partial class ScanMarkerPlacements
{
    /// <summary>The words of the context that must match; fewer words would match too many places.</summary>
    public const int MinimumWords = 3;

    /// <summary>The words of the context that are matched at most.</summary>
    public const int PlacementWords = 6;

    /// <summary>Matching a context is bounded so a pathological text cannot stall capture.</summary>
    private static readonly TimeSpan MatchTimeout = TimeSpan.FromSeconds( 2 );

    [ GeneratedRegex( @"[\p{L}\p{N}]+" ) ]
    private static partial Regex Word();

    public static ScanMarkerPlacement Place( Book revision, string context, CancellationToken ct = default )
    {
        ArgumentNullException.ThrowIfNull( revision );
        string[] words = [ .. Word().Matches( context ).Take( PlacementWords ).Select( word => word.Value ) ];
        if ( words.Length < MinimumWords )
            return new( ScanMarkerPlacementStatus.TooFewWords );

        var pattern = new Regex( string.Join( @"[^\p{L}\p{N}]+", words.Select( Regex.Escape ) ), RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, MatchTimeout );
        List<( string Path, IElement Element, Match Match )> found = [];
        var unnamed = 0;
        foreach ( var document in revision.Documents )
        {
            ct.ThrowIfCancellationRequested();
            var named = document.Dom.All
                .Where( element => !string.IsNullOrEmpty( element.Id ) && pattern.IsMatch( element.TextContent ) )
                .ToList();

            // The innermost named elements decide: an element whose named descendant also matches is only its container.
            var inNamed = 0;
            foreach ( var element in named.Where( element => !named.Any( other => other != element && element.Contains( other ) ) ) )
            {
                var matches = pattern.Matches( element.TextContent );
                inNamed += matches.Count;
                found.AddRange( matches.Select( occurrence => ( document.Path, element, occurrence ) ) );
            }

            // Occurrences outside every named element are places that no anchor can name.
            if ( document.Dom.Body is { } body )
            {
                unnamed += Math.Max( 0, pattern.Count( body.TextContent ) - inNamed );
            }
        }

        if ( found.Count + unnamed > 1 )
            return new( ScanMarkerPlacementStatus.Ambiguous );
        if ( found.Count == 0 )
            return new( unnamed == 1 ? ScanMarkerPlacementStatus.NoElementId : ScanMarkerPlacementStatus.NotFound );

        var ( path, target, match ) = found[ 0 ];
        CitationAnchor anchor = new( path, target.Id!, match.Value, match.Index );
        return CitationAnchors.ResolvesAsSaved( revision, anchor ) ? new( ScanMarkerPlacementStatus.Placed, anchor ) : new( ScanMarkerPlacementStatus.Ambiguous );
    }
}
