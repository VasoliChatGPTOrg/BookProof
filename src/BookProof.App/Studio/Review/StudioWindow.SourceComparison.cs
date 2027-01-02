using Vipl.BookProof.Shell;

namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private ChangeTypeAnalysis ChangeTypes => field ??= _owned.Add( new ChangeTypeAnalysis( () => Session, () => LiveComparison, () => _closed,
        report => Dialogs.ComparisonDetailsAsync( this, report ), OpenAnalyzedSourceAsync ) );

    private void RegisterComparisonTools()
    {
        ComparisonTools commands = new( new ComparisonToolsHost( this ), UiText.Lookup );
        commands.Register( _commandRouter );
    }

    private sealed class ComparisonToolsHost( StudioWindow window ) : FeatureHost( window ), IComparisonToolsHost
    {
        public ReviewSession? Decisions => Window.Decisions;

        public ReviewQueue Queue() => Window.ReviewActions.CurrentReviewQueue();

        public Task ShowSourcesAsync( ImmutableArray<SourceFileComparison> files ) => Window.Dialogs.SourceComparisonAsync( Window, files );

        public Task ShowTypesAsync() => Window.ChangeTypes.ShowAsync( Window.GlobalStatus );

        public Task<bool?> PreviewReportAsync( ReviewReportPreview preview ) => ShowAsync<bool?>( new ReviewReportDialog( preview ) );

        public Task<string?> PickReportAsync() => Window.SaveLivePathAsync( FilePatterns.ReviewReportFileName, FilePatterns.ReviewReportPattern );

        public Task WriteReportAsync( ComparisonReviewReport report, string path, string written ) => Window.Writes.WriteFileAsync( FileWrite.Report,
            async () =>
            {
                await Window.Storage.WriteReviewReportAsync( report, path, Window.ProtectedFileInputs() );
                Report( written );
            } );

        public Task<UniformComparison?> EditAsync( UniformComparison settings ) => ShowAsync<UniformComparison?>( new UniformComparisonDialog( settings ) );

        public Task ChangeViewAsync( Action<WorkspaceState> change )
        {
            CaptureReading();
            change( State );
            return RefreshAfterDraftEditAsync();
        }

        public void ResetUniformLayout() => Window.UniformLayout.Reset();
    }
}
