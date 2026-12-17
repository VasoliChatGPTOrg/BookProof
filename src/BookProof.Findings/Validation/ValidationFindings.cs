using Vipl.BookProof.ReviewEngine;

namespace Vipl.BookProof.Findings;

/// <summary>Coordinates committed validation with the session's published findings and the existing comparison worker.</summary>
public static class ValidationFindings
{
    /// <summary>
    /// A comparison refresh keeps the table selection only for the exact check that supplied its rows.
    /// Once a run loses publication, neither its completion nor its cached rows can drive a later refresh.
    /// </summary>
    public static async Task<bool> PrepareValidationAsync( this FindingsRegistry registry, ReviewAnalysis analysis, EditingSession session,
        bool forceValidation, CancellationToken ct = default )
    {
        var project = session.Project;
        if ( !forceValidation && registry.Current( session, FindingSource.Validation ) is { } published &&
             CanReuse( registry, analysis, session, published ) )
        {
            return await analysis.PrepareAsync( project, session.ChangeVersion, false, ct ) && CanReuse( registry, analysis, session, published );
        }

        var run = registry.Begin( FindingSource.Validation, FindingsInput.Of( session ) );
        try
        {
            if ( !await analysis.PrepareAsync( project, session.ChangeVersion, true, ct ) )
                return false;

            var result = FindingsSnapshot.ForValidation( run, analysis.Validation );
            // Publication notifies listeners synchronously. A current failure still needs to reach the UI.
            return registry.Publish( result ) && !ct.IsCancellationRequested && CanDisplay( registry, analysis, session, result );
        }
        finally
        {
            registry.Cancel( run );
        }
    }

    private static bool CanReuse( FindingsRegistry registry, ReviewAnalysis analysis, EditingSession session, FindingsSnapshot published ) =>
        registry.RunState( session, FindingSource.Validation ) == FindingsRunState.Completed &&
        published.Failure is null && CanDisplay( registry, analysis, session, published );

    private static bool CanDisplay( FindingsRegistry registry, ReviewAnalysis analysis, EditingSession session, FindingsSnapshot result ) =>
        ReferenceEquals( registry.Current( session, FindingSource.Validation ), result ) &&
        ReferenceEquals( result.Check, analysis.Validation ) && result.Input.IsCurrent( FindingSource.Validation ) &&
        analysis.IsContentCurrent( session.Project );
}
