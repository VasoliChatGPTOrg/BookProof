using Vipl.BookProof.Formatting.Localization;
using Vipl.BookProof.Proofing.Localization;
using Vipl.BookProof.Shell;

namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private sealed class ProofingSettingsHost( StudioWindow window ) : FeatureHost( window ), IProofingSettingsHost
    {
        public ProofingResults Results => Window.ReviewIssues.Results;

        public PersonalProofingDictionary Personal => Window._runtime.PersonalDictionary;

        public string ContextChanged => ControlsText.TypographyContextChanged;

        public ProofingProject? CaptureProject() => Window.ActiveProofing?.CaptureProject();

        public ( string Path, string Text )[] ReadRevision( Book book, string? path = null ) => Window.Selections.ReadRevision( book, path );

        public Task WithSelectionAsync( string command, ProofingSelectionAction action ) => Window.ContentEdits.RunDialogAsync( command,
            ( context, work ) =>
        {
            var ( source, range ) = ( context.Selection.Source, context.Selection.Range );
            var language = source.Book.Metadata.FirstOrDefault( item => item.Name == "language" )?.Value;
            return action( new( source.Buffer.Path, source.Text, range.Anchor, range.Active, language ),
                () => work.IsCurrent && Window.ContentEdits.IsCurrent( context ),
                work.Token );
        } );

        public Task<string?> PickImportAsync( bool autocorrect ) =>
            Window.PickLiveAsync( ControlsText.RibbonImport, [ autocorrect ? FilePatterns.AutocorrectListPattern : FilePatterns.ProofingDictionaryPattern ] );

        public Task<ImmutableArray<byte>> ReadAsync( string path, CancellationToken token ) => Window.Storage.ReadResourceAsync( path, token );

        public Task<string?> SavePathAsync( string name ) => Window.SaveLivePathAsync( name, FilePatterns.ProofingDictionaryPattern );

        public Task ExportAsync( string path, string language, IReadOnlyList<ProofingTerm> terms )
        {
            var protectedPaths = Window.ProtectedFileInputs().Append( Personal.SettingsPath );
            return Window.Writes.WriteFileAsync( FileWrite.ProofingDictionary,
                async () =>
                {
                    await Window.Storage.WriteProofingDictionaryAsync( path, language, terms, protectedPaths );
                    Report( UiText.Format( ProofingText.ProofingDictionaryExported, Path.GetFileName( path ) ) );
                } );
        }

        public Task RevealAsync( DocumentLocation location ) => Window.OpenExplorerLocationAsync( location );

        public void Refresh() => Window.UpdateContentCommands();

        public void ResetScope() => Window._proofingScopes.Reset();

        public void ClearQueue() => Window.ClearProofingQueue();
    }
}
