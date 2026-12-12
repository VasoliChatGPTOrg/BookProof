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
            return await analysis.PrepareAsync( project, session.ChangeVersion, true, ct ) &&
                   registry.Publish( FindingsSnapshot.ForValidation( run, analysis.Validation ) );
        }
        finally
        {
            registry.Cancel( run );
        }
    }

    private static bool CanReuse( FindingsRegistry registry, ReviewAnalysis analysis, EditingSession session, FindingsSnapshot published ) =>
        registry.RunState( session, FindingSource.Validation ) == FindingsRunState.Completed &&
        ReferenceEquals( published.Check, analysis.Validation ) && registry.IsCurrent( session, published ) && analysis.IsContentCurrent( session.Project );
}
