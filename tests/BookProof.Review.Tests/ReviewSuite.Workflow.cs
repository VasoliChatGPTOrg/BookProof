using System.Collections.Immutable;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Vipl.BookProof.Review.Localization;
using Vipl.BookProof.UI.Localization;
using Xunit;

namespace Vipl.BookProof.Review.Tests;

public sealed partial class ReviewSuite
{
    // #656 (the review owns its state) and #581. The window kept the selected change until the review took it over. AGENTS.md asks for
    // selections to be preserved: a new comparison keeps the change, and one that is gone is reported instead of replaced by another.
    [ AvaloniaFact( DisplayName = "A new comparison keeps the selected change or reports that it is gone, and only a choice navigates" ) ]
    public async Task KeepsTheSelectedChange()
    {
        using ReviewWindow window = new( await QueueBook( "before", "before" ), await QueueBook( "revised", "new" ) );
        var ( workflow, results ) = ( window.Workflow, window.Changes.Results );
        Assert.False( await window.AnalyzeAsync() );
        Assert.Equal( ( "revised", 2 ), ( workflow.Selected?.AfterText, results.ItemCount ) );
        results.SelectedIndex = 1;
        Assert.Equal( ( "new", 1 ), ( workflow.Selected?.AfterText, window.Navigations ) );

        window.Session.SetBook( BookSide.Revision, await QueueBook( "before", "new" ) );
        Assert.False( await window.AnalyzeAsync() );
        Assert.Equal( ( "new", 0 ), ( workflow.Selected?.AfterText, results.SelectedIndex ) );

        window.Session.SetBook( BookSide.Revision, await QueueBook( "revised", "before" ) );
        Assert.True( await window.AnalyzeAsync() );
        Assert.Equal( ( null, 1, null ), ( workflow.Selected, results.ItemCount, results.SelectedItem ) );
        Assert.Equal( ( "", null ), ( workflow.Correction.After.Text, window.Details ) );
        Assert.Equal( 1, window.Navigations );
    }

    // #28 and #656. The list, the correction, the position and the details have to describe the same change, whatever the filter leaves.
    [ AvaloniaFact( DisplayName = "The review filter keeps the selected change while it matches, and every view describes the one it takes next" ) ]
    public async Task FollowsTheFilter()
    {
        using ReviewWindow window = new( await QueueBook( "before", "before" ), await QueueBook( "revised", "new" ) );
        var ( workflow, filter ) = ( window.Workflow, window.Changes.Filter );
        await window.AnalyzeAsync();
        window.Session.Workspace.SkippedChanges.Add( workflow.Selected!.Fingerprint );
        filter.SelectedIndex = ( int ) ChangeFilter.Skipped;
        AssertShown( "revised", 1 );
        filter.SelectedIndex = ( int ) ChangeFilter.Pending;
        AssertShown( "new", 1 );
        filter.SelectedIndex = ( int ) ChangeFilter.All;
        AssertShown( "new", 2 );

        window.Verification = ( null, true );
        window.Session.UpdateDraft( window.Session.Open( BookSide.Revision, "a.xhtml" ), "<pending" );
        workflow.ShowDetails( "Opened in Code" );
        Assert.Contains( ReviewText.CommittedChangeDraftsExcluded, window.Details, StringComparison.Ordinal );
        Assert.Contains( ReviewText.ChangePdfVerificationStale, window.Details, StringComparison.Ordinal );
        Assert.EndsWith( "Opened in Code", window.Details, StringComparison.Ordinal );
        Assert.Equal( 0, window.Navigations );
        return;

        void AssertShown( string text, int count )
        {
            var change = workflow.Selected!;
            Assert.Equal( ( text, text, count ), ( change.AfterText, workflow.Correction.After.Text, window.Changes.Results.ItemCount ) );
            Assert.Equal( ControlsText.Format( ReviewText.ChangeIndexTotal, window.Changes.Results.SelectedIndex + 1, count ), workflow.Position.Text );
            Assert.StartsWith( ControlsText.Format( ReviewText.CommittedChangeHeader, change.Number, ChangesPanel.KindLabel( change.Category ) ), window.Details, StringComparison.Ordinal );
        }
    }

