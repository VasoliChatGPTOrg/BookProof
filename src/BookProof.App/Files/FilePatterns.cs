using Vipl.BookProof.Ribbon;

namespace Vipl.BookProof.App.Files;

/// <summary>Storage picker patterns and default names composed from the owners of each file format.</summary>
internal static class FilePatterns
{
    private const string DefaultPrintName = "BookProof-print";
    internal const string AutocorrectListPattern = "*.tsv";
    private const string ReviewedBookSuffix = ".reviewed";
    private const string EditedBookSuffix = ".edited";
    private const string DefaultProjectName = "book";
    private const string CompatibilitySuffix = "-compatibility-copy";
    private const string ReportName = "BookProof-validation";

    internal static string Xhtml { get; } = Pattern( EpubFormat.XhtmlExtension );
    internal static string Epub { get; } = Pattern( EpubFormat.Extension );

    internal static string Pdf { get; } = Pattern( PrintOutputFiles.PdfExtension );

    internal static string ProofingDictionaryPattern { get; } = Pattern( ProofingDictionaryFile.FileExtension );

    internal static string Project { get; } = Pattern( ReviewProject.FileExtension );

    internal static string Report( string extension ) => Pattern( extension );

    internal static string StyleLibraryPattern { get; } = Pattern( StyleLibrary.FileExtension );

    internal const string StyleLibraryFileName = "BookProof-styles" + StyleLibrary.FileExtension;

    internal static string BookDesignPattern { get; } = Pattern( BookDesignFile.FileExtension );

    internal static string WorkspacePattern { get; } = Pattern( CustomWorkspaceFile.FileExtension );

    /// <summary>A file name for something exported under a name: the name's letters and digits, or <paramref name="fallback"/> when none remain.</summary>
    private static string NamedFile( string name, string fallback, string extension ) =>
        ( string.Concat( name.Where( character => char.IsLetterOrDigit( character ) || character is '-' or '_' ) ) is { Length: > 0 } stem ? stem : fallback ) + extension;

    internal static string PrintProfilePattern { get; } = Pattern( PrintProfileFile.FileExtension );

    internal static string PackagePattern { get; } = Pattern( EpubFormat.PackageExtension );

    internal static string AutomationPlanPattern { get; } = Pattern( AutomationPlanFile.FileExtension );

    internal const string AutomationPlanFileName = "BookProof-automation" + AutomationPlanFile.FileExtension;

    internal static string AutomationReportPattern { get; } = Pattern( AutomationRunReports.FileExtension );

    internal const string AutomationReportFileName = "BookProof-automation-report" + AutomationRunReports.FileExtension;

    internal static string TransformRulesPattern { get; } = Pattern( TransformRuleFile.FileExtension );

    internal const string TransformRulesFileName = "BookProof-rules" + TransformRuleFile.FileExtension;

    internal static string PrintProfileFileName( string name ) => NamedFile( name, "BookProof-print-profile", PrintProfileFile.FileExtension );

    /// <summary>The PDF of a book's print, named after the book.</summary>
    internal static string PrintPdfFileName( string? bookName ) =>
        ( Path.GetFileNameWithoutExtension( bookName ) is { Length: > 0 } stem ? stem : DefaultPrintName ) + PrintOutputFiles.PdfExtension;

    internal static string PrintReportPattern { get; } = Pattern( PrintOutputFiles.ReportExtension );

    internal const string PrintReportFileName = "BookProof-print-report" + PrintOutputFiles.ReportExtension;

    internal static string PrintDiagnosticsPattern { get; } = Pattern( PrintDiagnostics.Extension );

    internal const string PrintDiagnosticsFileName = "BookProof-print-diagnostics" + PrintDiagnostics.Extension;

    internal static string WorkspaceFileName( string name ) => NamedFile( name, "BookProof-workspace", CustomWorkspaceFile.FileExtension );

    internal static string BookDesignFileName( string name ) => NamedFile( name, "BookProof-design", BookDesignFile.FileExtension );

    internal static string ReviewReportPattern { get; } = Pattern( ComparisonReviewReports.FileExtension );

    internal const string ReviewReportFileName = "BookProof-comparison-review" + ComparisonReviewReports.FileExtension;

    /// <summary>What either side of a comparison is read from (#736).</summary>
    internal static string[] BookOrText { get; } = [ Epub, Pattern( EpubFormat.HtmlExtension ), Pattern( EpubFormat.XhtmlExtension ), Pattern( EpubFormat.TextExtension ) ];

    internal static string ProjectFileName( ReviewProject project ) =>
        Path.GetFileNameWithoutExtension( project.After?.Name ?? project.Before?.Name ?? DefaultProjectName )
        + ( project.RequiresCompatibilityCopy ? CompatibilitySuffix : string.Empty ) + ReviewProject.FileExtension;

    internal static string ReportFileName( string extension ) => ReportName + extension;

    internal static string ExportBookFileName( string bookName, WorkMode mode ) =>
        Path.GetFileNameWithoutExtension( bookName ) + ( mode == WorkMode.Edit ? EditedBookSuffix : ReviewedBookSuffix ) + EpubFormat.Extension;

    private static string Pattern( string extension ) => "*" + extension;

    /// <summary>The extension, with its dot, that a picker pattern such as <c>*.epub</c> requires.</summary>
    internal static string Extension( string pattern ) => pattern.StartsWith( "*.", StringComparison.Ordinal ) ? pattern[ 1 .. ] : "";

    /// <summary>
    /// The save path a dialog returned, with the format's extension. Some platform dialogs return the typed name unchanged, and
    /// a suggested name such as <c>book.reviewed</c> already contains a dot, so any other ending gains the extension. When a
    /// file with the extended name already exists, the confirmed name is kept so that no unconfirmed file is replaced.
    /// </summary>
    internal static string WithExtension( string path, string pattern, Func<string, bool> exists )
    {
        var extension = Extension( pattern );
        if ( extension.Length == 0 || path.EndsWith( extension, StringComparison.OrdinalIgnoreCase ) )
            return path;
        var extended = path + extension;
        return exists( extended ) ? path : extended;
    }
}
