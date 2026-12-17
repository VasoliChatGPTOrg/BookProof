namespace Vipl.BookProof.Projects;

/// <summary>Explicit normalized image coordinates, bound to the exact PDF bytes and physical page.</summary>
public sealed record PdfReferenceRegion( string SourceHash, int Page, double X, double Y, double Width, double Height )
{
    private const double DefaultOrigin = .1;
    private const double DefaultSize = .2;
    private const int Sha256HexLength = 64;

    /// <summary>A small rectangle near the top-left corner that the user then adjusts.</summary>
    public static PdfReferenceRegion Default( string sourceHash, int page ) => new( sourceHash, page, DefaultOrigin, DefaultOrigin, DefaultSize, DefaultSize );

    public bool IsValid( int pageCount ) => SourceHash is { Length: Sha256HexLength } && SourceHash.All( Uri.IsHexDigit ) && Page >= 1 && Page <= pageCount &&
        new[] { X, Y, Width, Height }.All( double.IsFinite ) && X >= 0 && Y >= 0 && Width > 0 && Height > 0 && X + Width <= 1 && Y + Height <= 1;
}
