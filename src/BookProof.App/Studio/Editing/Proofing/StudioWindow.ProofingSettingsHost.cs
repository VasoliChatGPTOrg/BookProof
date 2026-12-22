using Vipl.BookProof.Proofing.Localization;
using Vipl.BookProof.Shell;

namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private sealed class ProofingSettingsHost( StudioWindow window ) : FeatureHost( window ), IProofingSettingsHost
    {
        public ProofingResults Results => Window.ReviewIssues.Results;

        public PersonalProofingDictionary Personal => Window._runtime.PersonalDictionary;

        public ProofingProject? CaptureProject() => Window.ActiveProofing?.CaptureProject();

        public ( string Path, string Text )[] ReadRevision( Book book, string? path = null ) => Window.Selections.ReadRevision( book, path );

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

        public void ResetScope() => Window._proofingScopes.Reset();

        public void ClearQueue() => Window.ClearProofingQueue();
    }
}
