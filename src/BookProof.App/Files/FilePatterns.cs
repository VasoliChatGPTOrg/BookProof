namespace BookProof.App.Files;

/// <summary>Storage picker patterns and default names composed from the owners of each file format.</summary>
internal static class FilePatterns
{
    internal const string PdfExtension = ".pdf";
    private const string ReviewedBookSuffix = ".reviewed";
    private const string ProjectName = "review";
    private const string CompatibilityProjectName = "review-compatibility-copy";
    private const string ReportName = "BookProof-validation";

    internal static string Epub { get; } = Pattern( EpubFormat.Extension );

    internal static string Pdf { get; } = Pattern( PdfExtension );

    internal static string Project { get; } = Pattern( ReviewProject.FileExtension );

    internal static string Report { get; } = Pattern( ValidationReportExport.FileExtension );

    internal static string[] OriginalBook { get; } = [ Epub, Pattern( EpubFormat.HtmlExtension ), Pattern( EpubFormat.XhtmlExtension ) ];

    internal static string ProjectFileName( bool compatibilityCopy ) => ( compatibilityCopy ? CompatibilityProjectName : ProjectName ) + ReviewProject.FileExtension;

    internal static string ReportFileName => ReportName + ValidationReportExport.FileExtension;

    internal static string ReviewedBookFileName( string bookName ) => Path.GetFileNameWithoutExtension( bookName ) + ReviewedBookSuffix + EpubFormat.Extension;

    private static string Pattern( string extension ) => "*" + extension;
}
