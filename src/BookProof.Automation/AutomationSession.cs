namespace Vipl.BookProof.Automation;

/// <summary>One view's automation plan, pending file choice and dry run. Only the plan travels with the project.</summary>
public sealed partial class AutomationSession : ISessionParticipant<EditingSession>
{
    private readonly LatestOperation _import = new();
    private readonly LatestOperation _run = new();
    private EditingSession? _session;
    private string? _saved;
    private PreviewPublication? _publication;

    private sealed record PreviewPublication( Book? Revision, AutomationPreview Result );

    public AutomationPlan Plan { get; private set; } = new( [] );

    public AutomationPreview? Preview => CurrentPreview?.Result;

    private PreviewPublication? CurrentPreview => HasCurrentPlan && _publication is { } publication && ReferenceEquals( publication.Revision, _session?.Project.After )
        ? publication : null;

    public bool Running => _run.IsRunning;

    void ISessionParticipant<EditingSession>.Activate( EditingSession session )
    {
        _session = session;
        ReadPlan();
    }

    void ISessionParticipant<EditingSession>.OnChanged()
    {
        ReadPlan();
        if ( _publication is not { } publication || ReferenceEquals( publication.Revision, _session?.Project.After ) )
            return;
        _publication = null;
        _apply.Cancel();
    }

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
        _publication = null;
        _apply.Cancel();
        _import.Cancel();
        _export.Cancel();
        _run.Cancel();
    }

    public Task ImportAsync( Func<LatestOperation.Ticket, Task> import ) => _import.RunAsync( import );

    // #760. Dismiss the reviewed result as well as an in-flight run. Never interrupt a commit.
    internal bool CanCancel => !_apply.IsRunning && ( Running || Preview is not null );

    public void Cancel()
    {
        if ( !CanCancel )
            return;
        _publication = null;
        _run.Cancel();
    }

    public async Task<AutomationPreview?> PreviewAsync( Action started, Action<AutomationProgress> report )
    {
        if ( _session is not { } session || !HasCurrentPlan || _apply.IsRunning )
            return null;
        var revision = session.Project.After;
        using var work = _run.Begin();
        if ( !work.IsCurrent )
            return null;
        _publication = null;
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
            if ( !work.IsCurrent || !HasCurrentPlan || !ReferenceEquals( revision, session.Project.After ) )
                return null;
            _publication = new( revision, preview );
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
        if ( ReferenceEquals( _publication?.Result, preview ) )
        {
            _publication = null;
        }
    }

    public void Dispose()
    {
        _session = null;
        _publication = null;
        _apply.Dispose();
        _import.Dispose();
        _export.Dispose();
        _run.Dispose();
    }
}
