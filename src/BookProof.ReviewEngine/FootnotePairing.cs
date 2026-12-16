using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using AngleSharp.Dom;

namespace Vipl.BookProof.ReviewEngine;

/// <summary>
/// A footnote of one book: its body, the reference that links to it, the label readers see and its text. Two notes are
/// equal when they hold the same document and element objects and equal text, words and place.
/// </summary>
public sealed record BookFootnote( ContentDocument Document, IElement Body, ContentDocument? ReferenceDocument, IElement? Reference, string Label, string Text )
{
    /// <summary>The note's words in reading order, lowercased, without its backlink.</summary>
    internal ImmutableArray<string> Words { get; init; } = [];

    /// <summary>The running-text words just before the body, which identify where it stands in its document.</summary>
    internal ImmutableArray<string> Place { get; init; } = [];

    public bool Equals( BookFootnote? other ) => other is not null && Equals( Document, other.Document ) && Equals( Body, other.Body ) &&
        Equals( ReferenceDocument, other.ReferenceDocument ) && Equals( Reference, other.Reference ) && Label == other.Label && Text == other.Text &&
        ContentEquality.Same( Words, other.Words ) && ContentEquality.Same( Place, other.Place );

    public override int GetHashCode() =>
        HashCode.Combine( Document, Body, ReferenceDocument, Reference, Label, Text, ContentEquality.Hash( Words ), ContentEquality.Hash( Place ) );
}

/// <summary>A range of one book's running text that holds the other book's footnote.</summary>
public sealed record FootnotePassage( int Start, int Length )
{
    private int End => Start + Length;

    internal bool Overlaps( int start, int length ) => start < End && start + Math.Max( 1, length ) > Start;
}

/// <summary>What differs between a footnote and its pair; a note without a pair is missing or added.</summary>
[ Flags ]
public enum FootnoteChange
{
    None = 0,
    Missing = 1,
    Added = 2,

    /// <summary>The note body stands in another file or elsewhere in its file.</summary>
    Moved = 4,

    /// <summary>The Original's note is running text in the Revision.</summary>
    IntoText = 8,

    /// <summary>The Original's running text holds what the Revision makes a note.</summary>
    OutOfText = 16,
    Renumbered = 32,
    ReferenceMoved = 64,
    TextChanged = 128
}

/// <summary>An Original footnote and the Revision's that holds the same note, or the running text that holds it in the other book.</summary>
public sealed record FootnotePair( BookFootnote? Original, BookFootnote? Revision, FootnotePassage? OriginalPassage = null, FootnotePassage? RevisionPassage = null )
{
    public FootnoteChange Changes { get; init; }

    public string Label => Revision?.Label is { Length: > 0 } label ? label : Original?.Label ?? "";
}

/// <summary>
/// Pairs the footnotes of two books by their text, their identity and then similar words, never by their position, so a note
/// moved within its file, to the end of a chapter, into another file or renumbered stays one note. A note without a pair is
/// looked for in the other book's running text, where an unmarked edition keeps its notes.
/// </summary>
public static partial class FootnotePairing
{
    /// <summary>The share of their distinct words that two notes, or a note and a running-text passage, must share to pair.</summary>
    private const double MinimumSimilarity = .6;

    /// <summary>Notes with fewer words are not looked for in running text, where they would match by chance.</summary>
    private const int MinimumPassageWords = 4;

    /// <summary>Running-text words that occur more often than this cannot locate a note.</summary>
    private const int MaximumLocatingOccurrences = 24;

    /// <summary>A running-text passage may hold this share more words than the note it holds.</summary>
    private const double PassageSlack = .5;

    /// <summary>Running-text words before a note body that identify its place.</summary>
    private const int PlaceWords = 8;

    /// <summary>Places that share less than this share of their words are different places.</summary>
    private const double SamePlaceSimilarity = .5;

    private static readonly ConditionalWeakTable<Comparison, IReadOnlyList<FootnotePair>> PairsByComparison = new();

