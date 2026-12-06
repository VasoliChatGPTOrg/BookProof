namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private void RegisterSourceComparisonCommands() => _commandRouter.Register( "source-diff", CompareSourcesAsync, SourceComparisonUnavailable );

    private string? SourceComparisonUnavailable() => Session.Project.Before is null || Session.Project.After is null ? UiText.OpenAnOriginalAndARevisionToCompareTheirSources : null;

    /// <summary>Compares the committed XHTML and CSS sources of the Original and the revision off the UI thread and shows the changed files.</summary>
    private async Task CompareSourcesAsync()
    {
        if ( SourceComparisonUnavailable() is { } reason )
        {
            GlobalStatus.Text = reason;
            return;
        }

        var ( before, after ) = ( Session.Project.Before, Session.Project.After );
        var files = await Task.Run( () => SourceComparison.Compare( before, after ) ).ConfigureAwait(false);
        if ( files.IsEmpty )
        {
            GlobalStatus.Text = UiText.TheSourcesAreIdentical;
            return;
        }

        GlobalStatus.Text = UiText.Format( UiText.SourceFilesDiffer, files.Length );
        await Dialogs.SourceComparisonAsync( this, files ).ConfigureAwait(false);
    }
}
