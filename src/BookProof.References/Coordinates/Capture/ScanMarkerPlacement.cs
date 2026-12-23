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
/// Placing many markers goes through one <see cref="ScanMarkerIndex"/>, which reads the revision once (#686).
/// </summary>
public static partial class ScanMarkerPlacements
{
    /// <summary>The words of the context that must match; fewer words would match too many places.</summary>
    private const int MinimumWords = 3;

    /// <summary>The words of the context that are matched at most.</summary>
    public const int PlacementWords = 6;

    /// <summary>Matching a context is bounded so a pathological text cannot stall capture.</summary>
    private static readonly TimeSpan MatchTimeout = TimeSpan.FromSeconds( 2 );

    /// <summary>Joins the parts of a context word that the scan breaks at the end of a line (#428).</summary>
    internal const char WordBreak = '\u00AD';

    /// <summary>Whatever may stand between two words of the revision.</summary>
    private const string Separator = @"[^\p{L}\p{N}]";

    [ GeneratedRegex( @"[\p{L}\p{N}]+" ) ]
    internal static partial Regex Word();

    /// <summary>A word of a scan marker's context, whole although the scan breaks it.</summary>
    [ GeneratedRegex( @"[\p{L}\p{N}]+(\u00AD[\p{L}\p{N}]+)*" ) ]
    internal static partial Regex ContextWord();

    /// <summary>Places one marker; reads the whole revision, so an import of many markers places them through one index instead.</summary>
    public static ScanMarkerPlacement Place( Book revision, string context, CancellationToken ct = default ) => new ScanMarkerIndex( revision, ct ).Place( context, ct );

    /// <summary>
    /// The pattern the words of a context are matched by, or null when the context has too few words to be placed. A word broken at the end of
    /// a line matches with and without its hyphen, because the scan does not say whether the hyphen belongs to the word.
    /// </summary>
    internal static Regex? Pattern( string context )
    {
        ArgumentNullException.ThrowIfNull( context );
        string[] words = [ .. ContextWord().Matches( context ).Take( PlacementWords ).Select( word => word.Value ) ];
        return words.Length < MinimumWords ? null
            : new( string.Join( Separator + "+", words.Select( word => string.Join( Separator + "*", word.Split( WordBreak ).Select( Regex.Escape ) ) ) ),
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant,
                MatchTimeout );
    }
}

/// <summary>
/// The text of a committed revision as marker placement reads it (#686): for each spine document its whole text, its body text and the
/// text of every element with an ID with the nearest named element around it. It is read once, so an import places each marker without
/// walking the documents again, skips a document whose text cannot hold the context and finds the innermost named elements through their
/// named ancestors instead of comparing every pair. The answers are those of <see cref="ScanMarkerPlacements.Place"/>; nothing is written.
/// It counts the texts it holds and the texts a marker's words were tried against, so the work of an import can be stated and tested
/// without measuring time.
/// </summary>
public sealed class ScanMarkerIndex
{
    /// <summary>An element with an ID, its text, and the index of the nearest element with an ID around it (-1 when there is none).</summary>
    private readonly record struct NamedText( string Id, string Text, int Container );

    /// <summary>A spine document: the text of all of it, of its body when it has one, and of its named elements in document order.</summary>
    private sealed record IndexedDocument( string Path, string Text, string? Body, ImmutableArray<NamedText> Named );

    private readonly Book _revision;
    private readonly ImmutableArray<IndexedDocument> _documents;
    private long _textsCompared;

    /// <summary>The texts read from the revision: one per document and one per element with an ID.</summary>
    public int TextsIndexed { get; }

    /// <summary>
    /// The texts the words of the placed markers were tried against so far: every document's text, and the named elements only of the
    /// documents that hold the words.
    /// </summary>
    public long TextsCompared => Interlocked.Read( ref _textsCompared );

    public ScanMarkerIndex( Book revision, CancellationToken ct = default )
    {
        ArgumentNullException.ThrowIfNull( revision );
        _revision = revision;
        var documents = ImmutableArray.CreateBuilder<IndexedDocument>( revision.Documents.Count );
        foreach ( var document in revision.Documents )
        {
            ct.ThrowIfCancellationRequested();
            documents.Add( IndexDocument( document.Path, document.Dom.DocumentElement, document.Dom.Body?.TextContent ) );
        }

        _documents = documents.MoveToImmutable();
        TextsIndexed = _documents.Sum( document => 1 + document.Named.Length );
    }