    /// <summary>The footnote pairs of a comparison's books, computed once per comparison; its own projections locate moved notes.</summary>
    public static IReadOnlyList<FootnotePair> Of( Comparison comparison, CancellationToken ct = default )
    {
        if ( PairsByComparison.TryGetValue( comparison, out var known ) )
            return known;
        var pairs = Pair( comparison.Before, comparison.After, ct );
        return PairsByComparison.GetValue( comparison, _ => pairs );
    }

    /// <summary>
    /// A change of running text that holds a note the other book keeps as a footnote is a moved footnote, whatever its words;
    /// other changes keep their textual assessment.
    /// </summary>
    public static ChangeAssessment AssessmentOf( this Comparison comparison, TextChange change )
    {
        if ( comparison.Options.Scope == TextScope.Footnotes )
            return change.Assessment;
        foreach ( var pair in Of( comparison ) )
        {
            if ( pair.OriginalPassage is { } original && change.BeforeLength > 0 && original.Overlaps( change.BeforeStart, change.BeforeLength ) )
                return new( ChangeAspect.Footnote, ChangeEvidence.FootnoteMovedOutOfText, true );
            if ( pair.RevisionPassage is { } revised && change.AfterLength > 0 && revised.Overlaps( change.AfterStart, change.AfterLength ) )
                return new( ChangeAspect.Footnote, ChangeEvidence.FootnoteMovedIntoText, true );
        }

        return change.Assessment;
    }

    /// <summary>Pairs the notes of the two projected books; the projections' running text locates notes that lost or gained their markup.</summary>
    public static IReadOnlyList<FootnotePair> Pair( TextProjection before, TextProjection after, CancellationToken ct = default )
    {
        var originals = Collect( before.Book, ct );
        var revisions = Collect( after.Book, ct );
        var pairs = new List<FootnotePair>();
        var open = new Unpaired( originals, revisions );
        PairEqualText( open, pairs );
        PairSameIdentity( open, pairs );
        PairSimilarText( open, pairs, ct );
        var located = new List<FootnotePassage>();
        foreach ( var note in open.Originals )
        {
            ct.ThrowIfCancellationRequested();
            var passage = Locate( note, after, located );
            pairs.Add( passage is null
                ? new( note, null )
                {
                    Changes = FootnoteChange.Missing
                }
                : new( note, null, null, passage )
                {
                    Changes = FootnoteChange.IntoText
                } );
        }

        located.Clear();
        foreach ( var note in open.Revisions )
        {
            ct.ThrowIfCancellationRequested();
            var passage = Locate( note, before, located );
            pairs.Add( passage is null
                ? new( null, note )
                {
                    Changes = FootnoteChange.Added
                }
                : new( null, note, passage )
                {
                    Changes = FootnoteChange.OutOfText
                } );
        }

        return pairs
            .Select( pair => pair.Original is not null && pair.Revision is not null ? pair with
            {
                Changes = Compare( pair.Original, pair.Revision, before, after )
            } : pair )
            .OrderBy( pair => pair.Original is { } original ? originals.IndexOf( original ) : int.MaxValue )
            .ThenBy( pair => pair.Revision is { } revision ? revisions.IndexOf( revision ) : int.MaxValue )
            .ToList();
    }

    /// <summary>The notes of both books still to pair; the remaining notes keep their reading order.</summary>
    private sealed class Unpaired( IEnumerable<BookFootnote> originals, IEnumerable<BookFootnote> revisions )
    {
        private readonly HashSet<BookFootnote> _paired = new( ReferenceEqualityComparer.Instance );
        private readonly List<BookFootnote> _originals = [ .. originals ], _revisions = [ .. revisions ];

        internal IEnumerable<BookFootnote> Originals => _originals.Where( IsOpen );

        internal IEnumerable<BookFootnote> Revisions => _revisions.Where( IsOpen );

