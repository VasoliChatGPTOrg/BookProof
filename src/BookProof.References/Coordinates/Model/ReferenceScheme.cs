using System.Text;

namespace Vipl.BookProof.References;

/// <summary>How the value of one level of a reference label is written and ordered (docs/design/reference-coordinates.md).</summary>
public enum ReferenceLevelKind
{
    /// <summary>A decimal number of ASCII digits without a leading zero, ordered by value: a page, chapter, verse or line.</summary>
    Number = 1,

    /// <summary>One of the level's listed values, ordered as listed: Stephanus sections a–e, Bekker columns a/b, Bible books.</summary>
    Enumeration = 2,

    /// <summary>Free text such as a printed page label (xii, 47a): equal values match, different values have no order.</summary>
    Text = 3
}

/// <summary>
/// One level of a scheme's labels. The prefix is the literal text written before the value (the A of A51, the colon before a verse);
/// an enumeration lists its values in their order. Two levels are equal when every field and the values, in order, are equal.
/// </summary>
public sealed record ReferenceLevel( string Name, ReferenceLevelKind Kind, string Prefix = "" )
{
    public ImmutableArray<string> Values { get; init; } = [];

    public bool Equals( ReferenceLevel? other ) => other is not null && Name == other.Name && Kind == other.Kind && Prefix == other.Prefix &&
        ContentEquality.Same( Values, other.Values );

    public override int GetHashCode() => HashCode.Combine( Name, Kind, Prefix, ContentEquality.Hash( Values ) );

    internal long HistoryBytes => CitationLibrary.TextBytes( Name, Prefix ) + Values.Sum( value => CitationLibrary.TextBytes( value ) );

    /// <summary>A named level with an NFC prefix; an enumeration lists distinct values and only an enumeration lists values.</summary>
    internal bool IsValid => ReferenceScheme.IsName( Name ) && Enum.IsDefined( Kind ) && ReferenceScheme.IsCanonical( Prefix ) &&
        Prefix.Length <= ReferenceScheme.MaximumTextLength && !Values.IsDefault && ( Kind == ReferenceLevelKind.Enumeration
            ? !Values.IsEmpty && Values.All( ReferenceScheme.IsName ) && Values.Distinct( StringComparer.Ordinal ).Count() == Values.Length
            : Values.IsEmpty );

    internal bool Accepts( string value ) => ReferenceScheme.IsCanonical( value ) && Kind switch
    {
        ReferenceLevelKind.Number => IsNumber( value ),
        ReferenceLevelKind.Enumeration => Values.Contains( value ),
        _ => ReferenceScheme.IsName( value ) && !value.Contains( ReferenceScheme.RangeDash )
    };

    /// <summary>The order of two accepted values of this level, or null for different text values, which have no order.</summary>
    internal int? Compare( string left, string right ) => Kind switch
    {
        _ when left == right => 0,
        ReferenceLevelKind.Number => left.Length != right.Length ? left.Length.CompareTo( right.Length ) : string.CompareOrdinal( left, right ),
        ReferenceLevelKind.Enumeration => Values.IndexOf( left ).CompareTo( Values.IndexOf( right ) ),
        _ => null
    };

    /// <summary>The length of this level's value at the start of <paramref name="text"/>, or zero when none is written there.</summary>
    internal int ValueLength( ReadOnlySpan<char> text, string? nextPrefix )
    {
        switch ( Kind )
        {
            case ReferenceLevelKind.Number:
                var digits = text.IndexOfAnyExceptInRange( '0', '9' );
                return digits < 0 ? text.Length : digits;
            case ReferenceLevelKind.Enumeration:
                var longest = 0;
                foreach ( var value in Values )
                {
                    if ( value.Length > longest && text.StartsWith( value, StringComparison.Ordinal ) )
                    {
                        longest = value.Length;
                    }
                }
                return longest;
            case ReferenceLevelKind.Text:
            default:
                var end = string.IsNullOrEmpty( nextPrefix ) ? - 1 : text.IndexOf( nextPrefix, StringComparison.Ordinal );
                return end < 0 ? text.Length : end;
        }
    }

    private static bool IsNumber( string value ) => value.Length is > 0 and <= ReferenceScheme.MaximumNumberDigits && value[ 0 ] != '0' &&
        !value.AsSpan().ContainsAnyExceptInRange( '0', '9' );
}

