using System.Collections.Immutable;
using System.Globalization;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;

namespace Vipl.BookProof.Lexicon;

/// <summary>How a part of a dictionary article is written, so a view can show it without guessing.</summary>
public enum LexicalTextKind
{
    Plain, Html, Phonetic, Markup
}

public sealed record LexicalText( LexicalTextKind Kind, string Text );

/// <summary>One article: the headword as the dictionary spells it and the parts of its text in their order.</summary>
public sealed record LexicalEntry( string Headword, ImmutableArray<LexicalText> Parts );

/// <summary>
/// What a dictionary says about itself, shown as attribution with every article: its name, author and description as
/// its files state them, the language its headwords are in as the user assigned it, and the file it was read from.
/// </summary>
public sealed record LexicalDictionaryInfo( string Name, string? Language, int WordCount, string Author, string Description, string Source );

/// <summary>How a word led to an article.</summary>
public enum LexicalMatchKind
{
    Exact, CaseFolded, Inflected, Transliterated
}

public sealed record LexicalMatch( LexicalDictionaryInfo Dictionary, LexicalEntry Entry, LexicalMatchKind Kind );

/// <summary>
/// An offline dictionary of definitions or translations (#440). It is distinct from a spelling list: it answers what
/// a word means, and a word it lacks is not a mistake. A provider reads its own file format behind this contract.
/// </summary>
public interface ILexicalDictionary
{
    LexicalDictionaryInfo Info { get; }

    /// <summary>
    /// The articles for <paramref name="word"/>: headwords spelled exactly so, then headwords that differ in case, then
    /// headwords the dictionary lists the word as a form of. Empty when the dictionary does not know the word.
    /// </summary>
    ImmutableArray<LexicalMatch> Find( string word, CancellationToken cancellationToken = default );
}

public enum LexicalLookupStatus
{
    Found, NotFound, NoDictionary, NoWord, Incomplete
}

/// <summary>The word that was looked up, the language it was looked up in, and every article found, best match first.</summary>
public sealed record LexicalLookupResult( LexicalLookupStatus Status, string Word, string? Language, ImmutableArray<LexicalMatch> Matches )
{
    /// <summary>Selected dictionaries whose articles could not be read during this lookup.</summary>
    public ImmutableArray<( LexicalDictionaryInfo Dictionary, string Reason )> Failures { get; init; } = [];
}

/// <summary>
/// Looks a word up in the dictionaries of its language. Nothing leaves the process: only the given dictionaries are
/// read. A Serbian word is also looked up in the other script, because a dictionary is written in one of them.
/// </summary>
public static partial class LexicalLookup
{
    private const string Serbian = "sr";
    private const string CDataStart = "<![CDATA[", CDataEnd = "]]>";
    private static readonly char[] InnerWordMarks = [ '\'', '’', '-', '‑' ];

    /// <summary>
    /// The word at <paramref name="offset"/> of <paramref name="text"/>: letters, marks and digits with apostrophes and
    /// hyphens between them, or null when the offset is not in or at the end of a word.
    /// </summary>
    public static string? WordAt( string text, int offset ) =>
        WordRangeAt( text, offset ) is { } range ? text[ range ].Normalize( NormalizationForm.FormC ) : null;

    private static Range? WordRangeAt( string text, int offset )
    {
        if ( offset < 0 || offset > text.Length )
            return null;

        var start = offset;
        if ( !Inside( start ) )
        {
            start --;
        }

        if ( !Inside( start ) )
            return null;
        var end = start;
        while ( Inside( start - 1 ) )
        {
            start --;
        }

        while ( Inside( end + 1 ) )
        {
            end ++;
        }

        return start .. ( end + 1 );

        bool Inside( int index ) => HasWordRuneAt( text, index ) ||
            index > 0 && index < text.Length - 1 && InnerWordMarks.Contains( text[ index ] ) &&
            HasWordRuneAt( text, index - 1 ) && HasWordRuneAt( text, index + 1 );
    }