        internal bool IsOpen( BookFootnote note ) => !_paired.Contains( note );

        internal void Take( List<FootnotePair> pairs, BookFootnote original, BookFootnote revision )
        {
            _paired.Add( original );
            _paired.Add( revision );
            pairs.Add( new( original, revision ) );
        }
    }

    /// <summary>Notes with the same words pair in reading order, so repeated notes such as "Ibid." pair one to one.</summary>
    private static void PairEqualText( Unpaired open, List<FootnotePair> pairs )
    {
        var revisions = open.Revisions
            .Where( note => note.Words.Length > 0 )
            .GroupBy( note => string.Join( ' ', note.Words ) )
            .ToDictionary( group => group.Key, group => new Queue<BookFootnote>( group ) );
        foreach ( var original in open.Originals.Where( note => note.Words.Length > 0 ).ToArray() )
        {
            if ( revisions.TryGetValue( string.Join( ' ', original.Words ), out var equal ) && equal.TryDequeue( out var revision ) )
            {
                open.Take( pairs, original, revision );
            }
        }
    }

    /// <summary>A note edited in place keeps its file and identifier.</summary>
    private static void PairSameIdentity( Unpaired open, List<FootnotePair> pairs )
    {
        var revisions = open.Revisions
            .Where( note => !string.IsNullOrEmpty( note.Body.Id ) )
            .GroupBy( note => Semantics.Key( note.Document.Path, note.Body ) )
            .ToDictionary( group => group.Key, group => group.First() );
        foreach ( var original in open.Originals.Where( note => !string.IsNullOrEmpty( note.Body.Id ) ).ToArray() )
        {
            if ( revisions.Remove( Semantics.Key( original.Document.Path, original.Body ), out var revision ) )
            {
                open.Take( pairs, original, revision );
            }
        }
    }

    /// <summary>Remaining notes pair with the most similar note that shares enough of their words, the most similar pairs first.</summary>
    private static void PairSimilarText( Unpaired open, List<FootnotePair> pairs, CancellationToken ct )
    {
        var candidates = new List<( double Score, BookFootnote Original, BookFootnote Revision )>();
        var byWord = open.Revisions
            .SelectMany( note => note.Words.Distinct().Select( word => ( word, note ) ) )
            .ToLookup( entry => entry.word, entry => entry.note );
        foreach ( var original in open.Originals )
        {
            ct.ThrowIfCancellationRequested();
            var similar = original.Words
                .Distinct()
                .SelectMany( word => byWord[ word ] )
                .Distinct()
                .Select( revision => ( Score: Similarity( original.Words, revision.Words ), original, revision ) )
                .Where( candidate => candidate.Score >= MinimumSimilarity );
            candidates.AddRange( similar );
        }

        foreach ( var ( _, original, revision ) in candidates.OrderByDescending( candidate => candidate.Score ) )
        {
            if ( open.IsOpen( original ) && open.IsOpen( revision ) )
            {
                open.Take( pairs, original, revision );
            }
        }
    }

    /// <summary>What differs between paired notes: their place, their reference's label and context and their text.</summary>
    private static FootnoteChange Compare( BookFootnote original, BookFootnote revision, TextProjection before, TextProjection after )
    {
        var changes = FootnoteChange.None;
        if ( original.Document.Path != revision.Document.Path || Similarity( original.Place, revision.Place ) < SamePlaceSimilarity )
        {
            changes |= FootnoteChange.Moved;
        }

        if ( original.Label.Length > 0 && revision.Label.Length > 0 && original.Label != revision.Label )
        {
            changes |= FootnoteChange.Renumbered;
        }

        if ( ReferenceContext( original, before ) is { } originalContext && ReferenceContext( revision, after ) is { } revisedContext && originalContext != revisedContext )
        {
            changes |= FootnoteChange.ReferenceMoved;
        }

        if ( !original.Words.SequenceEqual( revision.Words ) )
        {
            changes |= FootnoteChange.TextChanged;
        }

        return changes;
    }

