using System.Globalization;

namespace Vipl.BookProof.Typography;

/// <summary>
/// Pairs straight quotation marks into the marks of one convention without guessing. A straight mark opens after a space, an opening
/// bracket, a dash or the start of the text and closes before a space, punctuation or the end; neighbouring quotation marks are looked
/// through, so nested quotations pair too. Marks of the convention already in the text take part as written. A straight mark changes only
/// together with a partner of its kind; one that could open or close, or whose partner is missing, stays as written and is returned as
/// unresolved. An apostrophe between two letters or digits, or before a digit, becomes ’ whatever the convention.
/// </summary>
internal static class QuotePairing
{
    internal const char Apostrophe = '’';

    /// <summary>Straight and typographic quotation marks of every convention, which a neighbouring mark looks through.</summary>
    private const string QuotationMarks = "\"'„“”‟‚‘’‛«»‹›";

    private enum Kind
    {
        Double, Single
    }

    private enum Role
    {
        Open, Close, Unclear
    }

    private readonly record struct OpenMark( int Index, Kind Kind, bool Straight );

    /// <summary>
    /// The replacements for the straight marks of <paramref name="text"/> and the positions of those left unresolved, both in text order,
    /// skipping <paramref name="skipped"/> ranges. Without a convention only apostrophes change, and every other straight mark is unresolved.
    /// </summary>
    internal static ( List<TypographyReplacement> Replacements, List<int> Unresolved ) Pair( string text, TypographyRules.Quotes? quotes,
        List<( int Start, int End )> skipped )
    {
        var replacements = new List<TypographyReplacement>();
        var unresolved = new List<int>();
        var open = new List<OpenMark>();
        for ( var index = 0; index < text.Length; index ++ )
        {
            var character = text[ index ];
            if ( !QuotationMarks.Contains( character ) || TypographyText.Overlaps( skipped, index, index + 1 ) )
                continue;
            if ( character is '"' or '\'' )
            {
                Straight( index, character == '"' ? Kind.Double : Kind.Single );
            }
            else if ( quotes is not null )
            {
                Typographic( index, character, quotes );
            }
        }
        unresolved.AddRange( open.Where( mark => mark.Straight ).Select( mark => mark.Index ) );
        replacements.Sort( ( left, right ) => left.Start.CompareTo( right.Start ) );
        unresolved.Sort();
        return ( replacements, unresolved );

        void Straight( int index, Kind kind )
        {
            if ( kind == Kind.Single && IsApostrophe( text, index ) )
            {
                replacements.Add( new( index, 1, Apostrophe.ToString() ) );
                return;
            }
            switch ( quotes is null ? Role.Unclear : RoleAt( text, index ) )
            {
                case Role.Open:
                    open.Add( new( index, kind, true ) );
                    break;
                case Role.Close:
                    Close( index, kind, true );
                    break;
                case Role.Unclear:
                default:
                    unresolved.Add( index );
                    break;
            }
        }

        void Typographic( int index, char character, TypographyRules.Quotes convention )
        {
            if ( character == convention.DoubleOpen )
            {
                open.Add( new( index, Kind.Double, false ) );
            }
            else if ( character == convention.DoubleClose )
            {
                Close( index, Kind.Double, false );
            }
            else if ( character == convention.SingleOpen )
            {
                open.Add( new( index, Kind.Single, false ) );
            }
            else if ( character == convention.SingleClose && !( character == Apostrophe && IsApostrophe( text, index ) ) )
            {
                Close( index, Kind.Single, false );
            }
        }

        void Close( int index, Kind kind, bool straight )
        {
            var partner = open.FindLastIndex( mark => mark.Kind == kind );
            if ( partner < 0 )
            {
                if ( straight )
                {
                    unresolved.Add( index );
                }
                return;
            }
            unresolved.AddRange( open.Skip( partner + 1 ).Where( mark => mark.Straight ).Select( mark => mark.Index ) );
            var opening = open[ partner ];
            open.RemoveRange( partner, open.Count - partner );
            if ( opening.Straight )
            {
                replacements.Add( new( opening.Index, 1, Mark( quotes!, kind, true ) ) );
            }
            if ( straight )
            {
                replacements.Add( new( index, 1, Mark( quotes!, kind, false ) ) );
            }
        }
    }

    /// <summary>An apostrophe between two letters or digits (don't, O'Nil) or before a digit ('99) rather than a quotation mark.</summary>
    private static bool IsApostrophe( string text, int index ) => index + 1 < text.Length &&
        ( char.IsDigit( text[ index + 1 ] ) || index > 0 && char.IsLetterOrDigit( text[ index - 1 ] ) && char.IsLetterOrDigit( text[ index + 1 ] ) );

    /// <summary>Whether the straight mark at <paramref name="index"/> opens, closes or could do either, judged by the characters around its run of marks.</summary>
    private static Role RoleAt( string text, int index )
    {
        var before = index - 1;
        while ( before >= 0 && QuotationMarks.Contains( text[ before ] ) )
        {
            before --;
        }
        var after = index + 1;
        while ( after < text.Length && QuotationMarks.Contains( text[ after ] ) )
        {
            after ++;
        }
        var opens = before < 0 || char.IsWhiteSpace( text[ before ] ) ||
            CharUnicodeInfo.GetUnicodeCategory( text[ before ] ) is UnicodeCategory.OpenPunctuation or UnicodeCategory.DashPunctuation;
        var closes = after == text.Length || char.IsWhiteSpace( text[ after ] ) ||
            CharUnicodeInfo.GetUnicodeCategory( text[ after ] ) is UnicodeCategory.ClosePunctuation or UnicodeCategory.OtherPunctuation or UnicodeCategory.DashPunctuation;
        return opens == closes ? Role.Unclear : opens ? Role.Open : Role.Close;
    }

    private static string Mark( TypographyRules.Quotes quotes, Kind kind, bool opening ) => ( kind, opening ) switch
    {
        ( Kind.Double, true ) => quotes.DoubleOpen.ToString(),
        ( Kind.Double, false ) => quotes.DoubleClose.ToString(),
        ( _, true ) => quotes.SingleOpen.ToString(),
        _ => quotes.SingleClose.ToString()
    };
}
