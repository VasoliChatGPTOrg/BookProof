namespace Vipl.BookProof.Automation;

/// <summary>The session, command router and editor services used by a plan panel in either host.</summary>
public interface IAutomationPanelHost
{
    AutomationSession? Current { get; }

    EditingSession Editing { get; }

    bool Closed { get; }

    Button Command( string id, string label, string? icon = null );

    void UpdateCommands();

    bool CommandRefused( string id );

    string? RevisionUnavailable();

    void Report( string message );

    PreparationReviews Reviews { get; }

    Task<string?> PickPlanAsync();

    Task<ImmutableArray<byte>> ReadPlanAsync( string path, CancellationToken cancellation );

    Task<string?> SavePlanPathAsync();

    Task WritePlanAsync( AutomationPlan plan, string path );

    Task<string?> SaveReportPathAsync();

    Task WriteReportAsync( AutomationRunReport report, string path );

    Task RefreshEditorsAsync();
}
