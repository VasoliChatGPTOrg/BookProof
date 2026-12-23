using Avalonia;
using Vipl.BookProof.Modules;
using Vipl.BookProof.TestFixtures;
using Vipl.BookProof.UI.Diagnostics;
using Vipl.BookProof.UI.Dialogs;
using Xunit;

namespace Vipl.BookProof.References.Tests;

// #581 (TD-28). The commands of the module run here without a window, so their checks need no user interface. The dialogs answer
// at once, and the log keeps what the commands showed and reported in the order in which they did it.
public sealed partial class ReferenceSuite
{
    private sealed class CommandWorkspace : ICitationCommandHost<object>, IReferenceNavigationHost<object>, IReferenceMarkHost
    {
        private readonly List<string> _log = [];

        public CommandWorkspace( EditingSession session )
        {
            Session = session;
            Events = new( error => _log.Add( "failed " + error.Message ) );
        }

        /// <summary>The commands that are refused although their buttons were pressed.</summary>
        public HashSet<string> RefusedCommands { get; } = new( StringComparer.Ordinal );

        /// <summary>What happens in the workspace while a command waits for it to refresh, to read the scan or to show a page.</summary>
        public Action? Meanwhile { get; set; }

        /// <summary>What the workspace shows again after a command, as the window refreshes its panes (#467).</summary>
        public Action? ContentChanged { get; set; }

        /// <summary>The selection of the workspace as Code or Design gives it to a command.</summary>
        public SelectedContent? Selected { get; set; }

        public ReferenceExportTarget? Export { get; set; }

        public object Owner { get; } = new();

        public EditingSession Session { get; set; }

        public EventWork Events { get; }

        public string? Scan { get; set; }

        public bool Closed { get; set; }

        public bool Writing { get; set; }

        public bool CommandRefused( string id ) => RefusedCommands.Contains( id );

        public CitationSourceRange? Selection( bool editable ) => Selected is { } selected ? new( selected.Buffer, selected.Buffer.Draft, selected.Anchor, selected.Active ) : null;

        public SelectedContent Select( string path, int anchor, int active )
        {
            Selected = new CommandSelection( this, path );
            Selected.Select( anchor, active );
            return Selected;
        }

        public async Task RunAsync( Func<LatestOperation.Ticket, Task> workflow )
        {
            using LatestOperation command = new();
            await command.RunAsync( workflow );
        }

        public Task RunAtSelectionAsync( string command, Func<IContentEdit, Task> edit ) =>
            CommandRefused( command ) || Selected is not { } selected ? Task.CompletedTask : selected.RunAtSelectionAsync( command, edit );

        public Task RefreshAfterDraftEditAsync() => WaitFor( "refresh" );

        public Task<string?> PickLibraryAsync( string title, string[] patterns )
        {
            _log.Add( "pick " + title );
            return PickReferences( [ .. patterns ] );
        }

        public Task<ImmutableArray<byte>> ReadLibraryAsync( string path, CancellationToken cancellation ) => ReadReferences( path, cancellation );

        public async Task<ReferenceScan?> ReadScanAsync()
        {
            await WaitFor( "scan" );
            return Scan is not { } scan ? null : new( scan,
                "edition.pdf",
                null,
                new( new ScriptedOcr( ImmutableDictionary<int, string>.Empty ), ( _, _ ) => Task.FromResult<ImmutableArray<byte>?>( null ), "deu" ),
                ( runs, _ ) => Task.FromResult<ImmutableArray<ReferenceScanRegion?>>( [ .. runs.Select( ReferenceScanRegion? ( _ ) => null ) ] ) );
        }

        public Task ShowScanPageAsync( int page ) => WaitFor( $"page {page}" );

        public Task ShowScanEvidenceAsync( int page, ReferenceScanRegion? region )
        {
            Session.ShowPdfPage( page );
            return WaitFor( $"evidence {page}" );
        }

        public bool Shows( BookSide side ) => true;

        public void SelectText( SourceBuffer buffer, int offset, int endOffset ) => _log.Add( $"select {buffer.Side} {buffer.Draft[ offset .. endOffset ]}" );

        public Task<bool> RevealAsync( DocumentLocation start, int length, Func<bool> current )
        {
            var source = Session.BookFor( start.Side )!.GetDocumentSource( start.Path );
            _log.Add( $"reveal {start.Side} {source.Substring( start.SourceOffset!.Value, length )}" );
            return Task.FromResult( current() );
        }

        public Task OpenAsync( DocumentLocation location, Func<bool> current ) => WaitFor( $"open {location.Path}#{location.ElementId}" );

