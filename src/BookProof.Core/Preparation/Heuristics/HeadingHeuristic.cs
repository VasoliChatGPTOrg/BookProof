using System.Collections.Frozen;
using System.Text.RegularExpressions;

namespace Vipl.BookProof.Core;

/// <summary>What a detected heading opens: a part of the book, a chapter, or a named section such as a prologue.</summary>
internal enum HeadingKind
{
    Part, Chapter, Section
}

/// <summary>The heading levels the book already uses for each kind of heading, and whether it is divided into parts.</summary>
internal sealed class HeadingSurvey( IReadOnlyDictionary<HeadingKind, int> existingLevels, bool hasParts )
{
    internal int? ExistingLevel( HeadingKind kind ) => existingLevels.TryGetValue( kind, out var level ) ? level : null;

    internal bool HasParts => hasParts;
}

/// <summary>
/// Detects unmarked headings: a short, isolated running-text block such as <c>CHAPTER 3</c>, <c>Glava III</c>, <c>ГЛАВА III</c>,
/// a bare chapter number or a section word such as <c>Prolog</c>, followed by body text. The proposed level is the one the book
/// already uses for headings of the same kind; otherwise a part is level 1 and a chapter or section is level 1, or level 2
/// below parts. A block inside a sentence (the text before it is open and the text after it continues in lowercase) is a page
/// number or running head left by OCR, never a heading.
/// </summary>
internal static partial class HeadingHeuristic
{
    /// <summary>A heading is a line, not a sentence; longer blocks are body text.</summary>
    internal const int MaximumHeadingLength = 60;

    private const int HighestLevel = 1;

    private static readonly FrozenDictionary<string, HeadingKind> Keywords = new Dictionary<string, HeadingKind>
    {
        [ "part" ] = HeadingKind.Part,
        [ "book" ] = HeadingKind.Part,
        [ "deo" ] = HeadingKind.Part,
        [ "dio" ] = HeadingKind.Part,
        [ "knjiga" ] = HeadingKind.Part,
        [ "део" ] = HeadingKind.Part,
        [ "дио" ] = HeadingKind.Part,
        [ "књига" ] = HeadingKind.Part,
        [ "chapter" ] = HeadingKind.Chapter,
        [ "glava" ] = HeadingKind.Chapter,
        [ "poglavlje" ] = HeadingKind.Chapter,
        [ "глава" ] = HeadingKind.Chapter,
        [ "поглавље" ] = HeadingKind.Chapter
    }.ToFrozenDictionary( StringComparer.Ordinal );

    private static readonly FrozenSet<string> SectionWords = new[]
    {
        "prologue", "epilogue", "preface", "foreword", "introduction", "afterword", "prolog", "epilog", "predgovor", "uvod", "pogovor",
        "пролог", "епилог", "предговор", "увод", "поговор"
    }.ToFrozenSet( StringComparer.Ordinal );

    private sealed record Heading( HeadingKind Kind, string Label, bool BareNumber, bool Arabic );

    [ GeneratedRegex( @"^(?<keyword>\p{L}+)\s+(?<number>\p{Nd}{1,3}|[IVXLCDM]{1,9})\.?(?:\s*[.:—–-]\s*\S.*)?$", RegexOptions.CultureInvariant ) ]
    private static partial Regex KeywordHeading();

    [ GeneratedRegex( @"^(?<number>\p{Nd}{1,3}|[IVXLCDM]{1,9})\.?$", RegexOptions.CultureInvariant ) ]
    private static partial Regex BareNumberLine();

    [ GeneratedRegex( "^M{0,3}(?:CM|CD|D?C{0,3})(?:XC|XL|L?X{0,3})(?:IX|IV|V?I{0,3})$", RegexOptions.CultureInvariant ) ]
    private static partial Regex RomanNumeral();

    /// <summary>The levels of the book's existing headings by kind, and whether parts exist marked or unmarked.</summary>
    internal static HeadingSurvey Survey( IReadOnlyList<HeuristicDocumentModel> documents )
    {
        var levels = new Dictionary<HeadingKind, Dictionary<int, int>>();
        var hasParts = false;
        foreach ( var block in documents.SelectMany( document => document.Blocks ) )
        {
            var level = HtmlGrammar.Headings.IndexOf( block.Element.Local ) + 1;
            if ( level < HighestLevel && !IsCandidate( block ) || Classify( block ) is not { } heading )
                continue;
            hasParts |= heading.Kind == HeadingKind.Part;
            if ( level < HighestLevel )
                continue;
            if ( !levels.TryGetValue( heading.Kind, out var counts ) )
            {
                counts = new Dictionary<int, int>();
                levels[ heading.Kind ] = counts;
            }

            counts[ level ] = counts.GetValueOrDefault( level ) + 1;
        }

        var existing = levels.ToDictionary( entry => entry.Key, entry => entry.Value
            .OrderByDescending( count => count.Value )
            .ThenBy( count => count.Key )
            .First().Key );
        return new( existing, hasParts );
    }

    internal static IEnumerable<HeuristicProposal> Propose( HeuristicDocumentModel document, HeadingSurvey survey, CancellationToken ct )
    {
        foreach ( var block in document.Blocks )
        {
            ct.ThrowIfCancellationRequested();
            if ( !IsCandidate( block ) || Classify( block ) is not { } heading )
                continue;

            var previous = NeighbourText( document, block, backward: true );
            var next = NeighbourText( document, block, backward: false );
            if ( next is null || !IsBodyText( next ) )
                continue;

            var isolated = previous is null || EndsSentence( previous );
            if ( !isolated && StartsLowercase( next ) )
                continue;

            yield return Mark( document, block, heading, survey, isolated );
        }
    }

