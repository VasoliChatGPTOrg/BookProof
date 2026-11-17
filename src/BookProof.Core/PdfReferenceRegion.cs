namespace BookProof.Core;

/// <summary>Explicit normalized image coordinates, bound to the exact PDF bytes and physical page.</summary>
public sealed record PdfReferenceRegion( string SourceHash, int Page, double X, double Y, double Width, double Height )
{
    public bool IsValid( int pageCount ) => SourceHash is { Length:64 } && SourceHash.All( Uri.IsHexDigit ) && Page >= 1 && Page <= pageCount &&
        new[]
        {
            X,
            Y,
            Width,
            Height
        }.All( double.IsFinite ) && X >= 0 && Y >= 0 && Width > 0 && Height > 0 && X + Width <= 1 && Y + Height <= 1;
}