        public Task CopyAsync( string text ) => WaitFor( "copy " + text );

        public Task<ReferenceExportTarget?> PickExportAsync( Book book ) => Task.FromResult( Export );

        public int SourceOffset( SourceBuffer buffer, DocumentLocation location ) => location.SourceOffset ?? 0;

        public void UpdateContentCommands()
        {
            _log.Add( "commands" );
            ContentChanged?.Invoke();
        }

        public void UpdateDocumentStatus() => _log.Add( "document" );

        public void UpdatePosition() => _log.Add( "position" );

        public void RedrawMarks() => _log.Add( "marks" );

        public void Report( string message ) => _log.Add( "report " + message );

        /// <summary>The log since the last call, so that each step of a check names only its own lines.</summary>
        public string[] Shown()
        {
            string[] shown = [ .. _log ];
            _log.Clear();
            return shown;
        }

        private async Task WaitFor( string step )
        {
            _log.Add( step );
            await Task.Yield();
            Meanwhile?.Invoke();
        }
    }

    /// <summary>Reports to the log of its workspace, so that the order of the steps shows there.</summary>
    private sealed class CommandSelection( CommandWorkspace workspace, string path ) : SelectedContent( workspace.Session, path, TestContext.Current.CancellationToken )
    {
        public override void Report( string status ) => workspace.Report( status );
    }

    /// <summary>Answers the dialogs of the module from what they would show. A dialog the check does not expect fails it.</summary>
    private sealed class ScriptedDialogs( Func<object, object?> answer ) : IReferenceDialogs<object>
    {
        public static ScriptedDialogs None { get; } = new( shown => throw new CheckFailedException( "An unexpected dialog showed " + shown ) );

        /// <summary>The record that the last new citation was asked to cite from the start (#467).</summary>
        public string? Preset { get; private set; }

        public string Title( string key ) => key;

        public Task<T> ShowAsync<T>( object owner, DialogView view ) => Answer<T>( view );

        public Task<ImmutableArray<byte>?> ReadCitationStyleFileAsync( Visual owner, CancellationToken ct ) => Answer<ImmutableArray<byte>?>( owner );

        public Task<ReferenceImportScope?> ImportReferencesAsync( object owner, string filename, ReferenceImportPreview local, ReferenceImportPreview? project ) =>
            Answer<ReferenceImportScope?>( filename );

        public Task<CitationStyleChoice?> CitationStyleAsync( object owner, CitationStyleOptions options ) => Answer<CitationStyleChoice?>( options );

        public Task<bool?> RefreshCitationsAsync( object owner, CitationRefreshPlan plan ) => Answer<bool?>( plan );

        public Task<string?> BibliographyHeadingAsync( object owner, GeneratedBibliography preview, string intro, int citations ) => Answer<string?>( preview );

        public Task<BibliographySettings?> BibliographySettingsAsync( object owner, BibliographySettings saved, CitationStyleResolution style, ImmutableArray<BibliographicItem> records ) =>
            Answer<BibliographySettings?>( saved );

        public Task<CitationInsertChoice?> CitationInsertAsync( object owner, CitationInsertionContext context, string? source )
        {
            Preset = source;
            return Answer<CitationInsertChoice?>( context );
        }

        public Task<CitationItem[]?> CitationLinkAsync( object owner, CitationLinkTarget target, IReadOnlyList<BibliographicItem> records ) => Answer<CitationItem[]?>( target );

        public Task<CitationItem[]?> CitationEditAsync( object owner, CitationOccurrence occurrence, IReadOnlyList<BibliographicItem> records ) => Answer<CitationItem[]?>( occurrence );

        public Task<CitationUnlinkScope?> UnlinkCitationsAsync( object owner, IReadOnlyDictionary<CitationUnlinkScope, ImmutableArray<CitationOccurrence>> scopes, CitationUnlinkScope initial ) =>
            Answer<CitationUnlinkScope?>( scopes );

        public Task<Guid?> SourceCoordinatesAsync( object owner, SourceCoordinateWorkbench workbench ) => Answer<Guid?>( workbench );

        public Task<EditionComparisonChoice?> EditionComparisonAsync( object owner, EditionComparisonWorkbench workbench ) => Answer<EditionComparisonChoice?>( workbench );

        public Task<ReferenceLocatorChoice?> ReferenceLocatorsAsync( object owner, ReferenceLocatorWorkbench workbench ) => Answer<ReferenceLocatorChoice?>( workbench );

        private Task<T> Answer<T>( object shown ) => Task.FromResult( ( T ) answer( shown )! );
    }
}