    private static HeuristicProposal Mark( HeuristicDocumentModel document, HeuristicTextBlock block, Heading heading, HeadingSurvey survey, bool isolated )
    {
        List<HeuristicEvidence> evidence = [ heading.BareNumber
            ? new( HeuristicEvidenceKind.HeadingNumber, true, heading.Label )
            : new( HeuristicEvidenceKind.HeadingKeyword, true, heading.Label ) ];
        if ( heading.Arabic )
        {
            evidence.Add( new( HeuristicEvidenceKind.MayBePageNumber, false ) );
        }

        if ( block.VisibleText.Any( char.IsLetter ) && !block.VisibleText.Any( char.IsLower ) )
        {
            evidence.Add( new( HeuristicEvidenceKind.Capitals, true ) );
        }

        evidence.Add( new( HeuristicEvidenceKind.BodyTextFollows, true ) );
        evidence.Add( isolated ? new( HeuristicEvidenceKind.IsolatedBlock, true ) : new( HeuristicEvidenceKind.NotIsolated, false ) );
        var level = survey.ExistingLevel( heading.Kind ) ?? DefaultLevel( heading.Kind, survey );
        evidence.Add( new( survey.ExistingLevel( heading.Kind ) is null ? HeuristicEvidenceKind.DefaultHeadingLevel : HeuristicEvidenceKind.HeadingLevelFromBook,
            true, "", level ) );

        var element = block.Element;
        var source = document.Source;
        return new( HeuristicRule.Headings,
            HeuristicAction.MarkHeading,
            document.Path,
            element.Start,
            element.End - element.Start,
            source[ element.Start .. element.End ],
            HeuristicMarkup.Rename( source, element, HtmlGrammar.Headings[ level - 1 ] ),
            HeuristicEvidence.Grade( evidence ),
            [ .. evidence ],
            block.VisibleText,
            level );
    }

    private static int DefaultLevel( HeadingKind kind, HeadingSurvey survey ) => kind == HeadingKind.Part || !survey.HasParts ? HighestLevel : HighestLevel + 1;

    private static bool IsCandidate( HeuristicTextBlock block ) =>
        block is { RunningText: true, IsLine: true, IsBlank: false, HasEmbeddedContent: false, HasOpaqueMarkup: false } &&
        block.VisibleText.Length <= MaximumHeadingLength;

    /// <summary>The heading a block's first line names, if it is a keyword with a number, a section word or a bare chapter number.</summary>
    private static Heading? Classify( HeuristicTextBlock block )
    {
        var line = block.Text.Split( '\n' ).Select( Collapse ).FirstOrDefault( text => text.Length > 0 ) ?? "";
        var keyword = KeywordHeading().Match( line );
        if ( keyword.Success && Keywords.TryGetValue( keyword.Groups[ "keyword" ].Value.ToLowerInvariant(), out var kind ) && IsNumber( keyword.Groups[ "number" ].Value ) )
            return new( kind, keyword.Groups[ "keyword" ].Value + " " + keyword.Groups[ "number" ].Value, false, false );
        if ( SectionWords.Contains( line.TrimEnd( '.' ).ToLowerInvariant() ) )
            return new( HeadingKind.Section, line.TrimEnd( '.' ), false, false );

        var bare = BareNumberLine().Match( line );
        if ( !bare.Success || !IsNumber( bare.Groups[ "number" ].Value ) || block.VisibleText != line )
            return null;
        var number = bare.Groups[ "number" ].Value;
        return new( HeadingKind.Chapter, number, true, char.IsDigit( number[ 0 ] ) );
    }

    private static bool IsNumber( string number ) => char.IsDigit( number[ 0 ] ) || RomanNumeral().IsMatch( number );

    private static string Collapse( string line ) => string.Join( ' ', line.Split( ( char[]? ) null, StringSplitOptions.RemoveEmptyEntries ) );

    /// <summary>
    /// The nearest text block before or after this one in the same container, past empty paragraphs and page markers; none at a
    /// container edge or another element.
    /// </summary>
    private static HeuristicTextBlock? NeighbourText( HeuristicDocumentModel document, HeuristicTextBlock block, bool backward )
    {
        for ( var index = Step( block.Index ); index >= 0; index = Step( index ) )
        {
            if ( document.Elements[ index ].IsPageMarker )
                continue;
            if ( document.BlockAt( index ) is not { } neighbour )
                return null;
            if ( !neighbour.IsBlank )
                return neighbour;
        }

        return null;

        int Step( int index ) => backward ? document.PreviousSibling( index ) : document.NextSibling( index );
    }

    private static bool IsBodyText( HeuristicTextBlock block ) => block is { RunningText: true, IsLine: true } &&
        ( block.VisibleText.Length > MaximumHeadingLength || EndsSentence( block ) ) && Classify( block ) is null;

    private static bool EndsSentence( HeuristicTextBlock block ) => !block.IsLine ||
        block.VisibleText.TrimEnd( '"', '\'', '”', '’', '“', '»', '«', ')', ']' ) is { Length: > 0 } text && text[ ^ 1 ] is '.' or '!' or '?' or '…';

    private static bool StartsLowercase( HeuristicTextBlock block ) => block.VisibleText.Length > 0 && char.IsLower( block.VisibleText[ 0 ] );
}
