using Vipl.BookProof.Modules;

namespace Vipl.BookProof.Findings;

/// <summary>One palette command and two format choices share the report snapshot and file-write gate.</summary>
public sealed class ValidationReportCommands( Func<string?> unavailable )
{
    public const string Report = "report";
    public const string Html = "report-html";
    public const string Text = "report-text";

    public static ImmutableArray<( string Id, string TitleKey, string Icon )> Definitions { get; } = [
        ( Report, nameof( FindingsText.ExportValidationJSONReport ), "report" )
    ];

    public static IEnumerable<( string Id, string Title )> Formats()
    {
        yield return ( Report, FindingsText.ExportValidationJSONReport );
        yield return ( Html, FindingsText.ExportValidationHtmlReport );
        yield return ( Text, FindingsText.ExportValidationTextReport );
    }

    private static string Help( string? reason, string? failure ) => reason ?? ( failure is null
        ? FindingsText.ReportExportHelp : ControlsText.Format( FindingsText.ReportExportRetryHelp, failure ) );

    public static void Refresh( IReadOnlyDictionary<string, List<Control>> commands, string? reason, string? failure )
    {
        var help = Help( reason, failure );
        foreach ( var ( id, title ) in Formats() )
        {
            foreach ( var control in commands.GetValueOrDefault( id ) ?? [] )
            {
                control.IsEnabled = reason is null;
                control.Classes.Set( StudioClasses.FileError, failure is not null );
                Describe( control, title, help );
            }
        }
    }

    public void Register<T>( CommandRegistry<T> router, Func<string, Task> export ) where T : ICommandDeclaration
    {
        router.Register( Report, () => export( Report ), unavailable );
        router.Register( Html, () => export( Html ), unavailable );
        router.Register( Text, () => export( Text ), unavailable );
    }
}