    /// <summary>Places a marker by the words of its context, as <see cref="ScanMarkerPlacements.Place"/> does.</summary>
    public ScanMarkerPlacement Place( string context, CancellationToken ct = default )
    {
        if ( ScanMarkerPlacements.Pattern( context ) is not { } pattern )
            return new( ScanMarkerPlacementStatus.TooFewWords );

        List<( string Path, string Id, Match Match )> found = [];
        var unnamed = 0;
        foreach ( var document in _documents )
        {
            ct.ThrowIfCancellationRequested();
            Interlocked.Increment( ref _textsCompared );

            // Every element's text is part of the document's text, so a document without the words has no place for them.
            if ( !pattern.IsMatch( document.Text ) )
                continue;

            Interlocked.Add( ref _textsCompared, document.Named.Length );
            var inNamed = 0;
            foreach ( var index in Innermost( document.Named, pattern ) )
            {
                var named = document.Named[ index ];
                var matches = pattern.Matches( named.Text );
                inNamed += matches.Count;
                found.AddRange( matches.Select( occurrence => ( document.Path, named.Id, occurrence ) ) );
            }

            // Occurrences outside every named element are places that no anchor can name.
            if ( document.Body is { } body )
            {
                unnamed += Math.Max( 0, pattern.Count( body ) - inNamed );
            }
        }

        if ( found.Count + unnamed > 1 )
            return new( ScanMarkerPlacementStatus.Ambiguous );
        if ( found.Count == 0 )
            return new( unnamed == 1 ? ScanMarkerPlacementStatus.NoElementId : ScanMarkerPlacementStatus.NotFound );

        var ( path, id, match ) = found[ 0 ];
        CitationAnchor anchor = new( path, id, match.Value, match.Index );
        return CitationAnchors.ResolvesAsSaved( _revision, anchor ) ? new( ScanMarkerPlacementStatus.Placed, anchor ) : new( ScanMarkerPlacementStatus.Ambiguous );
    }

    /// <summary>
    /// The named elements whose text holds the words and none of whose named descendants does: an element with such a descendant is only
    /// its container. Each matching element marks the named elements around it once.
    /// </summary>
    private static IEnumerable<int> Innermost( ImmutableArray<NamedText> named, Regex pattern )
    {
        var matching = new bool[ named.Length ];
        var containers = new bool[ named.Length ];
        for ( var index = 0; index < named.Length; index ++ )
        {
            if ( !pattern.IsMatch( named[ index ].Text ) )
                continue;

            matching[ index ] = true;
            for ( var container = named[ index ].Container; container >= 0 && !containers[ container ]; container = named[ container ].Container )
            {
                containers[ container ] = true;
            }
        }

        return Enumerable.Range( 0, named.Length ).Where( index => matching[ index ] && !containers[ index ] );
    }

    private static IndexedDocument IndexDocument( string path, IElement? root, string? body ) =>
        new( path, root?.TextContent ?? "", body, NamedElements( root ) );

    /// <summary>The elements with an ID under and including the root in document order, each with the nearest named element around it.</summary>
    private static ImmutableArray<NamedText> NamedElements( IElement? root )
    {
        if ( root is null )
            return [];

        var named = ImmutableArray.CreateBuilder<NamedText>();
        Stack<( IElement Element, int Container )> pending = new();
        pending.Push( ( root, - 1 ) );
        while ( pending.TryPop( out var entry ) )
        {
            var container = entry.Container;
            if ( !string.IsNullOrEmpty( entry.Element.Id ) )
            {
                named.Add( new( entry.Element.Id, entry.Element.TextContent, container ) );
                container = named.Count - 1;
            }

            // Children are pushed last first, so they are visited in document order.
            for ( var child = entry.Element.LastElementChild; child is not null; child = child.PreviousElementSibling )
            {
                pending.Push( ( child, container ) );
            }
        }

        return named.ToImmutable();
    }
}