    private static string? ReferenceContext( BookFootnote note, TextProjection projection ) =>
        note is { Reference: { } reference, ReferenceDocument: { } document }
        && projection.ReferencePositions.TryGetValue( Semantics.Key( document.Path, reference ), out var position )
            ? projection.ContextAt( position ) : null;

    /// <summary>The share of distinct words two word lists have in common, from 0 to 1.</summary>
    private static double Similarity( IReadOnlyCollection<string> first, IReadOnlyCollection<string> second )
    {
        if ( first.Count == 0 || second.Count == 0 )
            return first.Count == second.Count ? 1 : 0;
        var left = first.ToHashSet( StringComparer.Ordinal );
        var right = second.ToHashSet( StringComparer.Ordinal );
        return 2d * left.Count( right.Contains ) / ( left.Count + right.Count );
    }

    /// <summary>The book's footnote bodies in reading order, each with the first reference that links to it.</summary>
    private static List<BookFootnote> Collect( Book book, CancellationToken ct )
    {
        var references = new Dictionary<IElement, ( ContentDocument Document, IElement Element )>( ReferenceEqualityComparer.Instance );
        foreach ( var document in book.AllDocuments )
        {
            ct.ThrowIfCancellationRequested();
            foreach ( var reference in document.Dom.All.Where( Semantics.IsNoteRef ) )
            {
                if ( Semantics.ResolveLink( book, document, reference.GetAttribute( MarkupAttributes.Href ) ?? "", out _ ) is { } body && Semantics.IsNote( body ) )
                {
                    references.TryAdd( body, ( document, reference ) );
                }
            }
        }

        var notes = new List<BookFootnote>();
        foreach ( var document in book.AllDocuments )
        {
            ct.ThrowIfCancellationRequested();
            notes.AddRange( document.Dom.All
                .Where( Semantics.IsNote )
                .Select( body => Footnote( document, body ) ) );
        }

        return notes;

        BookFootnote Footnote( ContentDocument document, IElement body )
        {
            var linked = references.GetValueOrDefault( body );
            var text = NoteText( body );
            return new( document, body, linked.Document, linked.Element, linked.Element?.TextContent.Trim() ?? "", text )
            {
                Words = WordsOf( text ),
                Place = PlaceOf( body )
            };
        }
    }

    /// <summary>The note's text without the backlinks that return to its reference.</summary>
    private static string NoteText( IElement body ) => string.Concat( DesignDocument.TextNodes( body )
        .Where( text => !text.Ancestors<IElement>().TakeWhile( element => !ReferenceEquals( element, body ) ).Any( IsBacklink ) )
        .Select( text => text.Data ) );

    private static bool IsBacklink( IElement element ) => Semantics.IsBacklink( element ) ||
        element.LocalName == HtmlTags.Anchor && element.GetAttribute( MarkupAttributes.Href )?.Contains( '#' ) == true;

    /// <summary>The last running-text words before the body, skipping other notes, up to the start of its document's body.</summary>
    private static ImmutableArray<string> PlaceOf( IElement body )
    {
        var words = new List<string>();
        foreach ( var text in TextBefore( body ) )
        {
            words.InsertRange( 0, WordsOf( text.Data ) );
            if ( words.Count >= PlaceWords )
                break;
        }

        return [ .. words.TakeLast( PlaceWords ) ];
    }

    private static IEnumerable<IText> TextBefore( INode node )
    {
        for ( var current = node; current is not null && current is not IElement { LocalName: HtmlTags.Body }; current = current.Parent )
        {
            for ( var sibling = current.PreviousSibling; sibling is not null; sibling = sibling.PreviousSibling )
            {
                foreach ( var text in TextBackwards( sibling ) )
                {
                    yield return text;
                }
            }
        }
    }

