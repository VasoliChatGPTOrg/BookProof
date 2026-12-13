using Vipl.BookProof.Core;
using Vipl.BookProof.Modules;

namespace Vipl.BookProof.Automation;

/// <summary>One view's automation plan, pending file choice and dry run. Only the plan travels with the project.</summary>
public sealed partial class AutomationSession : ISessionParticipant<EditingSession>
{
    private readonly LatestOperation _import = new();
    private readonly LatestOperation _run = new();
    private EditingSession? _session;
    private string? _saved;

    public AutomationPlan Plan { get; private set; } = new( [] );
    public AutomationPreview? Preview { get; private set; }

    public bool Running => _run.IsRunning;

    void ISessionParticipant<EditingSession>.Activate( EditingSession session )
    {
        _session = session;
        ReadPlan();
    }

    void ISessionParticipant<EditingSession>.OnChanged() => ReadPlan();

    // A peer can save a new plan before the corresponding notification reaches this dispatcher.
    private bool HasCurrentPlan => _session is not null && _saved == _session.Workspace.AutomationPlan;

    private void ReadPlan()
    {
        if ( _session is null || _session.Workspace.AutomationPlan == _saved )
            return;
        var text = _session.Workspace.AutomationPlan;
        Replace( text is null ? new( [] ) : AutomationPlanFile.Parse( text ), text );
    }

    public void Keep( AutomationPlan plan )
    {
        if ( _session is not { } session )
            return;
        var text = plan.Stages.IsEmpty ? null : AutomationPlanFile.Serialize( plan );
        var changed = text != session.Workspace.AutomationPlan;
        session.Workspace.AutomationPlan = text;
        Replace( plan, text );
        if ( changed )
        {
            session.Touch();
        }
    }

    private void Replace( AutomationPlan plan, string? text )
    {
        Plan = plan;
        _saved = text;
        Preview = null;
        _import.Cancel();
        _export.Cancel();
        _run.Cancel();
    }

    public Task ImportAsync( Func<LatestOperation.Ticket, Task> import ) => _import.RunAsync( import );

    public void Cancel() => _run.Cancel();

    public async Task<AutomationPreview?> PreviewAsync( Action started, Action<AutomationProgress> report )
    {
        if ( _session is not { } session )
            return null;
        using var work = _run.Begin();
        if ( !work.IsCurrent )
            return null;
        Preview = null;
        started();
        if ( !work.IsCurrent )
            return null;
        // Progress callbacks can reach the dispatcher after the ticket was released.
        var token = work.Token;
        var progress = new Progress<AutomationProgress>( step =>
        {
            if ( !token.IsCancellationRequested )
            {
                report( step );
            }
        } );
        try
        {
            var preview = await session.PreviewAutomationAsync( Plan, progress, token );
            if ( !work.IsCurrent )
                return null;
            Preview = preview;
            return preview;
        }
        catch ( OperationCanceledException ) when ( token.IsCancellationRequested )
        {
            return null;
        }
        catch ( BookOperationRefusedException ) when ( !work.IsCurrent )
        {
            return null;
        }
    }

    public void Applied( AutomationPreview preview )
    {
        if ( ReferenceEquals( Preview, preview ) )
        {
            Preview = null;
        }
    }

    public void Dispose()
    {
        _session = null;
        Preview = null;
        _import.Dispose();
        _export.Dispose();
        _run.Dispose();
    }
}