    /// <summary>
    /// The word to look up in markup <paramref name="source"/> for a caret or selection: the word at a caret outside a
    /// tag, or the first word of the selected text. Tag and attribute names are never words.
    /// </summary>
    public static string? WordInMarkup( string source, int anchor, int active ) => LocateInMarkup( source, anchor, active )?.Word;

    /// <summary>Includes the original source offset of the looked-up word, even when it starts with an XHTML character reference.</summary>
    public static ( string Word, int SourceOffset )? LocateInMarkup( string source, int anchor, int active )
    {
        var start = Math.Clamp( Math.Min( anchor, active ), 0, source.Length );
        var end = Math.Clamp( Math.Max( anchor, active ), 0, source.Length );
        var text = ProjectMarkup( source, start, out var caretInMarkup, out var literalRuns, out var invisibleRuns );
        var ( decoded, first, last, references ) = DecodeText( text, start, end, literalRuns, invisibleRuns );

        if ( start == end )
            return caretInMarkup ? null : ResultAt( first );
        for ( var offset = first; offset < last; offset ++ )
        {
            if ( HasWordRuneAt( decoded, offset ) )
                return ResultAt( offset );
        }

        return null;

        ( string Word, int SourceOffset )? ResultAt( int offset ) => WordRangeAt( decoded, offset ) is { } range
            ? ( decoded[ range ].Normalize( NormalizationForm.FormC ), ToSourceOffset( range.Start.Value, references ) )
            : null;
    }

    /// <summary>Blanks markup while recording literal CDATA and zero-width markup within visible words.</summary>
    private static string ProjectMarkup( string source, int caret, out bool caretInMarkup, out List<Range> literalRuns, out List<Range> invisibleRuns )
    {
        var text = source.ToCharArray();
        caretInMarkup = false;
        literalRuns = [];
        invisibleRuns = [];
        var start = source.IndexOf( '<' );
        while ( start >= 0 )
        {
            if ( source.AsSpan( start ).StartsWith( CDataStart, StringComparison.Ordinal ) &&
                source.IndexOf( CDataEnd, start + CDataStart.Length, StringComparison.Ordinal ) is >= 0 and var literalEnd )
            {
                var literalStart = start + CDataStart.Length;
                var next = literalEnd + CDataEnd.Length;
                caretInMarkup |= caret > start && caret < literalStart || caret > literalEnd && caret < next;
                text.AsSpan( start, CDataStart.Length ).Fill( ' ' );
                text.AsSpan( literalEnd, CDataEnd.Length ).Fill( ' ' );
                literalRuns.Add( literalStart .. literalEnd );
                invisibleRuns.Add( start .. literalStart );
                invisibleRuns.Add( literalEnd .. next );
                start = source.IndexOf( '<', next );
                continue;
            }

            var invisibleEnd = CommentOrInstructionEnd( source, start );
            var end = invisibleEnd ?? MarkupEnd( source, start );
            if ( invisibleEnd is not null || InlineFormattingTag().IsMatch( source.AsSpan( start, end - start ) ) )
            {
                invisibleRuns.Add( start .. end );
            }
            caretInMarkup |= caret > start && caret < end;
            text.AsSpan( start, end - start ).Fill( ' ' );
            start = source.IndexOf( '<', end );
        }

        return new( text );
    }

    private static int MarkupEnd( string source, int start )
    {
        var documentType = source.AsSpan( start ).StartsWith( "<!DOCTYPE", StringComparison.OrdinalIgnoreCase );
        var internalSubset = false;
        var quote = '\0';
        for ( var position = start + 1; position < source.Length; position ++ )
        {
            switch ( source[ position ] )
            {
                case var closing when quote != '\0' && closing == quote:
                    quote = '\0';
                    break;
                case var opening when quote == '\0' && opening is '\'' or '"':
                    quote = opening;
                    break;
                case '[' when documentType && quote == '\0':
                    internalSubset = true;
                    break;
                case ']' when internalSubset && quote == '\0':
                    internalSubset = false;
                    break;
                case '<' when internalSubset && quote == '\0' && CommentOrInstructionEnd( source, position ) is { } nestedEnd:
                    position = nestedEnd - 1;
                    break;
                case '>' when quote == '\0' && !internalSubset:
                    return position + 1;
            }
        }
        return source.Length;
    }