    private static IEnumerable<IText> TextBackwards( INode node )
    {
        switch ( node )
        {
            case IText text:
                yield return text;
                yield break;
            case IElement element when Semantics.IsNote( element ):
                yield break;
        }
        for ( var child = node.LastChild; child is not null; child = child.PreviousSibling )
        {
            foreach ( var inner in TextBackwards( child ) )
            {
                yield return inner;
            }
        }
    }

    /// <summary>
    /// The running-text passage of a projection that holds a note: the shortest window, a little longer than the note, that
    /// holds most of the note's locating words. Common words cannot locate a note, and a passage never overlaps another.
    /// </summary>
    private static FootnotePassage? Locate( BookFootnote note, TextProjection projection, List<FootnotePassage> located )
    {
        if ( note.Words.Length < MinimumPassageWords )
            return null;
        var running = RunningWords( projection );
        var locating = note.Words
            .Distinct()
            .Where( word => running.Positions.TryGetValue( word, out var positions ) && positions.Count <= MaximumLocatingOccurrences )
            .ToArray();
        if ( locating.Length < MinimumPassageWords )
            return null;
        var hits = locating
            .SelectMany( word => running.Positions[ word ].Select( position => ( Position: position, Word: word ) ) )
            .OrderBy( hit => hit.Position )
            .ToArray();
        var width = ( int ) Math.Ceiling( note.Words.Length * ( 1 + PassageSlack ) );
        var counts = new Dictionary<string, int>( StringComparer.Ordinal );
        var ( best, bestFirst, bestLast ) = ( 0, 0, 0 );
        for ( int first = 0, last = 0; last < hits.Length; last ++ )
        {
            counts[ hits[ last ].Word ] = counts.GetValueOrDefault( hits[ last ].Word ) + 1;
            while ( hits[ last ].Position - hits[ first ].Position > width )
            {
                if ( -- counts[ hits[ first ].Word ] == 0 )
                {
                    counts.Remove( hits[ first ].Word );
                }

                first ++;
            }

            if ( counts.Count > best )
            {
                ( best, bestFirst, bestLast ) = ( counts.Count, first, last );
            }
        }

        if ( best < locating.Length * MinimumSimilarity )
            return null;
        var start = projection.Tokens[ running.Tokens[ hits[ bestFirst ].Position ] ].Start;
        var end = projection.Tokens[ running.Tokens[ hits[ bestLast ].Position ] ].End;
        var passage = new FootnotePassage( start, end - start );
        if ( located.Any( other => other.Overlaps( passage.Start, passage.Length ) ) )
            return null;
        located.Add( passage );
        return passage;
    }

    /// <summary>The word tokens of a projection's running text and where each word occurs among them.</summary>
    private sealed record RunningText( List<int> Tokens, Dictionary<string, List<int>> Positions );

    private static readonly ConditionalWeakTable<TextProjection, RunningText> RunningTextByProjection = new();

    private static RunningText RunningWords( TextProjection projection ) => RunningTextByProjection.GetValue( projection,
        source =>
    {
        var tokens = new List<int>();
        var positions = new Dictionary<string, List<int>>( StringComparer.Ordinal );
        for ( var index = 0; index < source.Tokens.Count && source.Tokens[ index ].End <= source.MainTextLength; index ++ )
        {
            var word = Normalize( source.Tokens[ index ].Value );
            if ( !Word().IsMatch( word ) )
                continue;
            if ( !positions.TryGetValue( word, out var list ) )
            {
                positions[ word ] = list = [];
            }

            list.Add( tokens.Count );
            tokens.Add( index );
        }

        return new( tokens, positions );
    } );

    private static ImmutableArray<string> WordsOf( string text ) => [ .. Word().Matches( text ).Select( match => Normalize( match.Value ) ) ];

    private static string Normalize( string word ) => word.Normalize().ToLower( CultureInfo.InvariantCulture );

    [ GeneratedRegex( @"[\p{L}\p{M}\p{N}]+", RegexOptions.CultureInvariant ) ]
    private static partial Regex Word();
}
