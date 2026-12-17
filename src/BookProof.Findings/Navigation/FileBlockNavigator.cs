namespace Vipl.BookProof.Findings.Navigation;

/// <summary>The open document and the two ways to reveal a problem that prevents a file write.</summary>
public interface IFileBlockHost : IProblemNavigationHost
{
    ValidationCheck Validation { get; }

    Task FocusProblemsAsync();

    Task<string?> OpenDraftAsync( SourceBuffer buffer, string source, SourceDiagnostic diagnostic );

    void SelectProblem( InspectionRow problem );

    Task<string?> OpenProblemAsync( InspectionRow problem );
}

/// <summary>A draft error takes precedence over committed validation. Never follow an error into a replacement project.</summary>
public sealed class FileBlockNavigator( IFileBlockHost host )
{
    private readonly SuppressionScope _opening = new();

    public async Task ShowAsync( string reason, bool navigate )
    {
        host.Report( reason );
        if ( !navigate || host.AvailableSession is not { } session )
            return;
        try
        {
            if ( await OpenAsync( reason ) is { } detail && ReferenceEquals( session, host.AvailableSession ) )
            {
                host.Report( detail );
            }
        }
        catch ( Exception error )
        {
            if ( ReferenceEquals( session, host.AvailableSession ) )
            {
                host.Failed( error, ControlsText.Validation );
            }
        }
    }

    public async Task<string?> OpenAsync( string reason )
    {
        if ( _opening.Suppressed || host.AvailableSession is not { } session )
            return null;
        using var opening = _opening.Enter();
        var invalid = session.Buffers.FirstOrDefault( buffer => buffer is { Modified: true, Diagnostic: not null } );
        var revision = invalid?.Revision;
        var check = host.Validation;
        await host.FocusProblemsAsync();
        if ( !Current() )
            return null;
        if ( invalid is not null )
        {
            if ( !SameDraft() || invalid.Diagnostic is not { } diagnostic )
                return FindingsText.TheDraftChangedWhileOpeningItsErrorRetrySave;
            var detail = await host.OpenDraftAsync( invalid, invalid.Draft, diagnostic );
            if ( !Current() )
                return null;
            return SameDraft() && invalid.Diagnostic == diagnostic
                ? ControlsText.Format( FindingsText.NoFilesWereWrittenAllDraftsRemainPending, reason, detail )
                : FindingsText.TheDraftChangedWhileOpeningItsErrorRetrySave;
        }
        if ( !ReferenceEquals( check, host.Validation ) )
            return null;
        // Opening the panel reports itself. A refusal with no error to select, such as a failed validation run, stays the status.
        if ( check.FirstError is not { } problem )
            return reason;
        host.SelectProblem( problem );
        if ( !Current() || !ReferenceEquals( check, host.Validation ) )
            return null;
        if ( problem.Source is null )
            return ControlsText.Format( FindingsText.ReviewTheSelectedBookWideValidationProblemNoFiles, reason );
        var status = await host.OpenProblemAsync( problem );
        return Current() && ReferenceEquals( check, host.Validation ) ? ControlsText.Format( FindingsText.NoFilesWereWritten, reason, status ) : null;

        bool Current() => ReferenceEquals( session, host.AvailableSession );

        bool SameDraft() => invalid is { Modified: true } && revision == invalid.Revision && ReferenceEquals( session.FindBuffer( invalid.Side, invalid.Path ), invalid );
    }
}