/// <summary>
/// A versioned, named system of structured labels for one work, such as Kant's A pagination, Stephanus pages or Bible verses. A scheme
/// of a source edition (Kant's A and B editions, a printed edition's page labels) names that source; a scheme without one is canonical
/// for every edition of the work. Revision counts changes of the definition under the same ID. Labels are written as each level's prefix
/// and value in order, and a label may stop after any level (514 is a page, 514a one of its sections). Two schemes are equal when every
/// field and the levels, in order, are equal.
/// </summary>
public sealed record ReferenceScheme( string Id, int Revision, string Name, string Work, ImmutableArray<ReferenceLevel> Levels, string? Source = null )
{
    /// <summary>The deepest label a scheme can define; the motivating systems need three (book, chapter, verse).</summary>
    public const int MaximumLevels = 8;

    /// <summary>Bounds a numeric value so that it compares by length and stays a plain decimal number.</summary>
    internal const int MaximumNumberDigits = 18;

    /// <summary>Bounds an identifier, name, prefix and label value, which are short labels, not text passages.</summary>
    internal const int MaximumTextLength = 512;

    /// <summary>Separates the bounds of a range; a label of free text cannot contain it.</summary>
    internal const char RangeDash = '–';

    /// <summary>The separators a range is read with: the en dash it is written with, then a hyphen.</summary>
    private static readonly char[] RangeSeparators = [ RangeDash, '-' ];

    public bool Equals( ReferenceScheme? other ) => other is not null && Id == other.Id && Revision == other.Revision && Name == other.Name &&
        Work == other.Work && Source == other.Source && ContentEquality.Same( Levels, other.Levels );

    public override int GetHashCode() => HashCode.Combine( Id, Revision, Name, Work, Source, ContentEquality.Hash( Levels ) );

    internal long HistoryBytes => sizeof( int ) + CitationLibrary.TextBytes( Id, Name, Work, Source ) + Levels.Sum( level => level.HistoryBytes );

    /// <summary>
    /// The levels can be read back from any label they write: there are one to eight with unique names, each is valid, a number is
    /// not directly followed by another number, and free text is followed by a prefix it ends at.
    /// </summary>
    internal bool IsValid => IsIdentifier( Id ) && IsIdentifier( Work ) && ( Source is null || IsIdentifier( Source ) ) && Revision >= 1 && IsName( Name ) &&
        ( Levels.IsDefault ? 0 : Levels.Length ) is > 0 and <= MaximumLevels && Levels.All( level => level is { IsValid: true } ) &&
        Levels.Select( level => level.Name ).Distinct( StringComparer.Ordinal ).Count() == Levels.Length &&
        Levels.Zip( Levels.Skip( 1 ) ).All( pair => pair.Second.Prefix.Length > 0 ||
            pair.First.Kind != ReferenceLevelKind.Text && !( pair.First.Kind == ReferenceLevelKind.Number && pair.Second.Kind == ReferenceLevelKind.Number ) );

    /// <summary>Whether the label has between one and all of the levels and each value is one its level accepts.</summary>
    public bool Accepts( ReferenceLabel label ) => label is { Values.IsDefaultOrEmpty: false } && label.Values.Length <= Levels.Length &&
        Enumerable.Range( 0, label.Values.Length ).All( index => label.Values[ index ] is { } value && Levels[ index ].Accepts( value ) );

    /// <summary>
    /// Whether the locator names this scheme and its bounds are accepted labels; a range's end has its start's depth, differs from it
    /// and does not precede it when the two can be ordered.
    /// </summary>
    public bool Accepts( ReferenceLocator locator ) => locator.Scheme == Id && Accepts( locator.Start ) &&
        ( locator.End is not { } end || Accepts( end ) && end.Values.Length == locator.Start.Values.Length && Compare( locator.Start, end ) is null or < 0 );

    /// <summary>
    /// The order of two labels of this scheme: level by level, a label that stops earlier before the labels it contains. Null when a
    /// level of free text differs, since printed page labels have no order of their own.
    /// </summary>
    public int? Compare( ReferenceLabel left, ReferenceLabel right )
    {
        var shared = Math.Min( left.Values.Length, right.Values.Length );
        for ( var index = 0; index < shared; index ++ )
        {
            if ( Levels[ index ].Compare( left.Values[ index ], right.Values[ index ] ) is not 0 and var order )
                return order;
        }

        return left.Values.Length.CompareTo( right.Values.Length );
    }

