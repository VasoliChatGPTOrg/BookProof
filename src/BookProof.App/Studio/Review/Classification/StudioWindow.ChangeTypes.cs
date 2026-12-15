using Vipl.BookProof.Review.Localization;

namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    // Session: kept, a command run that reads the comparison and the session when it starts.
    private readonly LatestOperation _changeTypesWork = new();

    private Task ShowChangeTypesAsync() => _changeTypesWork.RunAsync( async work =>
    {
        if ( LiveComparison is not { } comparison )
            return;
        var session = Session;
        var version = session.ChangeVersion;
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
        GlobalStatus.Text = UiText.Format( ReviewText.ChangeTypesSummary, report.Observations.Length, ContentScopeLabel( report.Options.Scope ) );
        var source = await Dialogs.ComparisonDetailsAsync( this, report );
        if ( source is null || !Current() )
            return;
        await OpenAnalyzedSourceAsync( source, Current, UiText.ChangeTypesStale );
        return;
        bool Current() => work.IsCurrent && !_closed && ReferenceEquals( session, Session ) && session.ChangeVersion == version && ReferenceEquals( comparison, LiveComparison );
    } );
}
