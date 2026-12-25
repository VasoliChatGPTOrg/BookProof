namespace Vipl.BookProof.Automation;

public sealed partial class AutomationPanel
{
    public async Task ImportPlanAsync()
    {
        if ( Automation is not { } automation )
            return;
        var result = await automation.ImportPlanAsync( host.PickPlanAsync, host.ReadPlanAsync );
        if ( result is null )
            return;
        if ( result.Refusal is { } refusal )
        {
            host.Report( ControlsText.Format( AutomationText.AutomationNotImported, result.FileName, refusal ) );
            return;
        }

        var plan = result.Plan;
        ShowAutomationChange( plan, plan.Stages.IsEmpty ? - 1 : 0, ControlsText.Format( AutomationText.AutomationImported, plan.Stages.Length, result.FileName ) );
    }

    public async Task ExportPlanAsync()
    {
        if ( host.CommandRefused( AutomationCommands.Export ) || Automation is not { } automation )
            return;
        var result = await automation.ExportPlanAsync( host.SavePlanPathAsync, host.WritePlanAsync );
        if ( result is not null )
        {
            host.Report( result.Refusal ?? ControlsText.Format( AutomationText.AutomationExported, result.Plan.Stages.Length, result.FileName ) );
        }
    }

    public async Task ExportReportAsync()
    {
        if ( host.CommandRefused( AutomationCommands.Report ) || Automation is not { } automation )
            return;
        var changes = automation.Preview?.Changes.Length ?? 0;
        var result = await automation.ExportReportAsync( host.SaveReportPathAsync, host.WriteReportAsync );
        if ( result is not null )
        {
            host.Report( result.Refusal ?? ControlsText.Format( AutomationText.AutomationReportExported, changes, result.FileName ) );
        }
    }
}
