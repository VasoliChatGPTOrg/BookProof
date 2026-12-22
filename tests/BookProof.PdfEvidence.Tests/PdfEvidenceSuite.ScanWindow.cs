using System.Collections.Immutable;
using System.Runtime.CompilerServices;
using Avalonia.Controls;
using Avalonia.LogicalTree;
using Avalonia.Media.Imaging;
using Microsoft.Extensions.DependencyInjection;
using Vipl.BookProof.Core;
using Vipl.BookProof.Modules;
using Vipl.BookProof.TextComparison;
using Vipl.BookProof.UI.Controls;
using Vipl.BookProof.UI.Diagnostics;
using Xunit;

namespace Vipl.BookProof.PdfEvidence.Tests;

public sealed partial class PdfEvidenceSuite
{
    /// <summary>
    /// The window around the scan, reduced to its answers (#581, #657): it shows the pane the presenter makes, keeps the status
    /// messages and lets the check answer the questions. The rest of the workspace is only noted in <see cref="Asked"/>.
    /// </summary>
    private sealed class ScanWindow : IPdfPageHost, IDisposable
    {
        private readonly SessionScope<EditingSession> _scope;
        private readonly SuppressionScope _work = new();
        private readonly Dictionary<string, List<Control>> _commands = [];
        private Control _pane = new Border();

        internal ScanWindow( IServiceScopeFactory factory, Func<ImmutableArray<byte>, int, byte[]> render )
        {
            _scope = new( factory, Session );
            PdfCacheOptions limits = new()
            {
                CachedPages = 4,
                CacheBytes = 1 << 20,
                PreviewDpi = 110,
                ConcurrentRenders = 2,
                MaximumInputMiB = 1
            };
            PdfInputReader reader = new( limits );
            Pages = new( this, new NameScope(), new( limits, render ), ( pdf, cancellation ) =>
            {
                Preparing?.Invoke();
                return reader.PrepareAsync( pdf, cancellation );
            } );
            Pages.RegisterCommands( Router, key => key );
            Session.Workspace.ThreeWay = true;
            Session.Workspace.Mode = WorkMode.Compare;
        }

        internal PdfPagePresenter Pages { get; }

        internal CommandRegistry<ICommandDeclaration> Router { get; } = new( () => null, () => [] );

        internal PdfViewState View => Session.Workspace.PdfView;

        /// <summary>The page image the scan's pane shows.</summary>
        internal Bitmap Shown => Assert.IsType<Bitmap>( Assert.Single( _pane.GetLogicalDescendants().OfType<PdfReferenceImage>() ).Source, exactMatch: false );

        internal List<string> Statuses { get; } = [];

        /// <summary>What the presenter asked of the workspace around the scan, by the name of the request.</summary>
        internal List<string> Asked { get; } = [];

        /// <summary>Opens the scan with two laid-out pages under a name, as a file the user chose.</summary>
        internal Task OpenAsync( string name ) => Pages.OpenAsync( LaidOutPdf(), name );

        /// <summary>Runs while a chosen scan is prepared, before the presenter can go on with it.</summary>
        internal Action? Preparing { get; set; }

        internal Func<Task<bool>> Confirm { get; set; } = () => Task.FromResult( false );

        internal Func<PdfReferenceRegion, Task<PdfReferenceRegion?>> EditRegion { get; set; } = _ => Task.FromResult<PdfReferenceRegion?>( null );

        public EditingSession Session { get; } = new();

        public PdfEvidenceSession? Evidence => _scope.Find<PdfEvidenceSession>();

        public TextChange? Change => null;

        public Comparison? Comparison => null;

        public bool ComparisonCurrent => false;

        public IReadOnlyList<PageMarker> BaselinePages => [];

        public Control Theme { get; } = new Border();

        public bool Closed { get; private set; }

        public bool Writing { get; set; }

        public bool Rendering => false;

        public SuppressionScope Restoring { get; } = new();

        public bool Synchronizing => false;

        public SyncScrollAnimator Scroll { get; } = new();

        public SyncPanes ActiveSyncPane => SyncPanes.Pdf;

        public IReadOnlyDictionary<string, List<Control>> Commands => _commands;

        public EventWork Events => field ??= new( failure => Statuses.Add( failure.Message ) );

        public Control EmptyPane( string title, string message, Button action ) => new TextBlock
        {
            Text = message
        };

        public Control ScanPane( string? name, Control content ) => content;

        public void OnDetach( Action cleanup ) => Note();

        public Button Command( string id, string label, string? icon = null ) => Track( id, new Button
        {
            Content = label
        } );

        public Button ThreeWayCommand() => Command( "three-way", "three-way" );

        public MenuItem CommandItem( string id, string label, bool check = false ) => Track( id, new MenuItem
        {
            Header = label
        } );

        public IDisposable BeginRender( Action cancel ) => _work.Enter();

        public void ShowStatus( string message ) => Statuses.Add( message );

        public void ReportFailure( Exception failure, string operation, string? message ) => Statuses.Add( failure.Message );

        public string? CommandUnavailable( string id ) => null;

        public Task<bool> ConfirmRemovalAsync( string? name ) => Confirm();

        public Task<PdfReferenceRegion?> EditRegionAsync( PdfReferenceRegion current, int pages ) => EditRegion( current );

        public void CaptureReading() => Note();

        public void CancelChangeNavigation() => Note();

        public void ScanActivated() => Note();

        public void ScanTextRead() => Note();

        public void UpdateLayout() => Note();

        public void QueuePositionStatus() => Note();

        public void UpdateSelectedChangeDetails() => Note();

        public void UpdateDocumentStatus() => Note();

        public void UpdateZoomStatus() => Note();

        public void PdfNavigationChanged() => Note();

        public int SourceOffset( SourceBuffer buffer, DocumentLocation location ) => 0;

        public void MarkUnsaved() => Note();

        public void SelectSyncGroup( SyncPanes panes ) => Note();

        public void CancelSynchronization() => Note();

        public void UpdateCommandAvailability( IEnumerable<string> ids, Func<string, string> help ) => Note();

        public Task RefreshAfterDraftEditAsync() => RefreshAfterStructureChangeAsync();

        /// <summary>The window builds its panes again after a change of its sources.</summary>
        public Task RefreshAfterStructureChangeAsync()
        {
            Pages.Detach();
            _pane = Pages.LivePdfPane();
            return Task.CompletedTask;
        }

        internal void Close()
        {
            Closed = true;
            Pages.Retire( false );
        }

        public void Dispose()
        {
            Pages.Dispose();
            Pages.Renderer.Dispose();
            _scope.Dispose();
        }

        private T Track<T>( string id, T control ) where T : Control
        {
            if ( !_commands.TryGetValue( id, out var controls ) )
            {
                _commands[ id ] = controls = [];
            }

            controls.Add( control );
            return control;
        }

        private void Note( [ CallerMemberName ] string request = "" ) => Asked.Add( request );
    }
}
