namespace Vipl.BookProof.App.Tests;

/// <summary>Opens a scan from the bytes a check prepared, as choosing the file does.</summary>
internal static class ScanLoading
{
    public static Task LoadLivePdfAsync( this StudioWindow studio, byte[] pdf, string name, string? sourcePath = null ) =>
        studio.PdfPages.OpenAsync( [ .. pdf ], name, sourcePath );
}
