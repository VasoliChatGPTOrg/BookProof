namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private const string UniformTypographyCommand = ComparisonTools.Uniform;

    private UniformComparisonLayout UniformLayout => field ??= _owned.Add( new UniformComparisonLayout( Views, () => !_closed && ActiveUniformComparison is not null,
        () => _closed ? null : LiveComparison, _restoringLocations, _rendering, Positions.ReadDesignViewport, Linked.RestoreDesignViewport, UpdateLayout ) );

    private void QueueUniformComparisonWidth() => UniformLayout.QueueLayout();

    private void ResetUniformMatches() => UniformLayout.Reset();

    private UniformComparison? ActiveUniformComparison =>
        State is { Mode: WorkMode.Compare, UniformComparison.Enabled: true } && ComparisonContentUnavailable() is null
            ? State.UniformComparison : null;

    private double? UniformZoomFor( BookSide side, string path ) =>
        ActiveUniformComparison is { } uniform && State.ViewFor( side, path ).Editor != EditorView.Code && Session.BookFor( side )?.FindDocument( path ) is not null
            ? uniform.Zoom : null;

    private async Task<UniformComparison?> EditUniformComparisonAsync( UniformComparison original )
    {
        var settings = await DialogViewWindow.ShowAsync<UniformComparison?>( this, new UniformComparisonDialog( original ) );
        return _closed ? null : settings;
    }

    private async Task ChangeUniformComparisonAsync( UniformComparison settings )
    {
        if ( settings == State.UniformComparison )
            return;
        CaptureWorkspaceReading();
        State.UniformComparison = settings;
        if ( !settings.Enabled )
        {
            ResetUniformMatches();
        }
        await RefreshAfterDraftEditAsync();
    }
}