    private static int? CommentOrInstructionEnd( string source, int start )
    {
        var markup = source.AsSpan( start );
        if ( markup.StartsWith( "<!--", StringComparison.Ordinal ) )
            return EndAfter( source, start + 4, "-->" );
        if ( markup.StartsWith( "<?", StringComparison.Ordinal ) )
            return EndAfter( source, start + 2, "?>" );
        return null;
    }

    // Formatting can split a word without adding whitespace. Blocks, breaks and reference markers remain separators.
    [ GeneratedRegex( @"^</?(?:[a-z_][a-z0-9_.-]*:)?(?:b|bdi|bdo|em|i|mark|s|small|span|strong|u)(?=[\s/>])", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant ) ]
    private static partial Regex InlineFormattingTag();

    private static int EndAfter( string source, int start, string terminator )
    {
        var end = source.IndexOf( terminator, start, StringComparison.Ordinal );
        return end >= 0 ? end + terminator.Length : source.Length;
    }

    private readonly record struct DecodedReference( int SourceOffset, int TextOffset, int SourceLength, int TextLength );

    private readonly record struct TextChange( int Start, int Length, string Text );

    /// <summary>Maps caret and selection offsets through character references and invisible XML nodes.</summary>
    private static ( string Text, int Start, int End, List<DecodedReference> References ) DecodeText( string text, int start, int end,
        List<Range> literalRuns, List<Range> invisibleRuns )
    {
        if ( invisibleRuns.Count == 0 && !text.Contains( '&' ) )
            return ( text, start, end, [] );

        var result = new StringBuilder( text.Length );
        var references = new List<DecodedReference>();
        var copied = 0;
        var first = start;
        var last = end;
        var changes = EntityChanges( text, literalRuns );
        if ( invisibleRuns.Count > 0 )
        {
            changes = changes.Concat( invisibleRuns.Select( range => new TextChange( range.Start.Value, range.End.Value - range.Start.Value, "" ) ) )
                .OrderBy( change => change.Start );
        }

        foreach ( var change in changes )
        {
            result.Append( text, copied, change.Start - copied );
            references.Add( new( change.Start, result.Length, change.Length, change.Text.Length ) );
            copied = change.Start + change.Length;
            var removed = change.Length - change.Text.Length;
            if ( start >= copied )
            {
                first -= removed;
            }
            else if ( start > change.Start )
            {
                first = result.Length;
            }
            if ( end >= copied )
            {
                last -= removed;
            }
            else if ( end > change.Start )
            {
                last = result.Length + change.Text.Length;
            }
            result.Append( change.Text );
        }

        result.Append( text, copied, text.Length - copied );
        return ( result.ToString(), first, last, references );
    }

    private static IEnumerable<TextChange> EntityChanges( string text, List<Range> literalRuns )
    {
        var literal = 0;
        foreach ( Match entity in CharacterReferences().Matches( text ) )
        {
            while ( literal < literalRuns.Count && literalRuns[ literal ].End.Value <= entity.Index )
            {
                literal ++;
            }
            if ( literal < literalRuns.Count && literalRuns[ literal ].Start.Value <= entity.Index )
                continue;

            var decoded = WebUtility.HtmlDecode( entity.Value );
            if ( decoded != entity.Value )
            {
                yield return new( entity.Index, entity.Length, decoded );
            }
        }
    }

