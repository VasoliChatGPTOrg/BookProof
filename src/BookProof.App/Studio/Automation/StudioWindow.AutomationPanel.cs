using Vipl.BookProof.Automation.Localization;

namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private AutomationPanel PlanPanel => field ??= new( new AutomationPanelHost( this ), _names, Events );

    private AutomationSession? Automation => SessionParticipants?.Find<AutomationSession>();

    internal AutomationPlan AutomationPlan => PlanPanel.AutomationPlan;

    internal AutomationPreview? ShownAutomationPreview => PlanPanel.ShownAutomationPreview;

    private sealed class AutomationPanelHost( StudioWindow window ) : FeatureHost( window ), IAutomationPanelHost
    {
        public AutomationSession? Current => Window.Automation;

        public EditingSession Editing => Window.Session;

        public void UpdateCommands() => Window.UpdateAutomationCommands();

        public string? RevisionUnavailable() => Window.RevisionUnavailable();

        public PreparationReviews Reviews => Window.Reviews;

        public Task<string?> PickPlanAsync() => Window.PickLiveAsync( AutomationText.AutomationImport, [ FilePatterns.AutomationPlanPattern ] );

        public Task<ImmutableArray<byte>> ReadPlanAsync( string path, CancellationToken cancellation ) => Window.Storage.ReadResourceAsync( path, cancellation );

        public Task<string?> SavePlanPathAsync() => Window.SaveLivePathAsync( FilePatterns.AutomationPlanFileName, FilePatterns.AutomationPlanPattern );

        public Task WritePlanAsync( AutomationPlan plan, string path ) => Window.Storage.WriteAutomationPlanAsync( plan, path, Window.ProtectedFileInputs() );

        public Task<string?> SaveReportPathAsync() => Window.SaveLivePathAsync( FilePatterns.AutomationReportFileName, FilePatterns.AutomationReportPattern );

        public Task WriteReportAsync( AutomationRunReport report, string path ) => Window.Storage.WriteAutomationReportAsync( report, path, Window.ProtectedFileInputs() );

        public Task RefreshEditorsAsync() => Window.RefreshAfterDraftEditAsync();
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

    private void UpdateAutomationCommands() =>
        UpdateCommandAvailability( AutomationCommands.Definitions.Concat( AutomationStageCommands.Definitions ).Select( command => command.Id ) );

    private void RegisterAutomationCommands()
    {
        SessionViews.Add( ResetAutomationPanel );
        ContentRefreshing += RefreshAutomation;
        AutomationCommands commands = new( () => Automation, RevisionUnavailable, () => Automation?.ChosenStages( PlanPanel.SelectedResultRows ).Length > 0, UiText.Lookup );
        commands.Register( _commandRouter, PlanPanel.DryRunAsync, () => _sourceEdits.RunAsync( PlanPanel.ApplyAsync ), PlanPanel.ImportPlanAsync, PlanPanel.ExportPlanAsync, PlanPanel.ExportReportAsync );
        AutomationStageCommands stages = new( () => Automation, () => PlanPanel.SelectedAutomationStage, RevisionUnavailable, UiText.Lookup );
        stages.Register( _commandRouter, PlanPanel.RunStageCommandAsync );
    }
}