    /// <summary>Writes the label as each level's prefix and value: A51, 514a, 1094a1, John 1:14.</summary>
    public string Format( ReferenceLabel label ) => Write( label, 0, true );

    /// <summary>
    /// Writes a locator; a range's end leaves out the levels it shares with its start when it reads back the same (A51–53, 514a–c,
    /// John 1:14–18, 1094a1–b3).
    /// </summary>
    public string Format( ReferenceLocator locator )
    {
        if ( locator.End is not { } end )
            return Format( locator.Start );

        var shared = 0;
        while ( shared < end.Values.Length - 1 && end.Values[ shared ] == locator.Start.Values[ shared ] )
        {
            shared ++;
        }

        var start = Format( locator.Start );
        var abbreviated = start + RangeDash + Write( end, shared, false );
        return ParseLocator( abbreviated ) == locator ? abbreviated : start + RangeDash + Format( end );
    }

    /// <summary>Reads a label written as <see cref="Format(ReferenceLabel)"/> writes it, after NFC normalization; null when it is not one.</summary>
    public ReferenceLabel? Parse( string text )
    {
        ArgumentNullException.ThrowIfNull( text );
        return Read( text.Normalize( NormalizationForm.FormC ), 0, [], true );
    }

    /// <summary>
    /// Reads a label or a range of two labels separated by an en dash or a hyphen. A range's end may leave out the levels it shares with
    /// its start, without the prefix of its first written level (A51–53); the deepest such reading comes first, then the full label.
    /// </summary>
    public ReferenceLocator? ParseLocator( string text )
    {
        ArgumentNullException.ThrowIfNull( text );
        text = text.Normalize( NormalizationForm.FormC );
        if ( Parse( text ) is { } single )
            return new( Id, single );

        foreach ( var dash in RangeSeparators )
        {
            for ( var at = text.IndexOf( dash ); at > 0; at = text.IndexOf( dash, at + 1 ) )
            {
                if ( Parse( text[ .. at ] ) is not { } start )
                    continue;
                if ( RangeEnd( start, text[ ( at + 1 ) .. ] ) is { } range )
                    return range;
            }
        }

        return null;
    }

    internal static bool IsIdentifier( string? text ) => IsName( text ) && !text!.Any( char.IsWhiteSpace );

    internal static bool IsName( string? text ) => !string.IsNullOrWhiteSpace( text ) && text.Trim() == text && text.Length <= MaximumTextLength && IsCanonical( text );

    internal static bool IsCanonical( string? text ) => text is not null && text.IsNormalized( NormalizationForm.FormC );

    private ReferenceLocator? RangeEnd( ReferenceLabel start, string text )
    {
        for ( var level = start.Values.Length - 1; level >= 0; level -- )
        {
            var locator = new ReferenceLocator( Id, start, Read( text, level, start.Values[ .. level ], false ) );
            if ( locator.End is { } end && end.Values.Length == start.Values.Length && Accepts( locator ) )
                return locator;
        }

        var full = new ReferenceLocator( Id, start, Parse( text ) );
        return full.End is not null && Accepts( full ) ? full : null;
    }

    private string Write( ReferenceLabel label, int first, bool firstPrefix )
    {
        var text = new StringBuilder();
        for ( var index = first; index < label.Values.Length; index ++ )
        {
            text.Append( index == first && !firstPrefix ? "" : Levels[ index ].Prefix ).Append( label.Values[ index ] );
        }

        return text.ToString();
    }

    private ReferenceLabel? Read( string text, int first, ImmutableArray<string> inherited, bool firstPrefix )
    {
        var values = inherited.ToBuilder();
        var rest = text.AsSpan();
        for ( var index = first; index < Levels.Length && ( index == first || !rest.IsEmpty ); index ++ )
        {
            var level = Levels[ index ];
            var prefix = index == first && !firstPrefix ? "" : level.Prefix;
            if ( !rest.StartsWith( prefix, StringComparison.Ordinal ) )
                return null;

            rest = rest[ prefix.Length .. ];
            var length = level.ValueLength( rest, index + 1 < Levels.Length ? Levels[ index + 1 ].Prefix : null );
            var value = rest[ .. length ].ToString();
            if ( !level.Accepts( value ) )
                return null;

            values.Add( value );
            rest = rest[ length .. ];
        }

        return rest.IsEmpty ? new ReferenceLabel( values.ToImmutable() ) : null;
    }
}
