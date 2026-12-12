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
    public static ( string Word, int SourceOffset )? LocateInMarkup( string source, int anchor, int active ) =>
        LocateInMarkup( source, anchor, active, CancellationToken.None );

    internal static ( string Word, int SourceOffset )? LocateInMarkup( string source, int anchor, int active, CancellationToken cancellationToken )
    {
        var start = Math.Clamp( Math.Min( anchor, active ), 0, source.Length );
        var end = Math.Clamp( Math.Max( anchor, active ), 0, source.Length );
        var ( decoded, first, last, caretInMarkup, references ) = ProjectMarkup( source, start, end, cancellationToken );

        if ( start == end )
            return caretInMarkup ? null : ResultAt( first );
        for ( var offset = first; offset < last; offset ++ )
        {
            cancellationToken.ThrowIfCancellationRequested();
            if ( HasWordRuneAt( decoded, offset ) )
                return ResultAt( offset );
        }

        return null;

        ( string Word, int SourceOffset )? ResultAt( int offset ) => WordRangeAt( decoded, offset ) is { } range
            ? ( decoded[ range ].Normalize( NormalizationForm.FormC ), ToSourceOffset( range.Start.Value, references ) )
            : null;
    }

    private readonly record struct DecodedReference( int SourceOffset, int TextOffset, int SourceLength, int TextLength );

    /// <summary>Map the selection as we encounter markup and entities in source order. CDATA contents stay literal.</summary>
    private static ( string Text, int Start, int End, bool CaretInMarkup, List<DecodedReference> References ) ProjectMarkup(
        string source, int start, int end, CancellationToken cancellationToken )
    {
        cancellationToken.ThrowIfCancellationRequested();
        if ( !source.AsSpan().ContainsAny( '<', '&' ) )
            return ( source, start, end, false, [] );

        var result = new StringBuilder( source.Length );
        var references = new List<DecodedReference>();
        var copied = 0;
        var first = start;
        var last = end;
        var caretInMarkup = false;
        foreach ( var node in LexicalMarkup.Nodes( source ) )
        {
            cancellationToken.ThrowIfCancellationRequested();
            AppendText( node.Start );
            if ( node.Literal is { } literal )
            {
                Hide( node.Start, literal.Start.Value );
                result.Append( source.AsSpan( literal ) );
                Hide( literal.End.Value, node.End );
            }
            else if ( node.Inline )
            {
                Hide( node.Start, node.End );
            }
            else
            {
                caretInMarkup |= start > node.Start && start < node.End;
                result.Append( ' ', node.End - node.Start );
                copied = node.End;
            }
        }
        AppendText( source.Length );
        return ( result.ToString(), first, last, caretInMarkup, references );

        void Hide( int from, int to )
        {
            caretInMarkup |= start > from && start < to;
            Replace( from, to, "" );
        }

        void AppendText( int until )
        {
            var from = copied;
            var text = source.AsSpan( from, until - from );
            if ( text.Contains( '&' ) )
            {
                foreach ( var match in CharacterReferences().EnumerateMatches( text ) )
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    var index = from + match.Index;
                    var entity = source.Substring( index, match.Length );
                    var decoded = WebUtility.HtmlDecode( entity );
                    if ( decoded == entity )
                        continue;
                    result.Append( source, copied, index - copied );
                    Replace( index, index + match.Length, decoded );
                }
            }

            result.Append( source, copied, until - copied );
            copied = until;
        }

        void Replace( int from, int to, string replacement )
        {
            references.Add( new( from, result.Length, to - from, replacement.Length ) );
            var removed = to - from - replacement.Length;
            if ( start >= to )
            {
                first -= removed;
            }
            else if ( start > from )
            {
                first = result.Length;
            }
            if ( end >= to )
            {
                last -= removed;
            }
            else if ( end > from )
            {
                last = result.Length + replacement.Length;
            }
            result.Append( replacement );
            copied = to;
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

    /// <summary>One normalization rule for offline lookup and the optional online page, including partially entered UTF-16.</summary>
    internal static bool TryQuery( string? word, out string query )
    {
        try
        {
            query = word?.Trim().Normalize( NormalizationForm.FormC ) ?? "";
        }
        catch ( ArgumentException )
        {
            query = "";
            return false;
        }

        return query.EnumerateRunes().Any( IsWordRune );
    }

    public static LexicalLookupResult Find( IEnumerable<ILexicalDictionary> dictionaries, string word, string? language, Func<string, string?> otherSerbianScript, CancellationToken cancellationToken = default )
    {
        if ( !TryQuery( word, out var query ) )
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
