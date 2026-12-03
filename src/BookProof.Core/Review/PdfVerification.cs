namespace Vipl.BookProof.Core;

/// <summary>A user's explicit review statement; never inferred from opening, mapping or highlighting.</summary>
public sealed record PdfVerification( string Fingerprint,
    string SourceHash,
    int Page,
    int BeforeStart,
    int BeforeLength,
    int AfterStart,
    int AfterLength,
    string? BeforePath,
    string? AfterPath,
    string MappingSignature,
    PdfReferenceRegion? Region,
    DateTimeOffset RecordedAt,
    TextScope Scope = TextScope.MainText )
{
    public bool Matches( PdfVerification current ) => ( this with
    {
        RecordedAt = current.RecordedAt
    } ) == current;

    /// <summary>Whether this statement concerns the same change, by fingerprint or by its original-text location.</summary>
    internal bool SharesTarget( PdfVerification other ) => Fingerprint == other.Fingerprint
        || Scope == other.Scope && BeforeStart == other.BeforeStart && BeforeLength == other.BeforeLength && BeforePath == other.BeforePath;
}
