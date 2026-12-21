using Vipl.BookProof.Automation.Localization;

namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private AutomationPanel PlanPanel => field ??= new( new AutomationPanelHost( this ), _names, Events );

    private AutomationSession? Automation => SessionParticipants?.Find<AutomationSession>();

    internal AutomationPlan AutomationPlan => PlanPanel.AutomationPlan;

    internal AutomationPreview? ShownAutomationPreview => PlanPanel.ShownAutomationPreview;

    private sealed class AutomationPanelHost( StudioWindow window ) : IAutomationPanelHost
    {
        public AutomationSession? Current => window.Automation;

        public EditingSession Editing => window.Session;

        public bool IsClosed => window._closed;

        public Button Command( string id, string label, string icon ) => window.Cmd( id, label, icon );

        public void UpdateCommands() => window.UpdateAutomationCommands();

        public bool CommandRefused( string id ) => window.CommandRefused( id );

        public string? RevisionUnavailable() => window.RevisionUnavailable();

        public void Report( string message ) => window.GlobalStatus.Text = message;

        public PreparationReviews Reviews => window.Reviews;

        public Task<string?> PickPlanAsync() => window.PickLiveAsync( AutomationText.AutomationImport, [ FilePatterns.AutomationPlanPattern ] );

        public Task<ImmutableArray<byte>> ReadPlanAsync( string path, CancellationToken cancellation ) => window.Storage.ReadResourceAsync( path, cancellation );

        public Task<string?> SavePlanPathAsync() => window.SaveLivePathAsync( FilePatterns.AutomationPlanFileName, FilePatterns.AutomationPlanPattern );

        public Task WritePlanAsync( AutomationPlan plan, string path ) => window.Storage.WriteAutomationPlanAsync( plan, path, window.ProtectedFileInputs() );

        public Task RefreshEditorsAsync() => window.RefreshAfterDraftEditAsync();
    }

    private void ResetAutomationPanel()
    {
        if ( _actionsAttached )
        {
            PlanPanel.Reset();
        }
    }

    private void RefreshAutomation()
    {
        if ( PanelVisible( PanelToggles.AutomationPane ) )
        {
            PlanPanel.Refresh();
        }
        else
        {
            UpdateAutomationCommands();
        }
    }

    private void UpdateAutomationCommands() => UpdateCommandAvailability( _automationCommands );

    private ImmutableArray<string> _automationCommands = [];

    private void RegisterAutomationCommands()
    {
        SessionViews.Add( ResetAutomationPanel );
        ContentRefreshing += RefreshAutomation;
        AutomationCommands commands = new( () => Automation, RevisionUnavailable, () => Automation?.ChosenStages( PlanPanel.SelectedResultRows ).Length > 0, UiText.Lookup );
        _automationCommands = commands.Register( _commandRouter, PlanPanel.DryRunAsync, () => _sourceEdits.RunAsync( PlanPanel.ApplyAsync ), PlanPanel.ImportPlanAsync, PlanPanel.ExportPlanAsync );
    }
}
