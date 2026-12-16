namespace Vipl.BookProof.Automation;

/// <summary>The session, command router and editor services used by a plan panel in either host.</summary>
public interface IAutomationPanelHost
{
    AutomationSession? Current { get; }

    EditingSession Editing { get; }

    bool IsClosed { get; }

    Button Command( string id, string label, string icon );

    void UpdateCommands();

    bool CommandRefused( string id );

    string? RevisionUnavailable();

    void Report( string message );

    Task<AutomationStage?> ChooseStageRulesAsync( AutomationStageKind kind, AutomationStage? stage );

    Task RefreshEditorsAsync();
}
