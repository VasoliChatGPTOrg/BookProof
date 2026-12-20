namespace Vipl.BookProof.References;

/// <summary>
/// The ordered values of a structured reference label, one per level of its scheme from the outermost: [ "514", "a" ] is Stephanus
/// 514a, [ "John", "1", "14" ] John 1:14. Values are NFC text without the levels' prefixes. Two labels are equal when their values, in
/// order, are equal.
/// </summary>
public sealed record ReferenceLabel( ImmutableArray<string> Values )
{
    public bool Equals( ReferenceLabel? other ) => other is not null && ContentEquality.Same( Values, other.Values );

    public override int GetHashCode() => ContentEquality.Hash( Values );

    /// <summary>Whether the other label is this one or one of its finer subdivisions: 514 contains 514a and 514a itself.</summary>
    public bool Contains( ReferenceLabel other ) => other.Values.Length >= Values.Length && other.Values[ .. Values.Length ].SequenceEqual( Values );

    internal long HistoryBytes => Values.IsDefault ? 0 : Values.Sum( value => CitationLibrary.TextBytes( value ) );
}

/// <summary>
/// A point or range in one scheme, independent of any document position: A51, 514a–c, John 1:14–18. A range's end has the depth of its
/// start (<see cref="ReferenceScheme.Accepts(ReferenceLocator)"/>).
/// </summary>
public sealed record ReferenceLocator( string Scheme, ReferenceLabel Start, ReferenceLabel? End = null )
{
    public bool IsRange => End is not null;
}
