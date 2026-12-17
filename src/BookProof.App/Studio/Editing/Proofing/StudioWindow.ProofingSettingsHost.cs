using Vipl.BookProof.Formatting.Localization;
using Vipl.BookProof.Proofing.Localization;
using Vipl.BookProof.Shell;

namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private sealed class ProofingSettingsHost( StudioWindow window ) : IProofingSettingsHost
    {
        public EditingSession Session => window.Session;

        public ProofingResults Results => window.ProofingChecks;

        public PersonalProofingDictionary Personal => window._runtime.PersonalDictionary;

        public bool Closed => window._closed;

        public bool Writing => window.FileWriteInProgress;

        public string ContextChanged => FormattingText.TypographyContextChanged;

        public void Report( string status ) => window.GlobalStatus.Text = status;

        public ProofingProject? CaptureProject() => window.ActiveProofing?.CaptureProject();

        public bool Refused( string command ) => window.CommandRefused( command );

        public ( string Path, string Text )[] ReadRevision( Book book, string? path = null ) => window.Selections.ReadRevision( book, path );

        public Task RunAsync( Func<LatestOperation.Ticket, Task> operation ) => window._sourceEdits.RunAsync( operation );

        public Task WithSelectionAsync( string command, ProofingTermAction action ) => window.ContentEdits.RunDialogAsync( command,
            ( context, work ) =>
        {
            var input = context.Selection;
            var fallback = input.Source.Book.Metadata.FirstOrDefault( item => item.Name == "language" )?.Value;
            return action( input.Source.Text, input.Range.Anchor, input.Range.Active, fallback,
                () => work.IsCurrent && window.ContentEdits.IsCurrent( context ), work.Token );
        } );

        public Task<T> ShowAsync<T>( DialogView view ) => DialogViewWindow.ShowAsync<T>( window, view );

        public Task<string?> PickImportAsync( bool autocorrect ) =>
            window.PickLiveAsync( ControlsText.RibbonImport, [ autocorrect ? FilePatterns.AutocorrectListPattern : FilePatterns.ProofingDictionaryPattern ] );

        public Task<ImmutableArray<byte>> ReadAsync( string path, CancellationToken token ) => window.Storage.ReadResourceAsync( path, token );

        public Task<string?> SavePathAsync( string name ) => window.SaveLivePathAsync( name, FilePatterns.ProofingDictionaryPattern );

        public Task ExportAsync( string path, string language, IReadOnlyList<ProofingTerm> terms )
        {
            var protectedPaths = window.ProtectedFileInputs().Append( Personal.SettingsPath );
            return window.Writes.WriteFileAsync( FileWrite.ProofingDictionary,
                async () =>
                {
                    await window.Storage.WriteProofingDictionaryAsync( path, language, terms, protectedPaths );
                    Report( UiText.Format( ProofingText.ProofingDictionaryExported, Path.GetFileName( path ) ) );
                } );
        }

        public Task RevealAsync( DocumentLocation location ) => window.OpenExplorerLocationAsync( location );

        public void Refresh() => window.UpdateContentCommands();

        public void ResetScope() => window._proofingScopeOverride = null;

        public void ClearQueue() => window.ClearProofingQueue();
    }
}
