namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    // Session: kept, a command run that reads the comparison and the session when it starts.
    private readonly LatestOperation _changeTypesWork = new();

    private string? ChangeTypesUnavailable() => LiveComparison is null ? UiText.ChangeTypesUnavailable :
        !_analysis.IsComparisonCurrent( Session.Project ) ? UiText.ChangeTypesStale : null;

    private void RegisterChangeTypeCommands() => _commandRouter.Register( "change-types", ShowChangeTypesAsync, ChangeTypesUnavailable );

    private Task ShowChangeTypesAsync() => _changeTypesWork.RunAsync( async work =>
    {
        if ( ChangeTypesUnavailable() is { } reason )
        {
            GlobalStatus.Text = reason;
            return;
        }

        var session = Session;
        var version = session.ChangeVersion;
        var comparison = LiveComparison!;
        GlobalStatus.Text = UiText.AnalyzingChangeTypes;
        var report = await ComparisonClassifier.DescribeAsync( comparison, work.Token );
        if ( !Current() )
        {
            if ( work.IsCurrent && !_closed && ReferenceEquals( session, Session ) && GlobalStatus.Text == UiText.AnalyzingChangeTypes )
            {
                GlobalStatus.Text = UiText.ChangeTypesStale;
            }

            return;
        }
        GlobalStatus.Text = UiText.Format( UiText.ChangeTypesSummary, report.Observations.Length, ContentScopeLabel( report.Options.Scope ) );
        var source = await Dialogs.ComparisonDetailsAsync( this, report );
        if ( source is null || !Current() )
            return;
        await OpenAnalyzedSourceAsync( source, Current, UiText.ChangeTypesStale );
        return;
        bool Current() => work.IsCurrent && !_closed && ReferenceEquals( session, Session ) && session.ChangeVersion == version && ReferenceEquals( comparison, LiveComparison );
    } );
}
