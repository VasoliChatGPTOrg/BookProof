using Vipl.BookProof.Modules;

namespace Vipl.BookProof.Review;

/// <summary>Offers the evidence only while the selected comparison and its project version remain current.</summary>
public sealed class ChangeTypeAnalysis( Func<EditingSession> sessionForView,
    Func<Comparison?> comparisonForView,
    Func<bool> closed,
    Func<ComparisonDetails, Task<InspectionSource?>> review,
    Func<InspectionSource, Func<bool>, string, Task> open ) : IDisposable
{
    // Session: kept, a command run that reads the comparison when it starts.
    private readonly LatestOperation _work = new();

    public void Dispose() => _work.Dispose();

    public Task ShowAsync( TextBlock status ) => _work.RunAsync( async work =>
    {
        if ( comparisonForView() is not { } comparison )
            return;
        var session = sessionForView();
        var version = session.ChangeVersion;
        status.Text = ReviewText.AnalyzingChangeTypes;
        var report = await ComparisonClassifier.DescribeAsync( comparison, work.Token );
        if ( !Current() )
        {
            if ( work.IsCurrent && !closed() && ReferenceEquals( session, sessionForView() ) && status.Text == ReviewText.AnalyzingChangeTypes )
            {
                status.Text = ReviewText.ChangeTypesStale;
            }

            return;
        }
        status.Text = ControlsText.Format( ReviewText.ChangeTypesSummary, report.Observations.Length, ChangeTypeText.Scope( report.Options.Scope ) );
        var source = await review( report );
        if ( source is null || !Current() )
            return;
        await open( source, Current, ReviewText.ChangeTypesStale );
        return;
        bool Current() => work.IsCurrent && !closed() && ReferenceEquals( session, sessionForView() ) && session.ChangeVersion == version && ReferenceEquals( comparison, comparisonForView() );
    } );
}
