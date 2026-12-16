using Vipl.BookProof.Automation.Localization;

namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private const string AutomationPane = "automation";

    private AutomationPanel PlanPanel => field ??= new( new AutomationPanelHost( this ), _names, Events );

    private AutomationSession? Automation => _sessionScope?.Find<AutomationSession>();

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

        public Task<AutomationStage?> ChooseStageRulesAsync( AutomationStageKind kind, AutomationStage? stage ) => window.ChooseStageRulesAsync( kind, stage );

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
        if ( PanelVisible( AutomationPane ) )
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
        ContentRefreshing += RefreshAutomation;
        AutomationCommands commands = new( () => Automation, RevisionUnavailable, () => Automation?.ChosenStages( PlanPanel.SelectedResultRows ).Length > 0, UiText.Lookup );
        _automationCommands = commands.Register( _commandRouter, PlanPanel.DryRunAsync, () => _sourceEdits.RunAsync( PlanPanel.ApplyAsync ), ImportAutomationPlanAsync, ExportAutomationPlanAsync );
    }

    private async Task<AutomationStage?> ChooseStageRulesAsync( AutomationStageKind kind, AutomationStage? stage )
    {
        var session = Session;
        ImmutableArray<string> documents = [ .. session.Project.After!.AllDocuments.Select( document => document.Path ) ];
        var name = stage?.Name ?? UiText.Format( ControlsText.NumberedName, AutomationPanel.AutomationKindTitle( kind ), AutomationPlan.Stages.Length + 1 );
        return kind switch
        {
            AutomationStageKind.Css => await Dialogs.CssRulesAsync( this, new( stage?.CssRules ?? CssTransformRuleSet.Empty, documents, session.PreviewCssTransformsAsync, true, RuleFiles,
                !session.Project.Profile.AllowInlineStyles ) ) is { } css
                ? AutomationStage.Of( name, css.Rules )
                : null,
            AutomationStageKind.Move => await Dialogs.MoveElementsAsync( this, new( session.PreviewHtmlMoveAsync, stage?.MoveRule, true ) ) is { } move
                ? AutomationStage.Of( name, move.Rule with
                {
                    Name = name
                } )
                : null,
            AutomationStageKind.Html => await Dialogs.HtmlRulesAsync( this, new( stage?.HtmlRules ?? HtmlTransformRuleSet.Empty, documents, session.PreviewHtmlTransformsAsync, true, RuleFiles ) ) is { } html
                ? AutomationStage.Of( name, html.Rules )
                : null,
            _ => await Dialogs.TransformRulesAsync( this, new( stage?.TextRules ?? TransformRuleSet.Empty, stage is null, documents, session.PreviewTextTransformsAsync, true, RuleFiles ) ) is { } text
                ? AutomationStage.Of( name, text.Rules )
                : null
        };
    }

    private async Task ImportAutomationPlanAsync()
    {
        if ( Automation is not { } automation )
            return;
        var result = await automation.ImportPlanAsync( () => PickLiveAsync( AutomationText.AutomationImport, [ FilePatterns.AutomationPlanPattern ] ), Storage.ReadResourceAsync );
        if ( result is null )
            return;
        if ( result.Refusal is { } refusal )
        {
            GlobalStatus.Text = UiText.Format( UiText.AutomationNotImported, result.FileName, refusal );
            return;
        }

        var plan = result.Plan;
        PlanPanel.ShowAutomationChange( plan, plan.Stages.IsEmpty ? - 1 : 0, UiText.Format( UiText.AutomationImported, plan.Stages.Length, result.FileName ) );
    }

    private async Task ExportAutomationPlanAsync()
    {
        if ( CommandRefused( AutomationCommands.Export ) || Automation is not { } automation )
            return;
        var result = await automation.ExportPlanAsync( () => SaveLivePathAsync( FilePatterns.AutomationPlanFileName, FilePatterns.AutomationPlanPattern ),
            ( plan, path ) => Storage.WriteAutomationPlanAsync( plan, path, ProtectedFileInputs() ) );
        if ( result is not null )
        {
            GlobalStatus.Text = result.Refusal ?? UiText.Format( UiText.AutomationExported, result.Plan.Stages.Length, result.FileName );
        }
    }
}