    // #739 ("Update matches, counts and linked positions after a typing pause without manual refresh"). The list shows the comparison of the drafts.
    // AGENTS.md asks for selections and drafts to be preserved, so the selected change and a correction that was begun stay, and no pane moves.
    [ AvaloniaFact( DisplayName = "A comparison of the drafts updates the list and keeps the selected change, a correction that was begun and the panes" ) ]
    public async Task ListsTheComparisonOfDrafts()
    {
        using ReviewWindow window = new( await QueueBook( "before", "before" ), await QueueBook( "revised", "before" ) );
        var workflow = window.Workflow;
        await window.AnalyzeAsync();
        workflow.ShowSelection();
        workflow.Correction.After.Text = "begun";
        var buffer = window.Session.Open( BookSide.Revision, "b.xhtml" );
        var source = buffer.Draft;
        window.Session.UpdateDraft( buffer, source.Replace( "before", "drafted", StringComparison.Ordinal ) );
        workflow.ShowCurrency();
        Assert.Contains( ReviewText.ComparisonDraftsPendingSuffix, window.CountText, StringComparison.Ordinal );

        var announced = window.Announced;
        window.Drafts = ( await window.Analysis.PreviewDraftsAsync( window.Session, TestContext.Current.CancellationToken ) )!.Comparison;
        workflow.ShowComparison();
        Assert.Equal( ( "revised", "begun", 2 ), ( workflow.Selected?.AfterText, workflow.Correction.After.Text, window.Changes.Results.ItemCount ) );
        Assert.DoesNotContain( ReviewText.ComparisonDraftsPendingSuffix, window.CountText, StringComparison.Ordinal );
        Assert.StartsWith( ControlsText.Format( ReviewText.DraftedChangeHeader, 1, ChangesPanel.KindLabel( workflow.Selected!.Category ) ), window.Details, StringComparison.Ordinal );
        Assert.Equal( ( 0, announced ), ( window.Navigations, window.Announced ) );

        // The drafts are discarded while a difference that only they had is selected.
        window.Changes.Results.SelectedIndex = 1;
        Assert.Equal( ( "drafted", "drafted" ), ( workflow.Selected?.AfterText, workflow.Correction.After.Text ) );
        window.Session.UpdateDraft( buffer, source );
        window.Drafts = null;
        workflow.ShowComparison();
        Assert.Equal( ( null, 1, "" ), ( workflow.Selected, window.Changes.Results.ItemCount, workflow.Correction.After.Text ) );
        Assert.Equal( ReviewText.TheSelectedChangeNoLongerHasAUniqueOriginal, window.Details );
        // The next pause does not choose a change in place of the reader.
        workflow.ShowComparison();
        Assert.Equal( ( null, null ), ( workflow.Selected, window.Details ) );
    }

    // #581. The review asks its host for the open book, the shared rendering state and the places outside its own views.
    private sealed class ReviewWindow : IReviewWorkspaceHost, IDisposable
    {
        private readonly NameScope _names = new();
        private readonly Dictionary<string, List<Control>> _commands = [];

        public ReviewWindow( Book original, Book revision )
        {
            Session.SetBook( BookSide.Original, original );
            Session.SetBook( BookSide.Revision, revision );
            Changes = new( _names, _ => new TextBlock() );
            Workflow = new( this, _names, key => key );
            Workflow.Attach();
        }

        public EditingSession Session { get; } = new();

        public ReviewAnalysis Analysis { get; } = new( _ => [] );

        /// <summary>The comparison that has the drafts, when the workspace shows one.</summary>
        public Comparison? Drafts { get; set; }

        public Comparison? Comparison => Drafts ?? Analysis.Comparison;

        public bool ComparesDrafts => Drafts is not null;

        public string CountText => _names.Find<TextBlock>( "StudioChangeCount" )!.Text!;

        public int Announced { get; private set; }

        public ChangesPanel Changes { get; }

        public ReviewWorkflow Workflow { get; }

        public SuppressionScope Rendering { get; } = new();

        public ( PdfVerification? Current, bool Stale ) Verification { get; set; }

        public string? Details { get; private set; }

        public int Navigations { get; private set; }

        public WorkspaceState State => Session.Workspace;

        public ReviewSession? Decisions => null;

        public bool Closed => false;

        public IReadOnlyDictionary<string, List<Control>> Commands => _commands;

        public string? DraftSummary => null;

        /// <summary>Compares the open books as a refresh of the workspace does, and returns whether the selected change was lost.</summary>
        public async Task<bool> AnalyzeAsync()
        {
            var previous = Workflow.CaptureSelection();
            Assert.True( await Analysis.PrepareAsync( Session.Project, Session.ChangeVersion, ct: TestContext.Current.CancellationToken ) );
            return Workflow.RestoreSelection( previous );
        }

        public Button Command( string id, string label, string icon, bool primary )
        {
            Button button = new()
            {
                Content = label
            };
            _commands[ id ] = [ button ];
            return button;
        }

        public string? Shortcut( string id ) => null;

        public Task<bool> ConfirmAsync( ReviewBatchRequest request ) => throw new InvalidOperationException();

        public IDisposable LockInput( params Control[] controls ) => throw new InvalidOperationException();

        public void Report( string message )
        {
        }

        public void Announce( string message ) => Announced ++;

        public ( PdfVerification? Current, bool Stale ) ReadVerification() => Verification;

        public void ShowDetails( string? details ) => Details = details;

        public void UpdateFiles()
        {
        }

        public void RefreshCommands( ImmutableArray<string> ids )
        {
        }

        public Task RefreshAfterStructureChangeAsync() => throw new InvalidOperationException();

        public void Navigate() => Navigations ++;

        public Task RevealAsync( bool reselect ) => throw new InvalidOperationException();

        public void Dispose()
        {
            Workflow.Dispose();
            Analysis.Dispose();
        }
    }
}
