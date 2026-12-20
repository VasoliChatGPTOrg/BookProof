namespace Vipl.BookProof.References;

/// <summary>How much a coordinate's label is known (#607): read from a source, derived from other labels, or confirmed by a person.</summary>
public enum ReferenceCertainty
{
    /// <summary>Read from the scan's text layer or OCR and not yet confirmed; the reading may be a misread.</summary>
    Observed = 1,

    /// <summary>Derived from neighbouring observed labels without being read itself, such as a page between two consecutive pages.</summary>
    Inferred = 2,

    /// <summary>Confirmed or corrected by a person against the source.</summary>
    Verified = 3
}

/// <summary>Whether a coordinate's evidence belongs to the scan loaded now.</summary>
public enum ReferenceEvidenceScan
{
    /// <summary>The coordinate names no scan.</summary>
    None,

    /// <summary>The evidence was read from the loaded scan's exact bytes.</summary>
    Current,

    /// <summary>The evidence was read from another scan, which a replaced or removed scan leaves behind; it is kept, not reinterpreted.</summary>
    OtherScan
}

/// <summary>
/// Where a coordinate's label comes from (#607, docs/design/reference-coordinates.md). Source is the edition the evidence was read in,
/// which need not be the scheme's own source (A markers in the margin of a modern edition). Scan is the SHA-256 of the scan bytes and
/// PdfPage its physical page from one; PrintedPage is the page label printed on that page as it was read, which is kept apart from the
/// physical page and may be missing. Evidence is the exact text read for the label (an OCR marker such as A5l), retained after a
/// correction. Missing values stay missing: nothing here is guessed.
/// </summary>
public sealed record ReferenceProvenance( ReferenceCertainty Certainty )
{
    private const int Sha256HexLength = 64;

    public string? Source { get; init; }
    public string? Scan { get; init; }
    public int? PdfPage { get; init; }
    public string? PrintedPage { get; init; }
    public string? Evidence { get; init; }

    /// <summary>Whether the label differs from the exact text read for it, as after an OCR misread or a correction.</summary>
    public bool Misread( ReferenceScheme scheme, ReferenceLabel label ) => Evidence is not null && WithoutSpaces( Evidence ) != WithoutSpaces( scheme.Format( label ) );

    /// <summary>Whether the evidence belongs to the scan with this identity (uppercase or lowercase SHA-256 hexadecimal).</summary>
    public ReferenceEvidenceScan ScanOf( string? identity ) => Scan is null ? ReferenceEvidenceScan.None :
        string.Equals( Scan, identity, StringComparison.OrdinalIgnoreCase ) ? ReferenceEvidenceScan.Current : ReferenceEvidenceScan.OtherScan;

    /// <summary>
    /// A known certainty; an existing source; a SHA-256 scan; a physical page only with its scan; printed page and evidence as nonblank
    /// text of bounded length; and no evidence for an inferred label, which was not read.
    /// </summary>
    internal bool IsValid( Func<string, bool> knownSource ) => Enum.IsDefined( Certainty ) && ( Source is null || knownSource( Source ) ) &&
        ( Scan is null || Scan.Length == Sha256HexLength && Scan.All( Uri.IsHexDigit ) ) && ( PdfPage is null || Scan is not null && PdfPage >= 1 ) &&
        IsText( PrintedPage ) && IsText( Evidence ) && !( Certainty == ReferenceCertainty.Inferred && Evidence is not null );

    internal long HistoryBytes => sizeof( int ) * 2 + CitationLibrary.TextBytes( Source, Scan, PrintedPage, Evidence );

    private static string WithoutSpaces( string text ) => string.Concat( text.Where( character => !char.IsWhiteSpace( character ) ) );

    private static bool IsText( string? text ) => text is null || !string.IsNullOrWhiteSpace( text ) && text.Length <= ReferenceScheme.MaximumTextLength;
}
