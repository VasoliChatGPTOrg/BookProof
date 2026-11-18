namespace BookProof.Core;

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
}