    private static int ToSourceOffset( int offset, List<DecodedReference> references )
    {
        var index = references.FindLastIndex( reference => reference.TextOffset <= offset );
        if ( index < 0 )
            return offset;

        var preceding = references[ index ];
        var distance = offset - preceding.TextOffset;
        return distance < preceding.TextLength ? preceding.SourceOffset : preceding.SourceOffset + preceding.SourceLength + distance - preceding.TextLength;
    }

    [ GeneratedRegex( "&(?:#[xX][0-9a-fA-F]+|#[0-9]+|[a-zA-Z][a-zA-Z0-9]*);" ) ]
    private static partial Regex CharacterReferences();

    /// <summary>The dictionaries nearest to <paramref name="language"/>: those of its primary language, else those without a language.</summary>
    private static ImmutableArray<ILexicalDictionary> Nearest( IEnumerable<ILexicalDictionary> dictionaries, string? language )
    {
        var all = dictionaries.ToImmutableArray();
        if ( Primary( language ) is not { } primary )
            return all;
        var same = all.Where( dictionary => Primary( dictionary.Info.Language ) == primary ).ToImmutableArray();
        return same.IsEmpty ? [ .. all.Where( dictionary => Primary( dictionary.Info.Language ) is null ) ] : same;
    }

    public static LexicalLookupResult Find( IEnumerable<ILexicalDictionary> dictionaries, string word, string? language, Func<string, string?> otherSerbianScript, CancellationToken cancellationToken = default )
    {
        var query = word.Trim().Normalize( NormalizationForm.FormC );
        if ( !query.EnumerateRunes().Any( IsWordRune ) )
            return new( LexicalLookupStatus.NoWord, query, language, [] );
        var nearest = Nearest( dictionaries, language );
        if ( nearest.IsEmpty )
            return new( LexicalLookupStatus.NoDictionary, query, language, [] );
        var matches = ImmutableArray.CreateBuilder<LexicalMatch>();
        var failures = ImmutableArray.CreateBuilder<( LexicalDictionaryInfo, string )>();
        foreach ( var dictionary in nearest )
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                var found = dictionary.Find( query, cancellationToken );
                if ( found.IsEmpty && Primary( dictionary.Info.Language ?? language ) == Serbian && otherSerbianScript( query ) is { } other )
                {
                    found = [ .. dictionary.Find( other, cancellationToken ).Select( match => match with
                    {
                        Kind = LexicalMatchKind.Transliterated
                    } ) ];
                }
                matches.AddRange( found );
            }
            catch ( Exception error ) when ( error is IOException or InvalidDataException or UnauthorizedAccessException )
            {
                failures.Add( ( dictionary.Info, error.Message ) );
            }
        }

        var ordered = matches
            .OrderBy( match => match.Kind )
            .ToImmutableArray();
        var status = ordered.Length > 0 ? LexicalLookupStatus.Found
            : failures.Count > 0 ? LexicalLookupStatus.Incomplete : LexicalLookupStatus.NotFound;
        return new( status, query, language, ordered )
        {
            Failures = failures.ToImmutable()
        };
    }

    /// <summary>Recognizes either UTF-16 code unit of a word rune so native caret and selection offsets stay valid.</summary>
    private static bool HasWordRuneAt( string text, int index )
    {
        if ( index < 0 || index >= text.Length )
            return false;
        if ( char.IsLowSurrogate( text[ index ] ) )
        {
            return index > 0 && char.IsHighSurrogate( text[ index - 1 ] ) &&
                Rune.TryGetRuneAt( text, index - 1, out var pair ) && IsWordRune( pair );
        }
        return Rune.TryGetRuneAt( text, index, out var rune ) && IsWordRune( rune );
    }

    private static bool IsWordRune( Rune rune ) => Rune.IsLetterOrDigit( rune ) ||
        Rune.GetUnicodeCategory( rune ) is UnicodeCategory.NonSpacingMark or UnicodeCategory.SpacingCombiningMark;

    private static string? Primary( string? language ) => string.IsNullOrWhiteSpace( language ) ? null : language.Split( '-', '_' )[ 0 ].ToLowerInvariant();
}
