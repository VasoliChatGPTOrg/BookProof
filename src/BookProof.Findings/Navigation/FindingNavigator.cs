using Vipl.BookProof.Modules;
using Vipl.BookProof.ReviewEngine;

namespace Vipl.BookProof.Findings.Navigation;

public interface IProblemNavigationHost
{
    EditingSession? AvailableSession { get; }

    void Report( string message );

    void Failed( Exception exception, string title );
}

public interface IFindingNavigationHost : IProblemNavigationHost
{
    void ShowAudit();

    Task<AccessibilityAuditFinding?> ChooseAsync( FindingsSnapshot result );

    Task RevealAsync( DocumentLocation location, int length, Func<bool> current );

    Task OpenAsync( InspectionSource source, Func<bool> current, string changed );
}

/// <summary>Only the check that published a selected row can authorize following its source in the same session.</summary>
public sealed class FindingNavigator( FindingsRegistry registry, ReviewAnalysis analysis, IFindingNavigationHost host )
{
    public const string Audit = "accessibility-audit";

    public static ImmutableArray<( string Id, string TitleKey, string Icon )> AuditDefinitions { get; } =
        [ ( Audit, nameof( FindingsText.RibbonAccessibilityAudit ), "eye" ) ];

    /// <summary>The shared source-command slot can change the active revision while canceling its previous owner.</summary>
    public void RegisterAudit<T>( CommandRegistry<T> router, Func<Func<LatestOperation.Ticket, Task>, Task> run, Func<string?> unavailable )
        where T : ICommandDeclaration
    {
        router.Register( Audit, StartAsync, unavailable );
        return;

        Task StartAsync()
        {
            if ( host.AvailableSession is not { } session )
                return Task.CompletedTask;
            var revision = session.Project.After;
            return run( work =>
            {
                if ( !work.IsCurrent || !ReferenceEquals( host.AvailableSession, session ) )
                    return Task.CompletedTask;
                if ( router.Unavailable( Audit ) is { } reason )
                {
                    host.Report( reason );
                    return Task.CompletedTask;
                }
                if ( !ReferenceEquals( session.Project.After, revision ) )
                {
                    host.Report( FindingsText.AccessibilityFindingsStale );
                    return Task.CompletedTask;
                }
                return AuditAsync( () => work.IsCurrent, work.Token );
            } );
        }
    }

    public async Task AuditAsync( Func<bool> active, CancellationToken ct )
    {
        if ( host.AvailableSession is not { } session )
            return;
        var result = await registry.AuditAccessibilityAsync( session, Current, ct );
        if ( result is null )
            return;
        host.ShowAudit();
        if ( !Current() || !registry.IsCurrent( session, result ) )
            return;
        host.Report( ValidationStatusText.AuditSummary( result ) );
        if ( await host.ChooseAsync( result ) is not { } selected )
            return;
        if ( !Current() || !registry.IsCurrent( session, result ) || selected.Id.Run != result.Run.Number )
        {
            host.Report( FindingsText.AccessibilityFindingsStale );
            return;
        }
        await NavigateAsync( selected );
        return;

        bool Current() => active() && ReferenceEquals( host.AvailableSession, session );
    }

    public async Task NavigateAsync( AccessibilityAuditFinding finding )
    {
        var session = host.AvailableSession;
        if ( !Current() )
        {
            host.Report( FindingsText.AccessibilityFindingsStale );
            return;
        }
        try
        {
            await host.RevealAsync( new DocumentLocation( finding.Anchor.Side, finding.Audit.Path )
            {
                SourceOffset = finding.Audit.Offset
            }, finding.Audit.Length, Current );
        }
        catch ( Exception error )
        {
            host.Failed( error, FindingsText.RibbonAccessibilityAudit );
        }
        return;

        bool Current() => session is not null && ReferenceEquals( host.AvailableSession, session ) && registry.IsCurrent( session, finding );
    }

    public async Task NavigateAsync( InspectionRow row )
    {
        if ( host.AvailableSession is not { } session )
            return;
        try
        {
            if ( !Current() )
            {
                host.Report( FindingsText.ValidationProblemIsStaleRunValidationAndSelectThe );
                return;
            }
            if ( row.Source is not { } source )
            {
                host.Report( FindingsText.ThisIsABookWideFindingWithoutOneSource );
                return;
            }
            await host.OpenAsync( source, Current, FindingsText.ValidationSourceChangedRunValidationBeforeNavigatingThisFinding );
        }
        catch ( Exception error )
        {
            host.Failed( error, ControlsText.Validation );
        }
        return;

        bool Current() => ReferenceEquals( host.AvailableSession, session ) && analysis.IsFindingCurrent( session.Project, row ) &&
            registry.Current( session, FindingSource.Validation ) is { Failure: null } result &&
            result.Findings.OfType<ValidationFinding>().Any( finding => ReferenceEquals( finding.Row, row ) );
    }
}
