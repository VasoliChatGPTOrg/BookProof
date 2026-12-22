using System.Diagnostics;
using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Text.Json.Nodes;
using System.Xml.Linq;
using Avalonia.Automation;
using Avalonia.Controls.Primitives;
using Avalonia.LogicalTree;
using Avalonia.Media.Imaging;
using AvaloniaEdit;
using AvaloniaEdit.Editing;
using AvaloniaEdit.Rendering;
using Microsoft.Extensions.DependencyInjection;
using SkiaSharp;
using Vipl.BookProof.Ribbon.Rendering;
using TextEditor = AvaloniaEdit.TextEditor;

namespace Vipl.BookProof.App.Tests;

public sealed partial class SynchronizationChecks
{
    // Shared by the linked selection checks: the navigation book's second document in split view, with its Code editor. One owner
    // for the opening, required by the duplicate-code gate (CodeMetrics clones); owner request 2026-12-06 to refactor instead of
    // extending the test clone list.
    private ( StudioWindow Studio, TextEditor Code ) OpenNavigationSplitCode()
    {
        var studio = OpenNavigationRevisionAt( "second.xhtml", "view-split" );
        return ( studio, studio.Views[ BookSide.Revision ].Editors[ "second.xhtml" ] );
    }

    // Shared by the split scrolling checks: one owner for finding the scroll viewer that moves an element's Design block, required
    // by the duplicate-code gate (CodeMetrics clones); owner request 2026-12-06 to refactor instead of extending the test clone list.
    private static ScrollViewer DesignScrollOf( StudioWindow studio, string elementId ) => studio.EditorHost.GetVisualDescendants()
        .OfType<Grid>()
        .Single( c => c.Tag is DocumentLocation { ElementId: var id } && id == elementId )
        .GetVisualAncestors()
        .OfType<ScrollViewer>()
        .First();

    // Shared by the independent split scrolling check for both sides: the Design flow that shows one side's blocks. Same gate and
    // owner request as above.
    private static DocumentFlowPanel DesignFlowOf( StudioWindow studio, BookSide side ) => studio.EditorHost.GetVisualDescendants()
        .OfType<DocumentFlowPanel>()
        .Single( f => f.Children.Any( c => c.Tag is DocumentLocation location && location.Side == side ) );

    // #646 and #477. Recreating synchronization menus in a different language must refresh modes and pane groups.
    [ AvaloniaFact( DisplayName = "Fresh synchronization menus use the current language for every mode and group" ) ]
    public void FreshSynchronizationMenusUseCurrentLanguageForEveryMode()
    {
        var previous = CultureInfo.CurrentUICulture;
        try
        {
            foreach ( var language in new[] { "en-US", "sr-Latn-RS", "sr-Cyrl-RS" } )
            {
                CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo( language );
                var studio = OpenStudio();
                CheckCaption( "sync-locked", UiText.SyncLockedMenu );
                CheckCaption( "sync-manual", UiText.SyncManualMenu );
                CheckCaption( "sync-books", UiText.SyncBooksLabel );
                CheckCaption( "sync-pdf-original", UiText.SyncPdfOriginalLabel );
                CheckCaption( "sync-pdf-revision", UiText.SyncPdfRevisionLabel );
                CheckCaption( "sync-all", UiText.SyncAllLabel );

                continue;

                // #656: the menu contributed by Review must register its choices even before the first divider opens.
                void CheckCaption( string id, string caption )
                {
                    var items = CommandMenuItems( studio, id );
                    Assert.True( items.Length > 0 && items.All( item => Equals( item.Header, caption ) ), id + " " + language );
                }
            }
        }
        finally
        {
            CultureInfo.CurrentUICulture = previous;
        }
    }

    [ AvaloniaFact( DisplayName = "Synchronization group choices retain live editors drafts focus and excluded PDF position" ) ]
    public void SynchronizationGroupChoicesRetainLiveEditorsDraftsFocus()
    {
        var studio = StartupDemo();
        Execute( studio, "three-way" );
        studio.ActivateBookSource( BookSide.Revision, "book.xhtml" );
        Execute( studio, "view-code" );
        var editor = studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ];
        editor.TextArea.Focus();
        editor.CaretOffset = 100;
        var buffer = studio.Session.Open( BookSide.Revision, "book.xhtml" );
        studio.Session.UpdateDraft( buffer, buffer.Draft.Replace( "OCR error", "Group draft" ) );
        var page = studio.Session.Project.PdfPage;
        foreach ( var ( id, group ) in new[]
        {
            ( "sync-books", SyncPanes.Books ),
            ( "sync-pdf-original", SyncPanes.Pdf | SyncPanes.Original ),
            ( "sync-pdf-revision", SyncPanes.Pdf | SyncPanes.Revision ),
            ( "sync-all", SyncPanes.All )
        } )
        {
            Pump( studio.ExecuteAsync( id ) );
            Assert.True( studio.State.EffectiveSyncGroup == group );
            Assert.True( ReferenceEquals( editor, studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ] ) && editor.IsKeyboardFocusWithin && buffer.Modified && buffer.Draft.Contains( "Group draft" ) );
            Assert.True( CommandMenuItems( studio, id ).All( item => item.IsChecked ) && studio.Session.Project.PdfPage == page );
            Assert.Contains( studio.SearchCommandsFor( "sync group" ), c => c.Id == id );
        }
        Execute( studio, "sync-pdf-original" );
        Pump( studio.PdfPages.FollowLivePdfAsync() );
        Assert.True( studio.Session.Project.PdfPage == page, "An excluded revision initiated PDF movement" );
        Execute( studio, "sync-books" );
        studio.Session.ShowPdfPage( 1 );
        Pump( studio.PdfPages.FollowLivePdfAsync() );
        Assert.True( studio.Session.Project.PdfPage == 1, "Excluded PDF moved" );
        Execute( studio, "two-way" );
        Assert.Equal( SyncPanes.Books, studio.State.EffectiveSyncGroup );
    }

    [ AvaloniaFact( DisplayName = "Manual synchronization aligns across resources only on demand and preserves leader focus" ) ]
    public void ManualSynchronizationAlignsAcrossResourcesOnlyOnDemand()
    {
        var studio = OpenBooks( NavigationBook(), NavigationBook() );
        Execute( studio, "sync-manual", "sync-books" );
        ShowSources( studio, "book.xhtml", "second.xhtml" );
        var leader = studio.Views[ BookSide.Revision ].Editors[ "second.xhtml" ];
        leader.TextArea.Focus();
        var offset = leader.Text.IndexOf( "Target <span", StringComparison.Ordinal ) + 2;
        leader.CaretOffset = offset;
        Dispatcher.UIThread.RunJobs();
        Assert.Equal( "book.xhtml", studio.State.ActiveResources[ BookSide.Original ] );
        Execute( studio, "sync-now" );
        Assert.True( studio.State.ActiveResources[ BookSide.Original ] == "second.xhtml",
            $"{studio.GlobalStatus.Text}; caret={studio.State.ViewFor( BookSide.Revision, "second.xhtml" ).Position}; reading={studio.State.ReadingResources.GetValueOrDefault( BookSide.Revision )}" );
        Assert.True( ReferenceEquals( leader, studio.Views[ BookSide.Revision ].Editors[ "second.xhtml" ] ) && leader.IsKeyboardFocusWithin && leader.CaretOffset == offset, "Leader was replaced or lost focus" );
        Assert.True( studio.State.ViewFor( BookSide.Original, "second.xhtml" ).Position is { ElementId: "target-paragraph", TextOffset: 2 } );
        var original = studio.State.ViewFor( BookSide.Original, "second.xhtml" ).Position;
        leader.CaretOffset = leader.Text.IndexOf( "Paragraph 10", StringComparison.Ordinal );
        Pump( studio.WhenIdleAsync() );
        Assert.True( studio.State.ViewFor( BookSide.Original, "second.xhtml" ).Position == original, "Manual caret movement repositioned the peer" );
        var path = Path.Combine( TempDirectory, "manual-sync.bookproof" );
        Pump( studio.SaveProjectToAsync( path ) );
        var restored = OpenStudio();
        Pump( restored.LoadProjectLiveAsync( path ) );
        Assert.True( restored.State is { EffectiveSyncMode: SynchronizationMode.Manual, EffectiveSyncGroup: SyncPanes.Books } );
        restored.CloseTestSession();
    }

    // Issue #523 (TD-67, owner and fix): a synchronization that starts right after two books are opened plans from the
    // caret the reader placed, so the Original aligns. Revealing the caret scrolls the stacked Code viewport in a layout
    // pass, and later passes report scroll events at the revealed position; under load such a pass ran between the caret
    // and Sync now, was taken for the reader's own scroll and left the Original without an anchor.
    [ AvaloniaFact( DisplayName = "Synchronization right after opening two books aligns the Original with the caret even when a later layout pass reports the revealed viewport" ) ]
    public void SynchronizationRightAfterOpeningTwoBooksAlignsOriginal()
    {
        var studio = OpenSecondChapterCode( "sync-manual" );
        PlaceCodeCaret( studio, BookSide.Revision, "second.xhtml", "Paragraph 20", 5 );
        // The next pass of the render loop, which a loaded machine runs only after the caret's reveal has been handled.
        studio.Views[ BookSide.Revision ].CodeScroll!.InvalidateMeasure();
        studio.UpdateLayout();
        Dispatcher.UIThread.RunJobs();
        Execute( studio, "sync-now" );
        Pump( studio.WhenIdleAsync() );
        var caret = studio.State.ViewFor( BookSide.Revision, "second.xhtml" ).Position;
        var original = studio.State.ViewFor( BookSide.Original, "second.xhtml" ).Position;
        Assert.True( studio.State.ActiveResources[ BookSide.Original ] == "second.xhtml" && original is { TextOffset: 5 } && original.BlockIndex == caret?.BlockIndex,
            $"Sync now did not align the Original with the caret: {original} for {caret} · {studio.GlobalStatus.Text}" );
    }

    [ AvaloniaFact( DisplayName = "Locked synchronization follows semantic caret and scrolling without replacing either current editor" ) ]
    public void LockedSynchronizationFollowsSemanticCaret()
    {
        var ( studio, leader ) = OpenLockedSecondChapter();
        var peer = studio.Views[ BookSide.Original ].Editors[ "second.xhtml" ];
        var offset = leader.Text.IndexOf( "Paragraph 20", StringComparison.Ordinal ) + 5;
        studio.Views[ BookSide.Revision ].ScrollCodeLine( leader, offset, 0 );
        studio.UpdateLayout();
        Dispatcher.UIThread.RunJobs();
        Assert.True( leader.TextArea.Focus(), "The revealed Code resource could not receive keyboard focus" );
        leader.CaretOffset = offset;
        Pump( studio.WhenIdleAsync() );
        Assert.True( studio.State.ViewFor( BookSide.Original, "second.xhtml" ).Position?.TextOffset == 5,
            $"{studio.GlobalStatus.Text}; leader={studio.State.ViewFor( BookSide.Revision, "second.xhtml" ).Position}; peer={studio.State.ViewFor( BookSide.Original, "second.xhtml" ).Position}; reading={studio.State.ViewFor( BookSide.Revision, "second.xhtml" ).CodeReading}; logical={studio.State.ViewFor( BookSide.Revision, "second.xhtml" ).Reading}; leaderY={SourceScrollY( leader )}; current={ReferenceEquals( leader, studio.Views[ BookSide.Revision ].Editors[ "second.xhtml" ] )}; task={studio.SynchronizationTask.Status}" );
        Assert.True( leader.IsKeyboardFocusWithin && peer.CaretOffset == offset && ReferenceEquals( peer, studio.Views[ BookSide.Original ].Editors[ "second.xhtml" ] ) );
        ScrollSource( leader, leader.TextArea.TextView.DefaultLineHeight * 25 );
        SettleSynchronization( studio );
        Assert.True( SourceScrollY( leader ) > 0 && SourceScrollY( peer ) > 0 && Math.Abs( SourceScrollY( peer ) - SourceScrollY( leader ) ) < 2,
            $"Locked source scrolling failed: leader={SourceScrollY( leader )}, peer={SourceScrollY( peer )}; native={leader.VerticalOffset}/{peer.VerticalOffset}; reading={studio.State.ViewFor( BookSide.Revision, "second.xhtml" ).CodeReading}/{studio.State.ViewFor( BookSide.Original, "second.xhtml" ).CodeReading}; {studio.GlobalStatus.Text}" );
        Execute( studio, "sync-manual" );
        var y = SourceScrollY( peer );
        ScrollSource( leader, 0 );
        Dispatcher.UIThread.RunJobs();
        Pump( studio.WhenIdleAsync() );
        Assert.True( Math.Abs( SourceScrollY( peer ) - y ) < 2 );
    }

    [ AvaloniaFact( DisplayName = "Locked synchronization keeps following the caret when scrolling returns to the same reading" ) ]
    public void LockedSynchronizationKeepsFollowingCaret()
    {
        var ( studio, leader ) = OpenLockedSecondChapter();
        var lineHeight = leader.TextArea.TextView.DefaultLineHeight;
        ScrollSource( leader, lineHeight * 12 );
        SettleSynchronization( studio );
        var reading = studio.State.ViewFor( BookSide.Revision, "second.xhtml" ).CodeReading;
        Assert.True( reading?.Location.BlockIndex is not null, "Scrolling the leader recorded no Code reading" );
        Assert.True( leader.TextArea.Focus(), "The Code resource could not receive keyboard focus" );
        leader.CaretOffset = leader.Text.IndexOf( "Paragraph 14", StringComparison.Ordinal ) + 5;
        Dispatcher.UIThread.RunJobs();

        // A layout pass may move the viewport and restore it before its reading is taken; the caret still leads.
        ScrollSource( leader, lineHeight * 20 );
        ScrollSource( leader, lineHeight * 12 );
        Pump( studio.WhenIdleAsync() );
        Assert.True( studio.State.ViewFor( BookSide.Revision, "second.xhtml" ).CodeReading == reading,
            $"The restored viewport changed the reading: {reading} -> {studio.State.ViewFor( BookSide.Revision, "second.xhtml" ).CodeReading}" );
        Assert.True( studio.State.ViewFor( BookSide.Original, "second.xhtml" ).Position is { TextOffset: 5, BlockIndex: 15 },
            $"An unmoved reading replaced the caret: peer={studio.State.ViewFor( BookSide.Original, "second.xhtml" ).Position}; {studio.GlobalStatus.Text}" );
    }

    [ AvaloniaFact( DisplayName = "Manual synchronization supports every PDF pair and leaves the excluded book editor untouched" ) ]
    public void ManualSynchronizationSupportsEveryPdfPair()
    {
        var studio = StartupDemo();
        Execute( studio, "three-way", "sync-manual" );
        foreach ( var ( group, leaderSide, excludedSide ) in new[]
        {
            ( "sync-pdf-revision", BookSide.Revision, BookSide.Original ),
            ( "sync-pdf-original", BookSide.Original, BookSide.Revision )
        } )
        {
            studio.ActivateBookSource( excludedSide, excludedSide == BookSide.Original ? "original.html" : "book.xhtml" );
            Execute( studio, "view-code" );
            studio.ActivateBookSource( leaderSide, leaderSide == BookSide.Original ? "original.html" : "book.xhtml" );
            Execute( studio, "view-code" );
            Pump( studio.ExecuteAsync( group ) );
            var excluded = studio.Views[ excludedSide ].Editors[ excludedSide == BookSide.Original ? "original.html" : "book.xhtml" ];
            var before = studio.State.ViewFor( excludedSide, ( ( DocumentLocation ) excluded.Tag! ).Path ).Position;
            var leader = studio.Views[ leaderSide ].Editors[ leaderSide == BookSide.Original ? "original.html" : "book.xhtml" ];
            leader.TextArea.Focus();
            leader.CaretOffset = leader.Text.IndexOf( "The original contains", StringComparison.Ordinal ) + 4;
            studio.Session.ShowPdfPage( 1 );
            Execute( studio, "sync-now" );
            Assert.True( studio.Session.Project.PdfPage == 2, studio.GlobalStatus.Text! );
            Assert.True( ReferenceEquals( excluded, studio.Views[ excludedSide ].Editors[ ( ( DocumentLocation ) excluded.Tag! ).Path ] ) && studio.State.ViewFor( excludedSide, ( ( DocumentLocation ) excluded.Tag! ).Path ).Position == before && leader.IsKeyboardFocusWithin );
            studio.PdfPages.ActivatePdfSource();
            studio.Session.ShowPdfPage( 1 );
            Execute( studio, "sync-now" );
            Assert.True( studio.State.ViewFor( leaderSide, ( ( DocumentLocation ) leader.Tag! ).Path ).Position?.BlockIndex is not null, studio.GlobalStatus.Text! );
            Assert.True( studio.State.ViewFor( excludedSide, ( ( DocumentLocation ) excluded.Tag! ).Path ).Position == before && studio.State.PdfFocused );
        }
        Execute( studio, "sync-all" );
        studio.PdfPages.ActivatePdfSource();
        studio.Session.ShowPdfPage( 2 );
        Execute( studio, "sync-now" );
        Assert.True( studio.State.ViewFor( BookSide.Original, "original.html" ).Position?.BlockIndex is not null && studio.State.ViewFor( BookSide.Revision, "book.xhtml" ).Position?.BlockIndex is not null );
    }

    [ AvaloniaFact( DisplayName = "Synchronization retains invalid drafts and reports unavailable or ambiguous page anchors" ) ]
    public void SynchronizationRetainsInvalidDrafts()
    {
        var ( studio, buffer, _ ) = StartupThreeWayRevision( "view-code" );
        studio.Session.UpdateDraft( buffer, "<html" );
        var editor = studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ];
        editor.TextArea.Focus();
        editor.CaretOffset = 3;
        var page = studio.Session.Project.PdfPage;
        Execute( studio, "sync-now" );
        Assert.True( buffer.Draft == "<html" && buffer.Error is not null && studio.Session.Project.PdfPage == page && studio.GlobalStatus.Text!.Contains( "invalid" ) );
        studio.PdfPages.ActivatePdfSource();
        Execute( studio, "sync-now" );
        Assert.True( buffer.Draft == "<html" && studio.GlobalStatus.Text!.Contains( "invalid Code draft retained" ) );
        Execute( studio, "sync-books", "sync-now" );
        Assert.Contains( "outside", studio.GlobalStatus.Text, StringComparison.Ordinal );
    }

    [ AvaloniaFact( DisplayName = "Locked synchronization preserves semantic Design anchors through different zoom wrapping and both flows" ) ]
    public void LockedSynchronizationPreservesSemanticDesignAnchors()
    {
        var studio = OpenBooks( NavigationBook(), NavigationBook() );
        Execute( studio, "sync-books", "entire-epub" );
        foreach ( var document in studio.Session.Project.Before!.Documents )
        {
            studio.State.ViewFor( BookSide.Original, document.Path ).Zoom = 1.5;
        }

        Pump( studio.RefreshLiveAsync() );
        foreach ( var flow in new[] { "pages", "continuous" } )
        {
            Pump( studio.ExecuteAsync( flow ) );
            studio.ActivateBookSource( BookSide.Revision, "second.xhtml" );
            studio.UpdateLayout();
            var leader = studio.EditorHost.GetVisualDescendants().OfType<Grid>().Single( c => c.Tag is DocumentLocation { Side: BookSide.Revision, Path: "second.xhtml" } && c.Children.OfType<SelectableTextBlock>().Any( t => t.Text?.StartsWith( "Paragraph 20:", StringComparison.Ordinal ) == true || t.Inlines?.OfType<Run>().Any( r => r.Text?.StartsWith( "Paragraph 20:", StringComparison.Ordinal ) == true ) == true ) );
            var scroll = leader.GetVisualAncestors().OfType<ScrollViewer>().First();
            scroll.Offset = new( 0, leader.TranslatePoint( default, ( Control ) scroll.Content! )!.Value.Y + leader.Bounds.Height * .3 );
            SettleSynchronization( studio );
            var reading = studio.State.ViewFor( BookSide.Revision, "second.xhtml" ).Reading!;
            var peer = studio.State.ViewFor( BookSide.Original, "second.xhtml" ).Reading;
            Assert.True( peer is not null && peer.Location.BlockIndex == reading.Location.BlockIndex && Math.Abs( peer.Fraction - reading.Fraction ) < .01, studio.GlobalStatus.Text! );
            Assert.True( studio.State.ActiveSide == BookSide.Revision && studio.State.ReadingResources[ BookSide.Original ] == "second.xhtml" );
        }
    }

    [ AvaloniaFact( DisplayName = "Locked PDF page navigation leads only selected sources and manual shortcut aligns on demand" ) ]
    public void LockedPdfPageNavigationLeadsOnlySelectedSources()
    {
        var studio = StartupDemo();
        Execute( studio, "three-way", "sync-pdf-revision", "sync-locked" );
        var original = studio.EditorHost.GetVisualDescendants().OfType<SelectableTextBlock>().First( t => t.Tag is DocumentLocation { Side: BookSide.Original } );
        var before = studio.State.ViewFor( BookSide.Original, "original.html" ).Position;
        var pdfBytes = studio.Session.Project.PdfContent;
        Execute( studio, "pdf-previous" );
        Pump( studio.WhenIdleAsync() );
        Assert.True( studio.Session.Project.PdfPage == 1 && studio.State.ViewFor( BookSide.Revision, "book.xhtml" ).Position is { BlockIndex: 1 },
            $"{studio.GlobalStatus.Text}; PDF={studio.Session.Project.PdfPage}; position={studio.State.ViewFor( BookSide.Revision, "book.xhtml" ).Position}" );
        Assert.True( studio.State.ViewFor( BookSide.Original, "original.html" ).Position == before && original.GetVisualAncestors().Any() );
        Execute( studio, "sync-manual", "pdf-next" );
        Pump( studio.WhenIdleAsync() );
        Assert.True( studio.State.ViewFor( BookSide.Revision, "book.xhtml" ).Position?.BlockIndex == 1, "Manual PDF navigation moved a peer" );
        KeyStroke( studio, Key.J, CommandKey | RawInputModifiers.Shift, PhysicalKey.J, "J" );
        Pump( studio.WhenIdleAsync() );
        Assert.True( studio.State.ViewFor( BookSide.Revision, "book.xhtml" ).Position?.BlockIndex == 2 && studio.State.PdfFocused, studio.GlobalStatus.Text! );
        Assert.True( CommandMenuItems( studio, "sync-manual" ).All( item => item.IsChecked ) && CommandMenuItems( studio, "sync-pdf-revision" ).All( item => item.IsChecked ) );
        Assert.True( pdfBytes.SequenceEqual( studio.Session.Project.PdfContent ) && !studio.Session.HasDrafts );
        if ( Environment.GetEnvironmentVariable( "BOOKPROOF_CAPTURE_DIR" ) is not { Length: > 0 } captures )
        {
            return;
        }

        Directory.CreateDirectory( captures );
        Execute( studio, "sync" );
        var button = studio.Commands[ "sync" ].OfType<Button>().Single( b => b.ContextMenu is not null );
        Dispatcher.UIThread.RunJobs();
        studio.CaptureRenderedFrame()?.Save( Path.Combine( captures, "synchronization-options.png" ), PngBitmapEncoderOptions.Default );
        button.ContextMenu!.Close();
    }

    [ AvaloniaFact( DisplayName = "Selected change locates exact Code ranges in both sources Correction and Inspector without stealing focus" ) ]
    public void SelectedChangeLocatesExactCodeRanges()
    {
        var studio = StartupDemo();
        Execute( studio, "three-way" );
        ShowSources( studio, "original.html", "book.xhtml" );
        var leader = studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ];
        leader.TextArea.Focus();
        var list = Find<ListBox>( studio, "StudioChanges" );
        list.SelectedIndex = list.ItemCount - 1;
        list.SelectedIndex = 0;
        Dispatcher.UIThread.RunJobs();
        Pump( studio.WhenIdleAsync() );
        var change = ( TextChange ) list.SelectedItem!;
        var original = studio.Views[ BookSide.Original ].Editors[ "original.html" ];
        Assert.True( original.SelectedText == change.BeforeText && leader.SelectedText == change.AfterText, studio.GlobalStatus.Text! );
        Assert.True( leader.IsKeyboardFocusWithin && ReferenceEquals( leader, studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ] ) && studio.State.ActiveSide == BookSide.Revision );
        Assert.True( Find<TextBox>( studio, "StudioAfterChange" ).Text == change.AfterText && Find<TextBlock>( studio, "StudioSelectedChangeDetails" ).Text!.Contains( "Change " + change.Number ) );
        Assert.True( Find<TextBlock>( studio, "StudioSelectedChangeDetails" ).Text!.Contains( "original.html" ) && studio.Session.Project.PdfPage == 2 && !studio.Session.HasDrafts );
        var before = studio.State.ViewFor( BookSide.Original, "original.html" ).Position;
        var page = studio.Session.Project.PdfPage;
        Execute( studio, "sync-manual", "next" );
        Pump( studio.WhenIdleAsync() );
        Assert.True( studio.State.ViewFor( BookSide.Original, "original.html" ).Position == before && studio.Session.Project.PdfPage == page && leader.IsKeyboardFocusWithin );
    }

    [ AvaloniaFact( DisplayName = "Selected change navigates cross-file Design anchors in both flows and both book scopes" ) ]
    public void SelectedChangeNavigatesCrossFileDesignAnchors()
    {
        var studio = OpenNavigationComparison( ( "second.xhtml", "Paragraph 20:", "Paragraph twenty:" ) );
        Execute( studio, "sync-books" );
        foreach ( var flow in new[] { "pages", "continuous" } )
        {
            foreach ( var scope in new[] { "current-html", "entire-epub" } )
            {
                Pump( studio.ExecuteAsync( flow ) );
                Pump( studio.ExecuteAsync( scope ) );
                SelectFirstChange( studio );
                studio.UpdateLayout();
                Assert.True( studio.State.ActiveResources[ BookSide.Original ] == "second.xhtml" && studio.State.ActiveResources[ BookSide.Revision ] == "second.xhtml", studio.GlobalStatus.Text! );
                var flows = studio.EditorHost.GetVisualDescendants().OfType<DocumentFlowPanel>().ToArray();
                Assert.True( flows.Length == 2 && flows.All( f => f.SelectedChangeBlock?.Tag is DocumentLocation { Path: "second.xhtml" } ), studio.GlobalStatus.Text! );
                Assert.True( flows.All( f => f.GetVisualAncestors().OfType<ScrollViewer>().First().Offset.Y > 0 ) );
            }
        }

        SaveCapture( studio, "selected-change-navigation.png" );
    }

    [ AvaloniaFact( DisplayName = "Selected change retains pending revision drafts and locates committed footnotes independently" ) ]
    public void SelectedChangeRetainsPendingRevisionDrafts()
    {
        var studio = StartupDemo();
        studio.ActivateBookSource( BookSide.Revision, "book.xhtml" );
        var ( buffer, editor, draft ) = DraftRevisionCode( studio, "Pending editor text" );
        editor.TextArea.Focus();
        editor.Select( 10, 4 );
        var caret = editor.CaretOffset;
        Execute( studio, "next" );
        Pump( studio.WhenIdleAsync() );
        Assert.True( buffer.Draft == draft && buffer.Modified && editor.CaretOffset == caret && editor is { SelectionLength: 4, IsKeyboardFocusWithin: true } );
        Assert.True( studio.GlobalStatus.Text!.Contains( "drafts retained" ) && Find<TextBlock>( studio, "StudioSelectedChangeDetails" ).Text!.Contains( "revision drafts not located" ) );
        buffer.Discard();
        Execute( studio, "compare-notes" );
        studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ].TextArea.Focus();
        Assert.Equal( 1, Find<ListBox>( studio, "StudioChanges" ).ItemCount );
        SelectFirstChange( studio );
        Assert.True( studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ].SelectedText == "may" && studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ].IsKeyboardFocusWithin,
            studio.GlobalStatus.Text! );
        Assert.Equal( 5, studio.State.ViewFor( BookSide.Revision, "book.xhtml" ).Position?.BlockIndex );
    }

    [ AvaloniaFact( DisplayName = "Selected change retains Code presentation typing focus and active tab across a file boundary" ) ]
    public void SelectedChangeKeepsPresentationAndFocus()
    {
        var studio = OpenNavigationComparison( ( "second.xhtml", "Paragraph 20:", "Paragraph twenty:" ) );
        ShowSources( studio, "book.xhtml", "book.xhtml" );
        studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ].TextArea.Focus();
        SelectFirstChange( studio );
        Assert.True( studio.Views[ BookSide.Original ].Editors.TryGetValue( "second.xhtml", out var original ) && original.IsReadOnly, studio.GlobalStatus.Text! );
        Assert.True( studio.Views[ BookSide.Revision ].Editors.TryGetValue( "second.xhtml", out var revision ) && revision is { IsKeyboardFocusWithin: true, SelectedText: "twenty" }, studio.GlobalStatus.Text! );
        Assert.True( studio.DocumentTabs.SelectedItem is TabItem { Tag: BookSide.Revision } && studio.State.ActivePath == "second.xhtml" );
        Assert.True( studio.StyleSelection is { Side: BookSide.Revision, Path: "second.xhtml" } && Find<TextBlock>( studio, "StudioParagraphTag" ).Text == "p" );
    }

    [ AvaloniaFact( DisplayName = "Selected change locates external notes in both scopes without changing the visible scope" ) ]
    public void SelectedChangeLocatesExternalNotesInBothScopes()
    {
        var studio = OpenBooks( ExternalNote( "Original" ), ExternalNote( "Revised" ) );
        Execute( studio, "compare-notes" );
        var bytes = studio.Session.Project.Before!.Resources.ToDictionary( r => r.Key, r => r.Value.ToArray() );
        foreach ( var editor in Enum.GetValues<EditorView>() )
        {
            foreach ( var flow in new[] { "pages", "continuous" } )
            {
                foreach ( var scope in new[] { "entire-epub", "current-html" } )
                {
                    foreach ( var side in Enum.GetValues<BookSide>() )
                    {
                        foreach ( var document in studio.Session.BookFor( side )!.AllDocuments )
                        {
                            studio.State.ViewFor( side, document.Path ).Editor = editor;
                        }

                        studio.ActivateBookSource( side, "book.xhtml" );
                    }
                    Pump( studio.RefreshLiveAsync() );
                    Pump( studio.ExecuteAsync( scope ) );
                    if ( editor != EditorView.Code )
                    {
                        Pump( studio.ExecuteAsync( flow ) );
                    }

                    Assert.Equal( 1, Find<ListBox>( studio, "StudioChanges" ).ItemCount );
                    SelectFirstChange( studio );
                    Assert.True( studio.State.Scope == BookViewScope.EntireEpub && studio.State.ActiveResources[ BookSide.Original ] == "nav.xhtml" && studio.State.ActiveResources[ BookSide.Revision ] == "nav.xhtml",
                        $"{editor}/{flow}/{scope}: {studio.GlobalStatus.Text}; original={studio.State.ActiveResources[ BookSide.Original ]}, revision={studio.State.ActiveResources[ BookSide.Revision ]}" );
                    Assert.Equal( 0, studio.State.ViewFor( BookSide.Revision, "nav.xhtml" ).Selection?.Active.BlockIndex );
                    if ( editor != EditorView.Code && scope == "entire-epub" )
                    {
                        Assert.Contains( studio.EditorHost.GetVisualDescendants().OfType<TextBlock>(), t => t.Text == "nav.xhtml · Auxiliary HTML · outside the spine" );
                    }
                }
            }
        }

        var before = studio.State.ViewFor( BookSide.Revision, "nav.xhtml" ).Position;
        var invalid = WriteDraft( studio, "book.xhtml", "<html" );
        var changes = Find<ListBox>( studio, "StudioChanges" );
        changes.SelectedIndex = - 1;
        changes.SelectedIndex = 0;
        Dispatcher.UIThread.RunJobs();
        Pump( studio.WhenIdleAsync() );
        Assert.True( invalid.Draft == "<html" && studio.State.ViewFor( BookSide.Revision, "nav.xhtml" ).Position == before && studio.GlobalStatus.Text!.Contains( "Revision drafts retained" ) );
        Assert.True( bytes.All( r => studio.Session.Project.Before.Resources[ r.Key ].SequenceEqual( r.Value ) ) );
        return;

        Book ExternalNote( string text ) => Task.Run( async () =>
        {
            var book = NavigationBook();
            await book.ReplaceDocumentSourceAsync( "nav.xhtml", "<html xmlns='http://www.w3.org/1999/xhtml' xmlns:epub='http://www.idpf.org/2007/ops'><head><title>Notes</title></head><body><aside id='outside' epub:type='footnote'><p>" + text + " note.</p></aside></body></html>" );
            return book;
        } ).GetAwaiter().GetResult();
    }

    [ AvaloniaFact( DisplayName = "Previous Next change shortcuts cross files and scopes respect filters and never edit Code" ) ]
    public void PreviousNextChangeShortcutsCrossFiles()
    {
        var studio = OpenTwoChangeComparison();
        studio.ActivateBookSource( BookSide.Revision, "book.xhtml" );
        Execute( studio, "view-code" );
        var list = Find<ListBox>( studio, "StudioChanges" );
        Assert.Equal( 2, list.ItemCount );
        foreach ( var scope in new[] { "current-html", "entire-epub" } )
        {
            Pump( studio.ExecuteAsync( scope ) );
            list.SelectedIndex = - 1;
            Execute( studio, "next" );
            Assert.True( studio.State.ActivePath == "book.xhtml" && ( ( TextChange ) list.SelectedItem! ).AfterText == "mistake" );
            studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ].TextArea.Focus();
            var input = studio.Session.Project.After!.Documents.ToDictionary( d => d.Path, d => d.Serialize() );
            KeyStroke( studio, Key.Down, RawInputModifiers.Alt, PhysicalKey.ArrowDown, null );
            Pump( studio.WhenIdleAsync() );
            Assert.True( studio.State.ActivePath == "second.xhtml" && ( ( TextChange ) list.SelectedItem! ).AfterText == "twenty",
                $"{scope}: {studio.GlobalStatus.Text}; path={studio.State.ActivePath}; selected={list.SelectedIndex}; drafts={studio.Session.HasDrafts}" );
            Assert.True( studio.Views[ BookSide.Revision ].Editors[ "second.xhtml" ].IsKeyboardFocusWithin && !studio.Session.HasDrafts && input.All( p => studio.Session.Project.After.GetDocumentSource( p.Key ) == p.Value ),
                "Alt+Down edited source or lost input focus" );
            Execute( studio, "next" );
            Assert.True( studio.GlobalStatus.Text == "Last visible change", $"{scope}: {studio.GlobalStatus.Text}" );
            KeyStroke( studio, Key.Up, RawInputModifiers.Alt, PhysicalKey.ArrowUp, null );
            Pump( studio.WhenIdleAsync() );
            Assert.True( studio.State.ActivePath == "book.xhtml" && ( ( TextChange ) list.SelectedItem! ).AfterText == "mistake" );
            Execute( studio, "previous" );
            Assert.True( studio.GlobalStatus.Text == "First visible change", $"{scope}: {studio.GlobalStatus.Text}" );
        }
        Execute( studio, "reviewed" );
        Find<ComboBox>( studio, "StudioReviewFilter" ).SelectedIndex = 1;
        Dispatcher.UIThread.RunJobs();
        Assert.Equal( 1, list.ItemCount );
        list.SelectedIndex = - 1;
        Execute( studio, "next" );
        Assert.Equal( "twenty", ( ( TextChange ) list.SelectedItem! ).AfterText );
        Find<TextBox>( studio, "StudioChangeSearch" ).Text = "missing query";
        Dispatcher.UIThread.RunJobs();
        Assert.True( list.ItemCount == 0 && studio.Commands[ "next" ].All( c => !c.IsEnabled ) );
        Assert.True( CommandIsDisabled( studio, "Next change" ) );
        Execute( studio, "next" );
        Assert.Contains( "No changes match", studio.GlobalStatus.Text, StringComparison.Ordinal );
    }

    [ AvaloniaFact( DisplayName = "Linked element selection maps reverse Code and Design ranges without moving typing focus" ) ]
    public void LinkedElementSelectionMapsReverseCode()
    {
        var ( studio, code ) = OpenNavigationSplitCode();
        code.TextArea.Focus();
        var start = code.Text.IndexOf( "inline anchor</span>", StringComparison.Ordinal );
        var end = start + 13;
        code.TextArea.Selection = Selection.Create( code.TextArea, end, start );
        code.CaretOffset = start;
        Dispatcher.UIThread.RunJobs();
        studio.UpdateLayout();
        var cell = studio.EditorHost.GetVisualDescendants().OfType<Grid>().Single( c => c.Tag is DocumentLocation { Side: BookSide.Revision, ElementId: "target-paragraph" } );
        var flow = cell.GetVisualAncestors().OfType<DocumentFlowPanel>().First();
        var display = cell.Children.OfType<SelectableTextBlock>().Single();
        Assert.True( flow.SelectedElementBlock == cell && code.IsKeyboardFocusWithin );
        Assert.True( display is { SelectionStart: 20, SelectionEnd: 7 } && studio.State.ViewFor( BookSide.Revision, "second.xhtml" ).Selection?.Direction == SelectionDirection.Backward );
        Assert.True( Find<TextBlock>( studio, "StudioParagraphStructure" ).Text!.Contains( "span" ) && Find<TextBlock>( studio, "StudioParagraphStructure" ).Text!.Contains( "inline-anchor" ) );
        code.Select( start + 3, 0 );
        code.CaretOffset = start + 3;
        Dispatcher.UIThread.RunJobs();
        Assert.True( display is { SelectionStart: 7, SelectionEnd: 20 } && studio.State.ViewFor( BookSide.Revision, "second.xhtml" ).Selection?.Direction == SelectionDirection.None );
        var edit = cell.Children.OfType<TextBox>().Single();
        display.IsVisible = false;
        edit.IsVisible = true;
        edit.Focus();
        edit.SelectionStart = 6;
        edit.SelectionEnd = 0;
        edit.CaretIndex = 0;
        Dispatcher.UIThread.RunJobs();
        Assert.True( edit.IsKeyboardFocusWithin && code.SelectedText == "Target" && code.CaretOffset == code.Text.IndexOf( "Target <span", StringComparison.Ordinal ) );
        var outer = code.GetVisualAncestors().OfType<ScrollViewer>().First( s => s.Content is StackPanel );
        Assert.True( outer.Offset.Y > 0, "Design selection did not navigate the whole-book source viewport" );
        var view = code.TextArea.TextView;
        var caret = view.TranslatePoint( view.GetVisualPosition( code.TextArea.Caret.Position, VisualYPosition.LineMiddle ) - view.ScrollOffset, outer )!.Value;
        Assert.True( caret.X >= 0 && caret.X <= outer.Bounds.Width && caret.Y >= 0 && caret.Y <= outer.Bounds.Height, "The mapped source caret is clipped outside its viewport" );
        SaveCapture( studio, "linked-element-selection.png" );

        Assert.True( studio.State.ViewFor( BookSide.Revision, "second.xhtml" ).Selection?.Direction == SelectionDirection.Backward && Find<TextBlock>( studio, "StudioParagraphTag" ).Text == "p" );
        Assert.True( !studio.Session.HasDrafts && studio.State.ViewFor( BookSide.Revision, "second.xhtml" ).ActiveSubview == EditorView.Design );
        Execute( studio, "view-design" );
        var designOnly = studio.EditorHost.GetVisualDescendants().OfType<TextBox>().Single( t => t is { IsVisible: true, Text: "Target inline anchor." } );
        designOnly.SelectionStart = designOnly.SelectionEnd = designOnly.CaretIndex = 10;
        Dispatcher.UIThread.RunJobs();
        Assert.True( !studio.Views.Editors.Any() && Find<TextBlock>( studio, "StudioParagraphStructure" ).Text!.Contains( "inline-anchor" ) );
    }

    [ AvaloniaFact( DisplayName = "Linked element selection refreshes valid previews and never maps an invalid draft to source" ) ]
    public void LinkedElementSelectionRefreshesValidPreviews()
    {
        var ( studio, code ) = OpenNavigationSplitCode();
        var buffer = studio.Session.Open( BookSide.Revision, "second.xhtml" );
        code.TextArea.Focus();
        code.Text = code.Text.Replace( "Target <span", "Draft target <span" );
        code.CaretOffset = code.Text.IndexOf( "Draft target", StringComparison.Ordinal ) + 2;
        Settle( studio );
        var target = studio.EditorHost.GetVisualDescendants().OfType<Grid>().Single( c => c.Tag is DocumentLocation { Side: BookSide.Revision, ElementId: "target-paragraph" } );
        Assert.True( target.GetVisualAncestors().OfType<DocumentFlowPanel>().First().SelectedElementBlock == target && code.IsKeyboardFocusWithin && buffer is { Modified: true, Error: null } );
        Assert.DoesNotContain( "Draft target", studio.Session.Project.After!.GetDocumentSource( "second.xhtml" ), StringComparison.Ordinal );
        code.Text = "<html";
        code.CaretOffset = 2;
        Settle( studio );
        var caret = code.CaretOffset;
        var preview = studio.EditorHost.GetVisualDescendants().OfType<SelectableTextBlock>().Single( c => c.Tag is DocumentLocation { Side: BookSide.Revision, ElementId: "target-paragraph" } );
        preview.SelectionStart = 0;
        preview.SelectionEnd = 4;
        Dispatcher.UIThread.RunJobs();
        Assert.True( buffer is { Draft: "<html", Error: not null } && code.Text == "<html" && code.CaretOffset == caret );
    }

    [ AvaloniaFact( DisplayName = "Linked element selection supports a read-only original without changing either book" ) ]
    public void LinkedElementSelectionSupportsReadOnlyOriginal()
    {
        var studio = OpenBooks( NavigationBook(), NavigationBook() );
        Execute( studio, "sync-manual" );
        var before = studio.Session.Project.Before!.Resources.ToDictionary( p => p.Key, p => p.Value.ToArray() );
        var code = PlaceCodeCaret( studio, BookSide.Original, "second.xhtml", "inline anchor</span>", 3, "view-split" );
        var display = studio.EditorHost.GetVisualDescendants().OfType<SelectableTextBlock>().Single( c => c.Tag is DocumentLocation { Side: BookSide.Original, ElementId: "target-paragraph" } );
        Assert.True( code.IsReadOnly && display.GetVisualAncestors().OfType<DocumentFlowPanel>().First().SelectedElementBlock == display );
        display.SelectionStart = display.SelectionEnd = 0;
        display.SelectionStart = 7;
        display.SelectionEnd = 20;
        Dispatcher.UIThread.RunJobs();
        Assert.True( code is { SelectedText: "inline anchor", IsReadOnly: true } );
        Assert.True( !studio.Session.HasDrafts && before.All( p => studio.Session.Project.Before.Resources[ p.Key ].SequenceEqual( p.Value ) ) );
    }

    [ AvaloniaFact( DisplayName = "Split scrolling follows semantic positions in both directions without moving selection or focus" ) ]
    public void SplitScrollingFollowsSemanticPositionsInBothDirections()
    {
        var ( studio, code ) = OpenNavigationHtmlAtFirstParagraph( "view-split" );
        var caret = code.CaretOffset;
        var selection = code.SelectionLength;
        foreach ( var flowName in new[] { "pages", "continuous" } )
        {
            Pump( studio.ExecuteAsync( flowName ) );
            code = studio.Views[ BookSide.Revision ].Editors[ "second.xhtml" ];
            code.TextArea.Focus();
            Settle( studio );
            var scroll = DesignScrollOf( studio, "target-paragraph" );
            var line = code.Document.GetLineByOffset( code.Text.IndexOf( "Paragraph 15:", StringComparison.Ordinal ) ).LineNumber;
            ScrollSource( code, ( line - 1 ) * code.TextArea.TextView.DefaultLineHeight );
            studio.UpdateLayout();
            Dispatcher.UIThread.RunJobs();
            Assert.True( scroll.Offset.Y > 0 && studio.State.ViewFor( BookSide.Revision, "second.xhtml" ).DesignReading?.Location.BlockIndex == studio.State.ViewFor( BookSide.Revision, "second.xhtml" ).CodeReading?.Location.BlockIndex,
                $"{flowName}: y={scroll.Offset.Y}, code={studio.State.ViewFor( BookSide.Revision, "second.xhtml" ).CodeReading}, design={studio.State.ViewFor( BookSide.Revision, "second.xhtml" ).DesignReading}, mode={studio.State.ViewFor( BookSide.Revision, "second.xhtml" ).ActiveSubview}, offset={code.VerticalOffset}/{code.TextArea.TextView.ScrollOffset.Y}, bounds={code.Bounds}, lines={code.Document.LineCount}, same={ReferenceEquals( code, studio.Views[ BookSide.Revision ].Editors[ "second.xhtml" ] )}, height={code.TextArea.TextView.DefaultLineHeight}" );
            Assert.True( code.IsKeyboardFocusWithin && code.CaretOffset == caret && code.SelectionLength == selection && !studio.Session.HasDrafts );
            ScrollSecondDesignTo( studio, scroll, "Paragraph 25:" );
            var mapped = code.TextArea.TextView.GetVisualPosition( new TextViewPosition( code.Document.GetLineByOffset( code.Text.IndexOf( "Paragraph 25:", StringComparison.Ordinal ) ).LineNumber, 1 ), VisualYPosition.LineMiddle ) - code.TextArea.TextView.ScrollOffset;
            Assert.True( code.VerticalOffset > 0 && mapped.Y >= 0 && mapped.Y <= code.TextArea.TextView.Bounds.Height, "The semantic target is outside the source viewport" );
            Assert.True( code.CaretOffset == caret && code.IsKeyboardFocusWithin && code.SelectionLength == selection );
            var y = scroll.Offset.Y;
            var sourceY = code.VerticalOffset;
            for ( var i = 0; i < 4; i ++ )
            {
                studio.UpdateLayout();
                Dispatcher.UIThread.RunJobs();
            }
            Assert.True( Math.Abs( scroll.Offset.Y - y ) < 1 && Math.Abs( code.VerticalOffset - sourceY ) < 1, "Split scrolling oscillated after layout callbacks" );
        }
    }

    [ AvaloniaFact( DisplayName = "Split scrolling can stay independent across view rebuild and project reopen without losing a draft" ) ]
    public void SplitScrollingCanStayIndependentAcrossViewRebuild()
    {
        var studio = OpenRevision( NavigationBook() );
        Execute( studio, "current-html" );
        studio.ActivateBookSource( BookSide.Revision, "second.xhtml" );
        Execute( studio, "view-split", "split-scroll-link" );
        Assert.True( !studio.State.IsSplitScrollLinked( BookSide.Revision ) && CommandMenuItems( studio, "split-scroll-link" ).All( item => !item.IsChecked ) );
        var code = studio.Views[ BookSide.Revision ].Editors[ "second.xhtml" ];
        code.TextArea.Focus();
        var buffer = studio.Session.Open( BookSide.Revision, "second.xhtml" );
        studio.Session.UpdateDraft( buffer, buffer.Draft.Replace( "Paragraph 1:", "Pending paragraph 1:" ) );
        Settle( studio );
        var scroll = DesignScrollOf( studio, "target-paragraph" );
        var initial = scroll.Offset.Y;
        ScrollSource( code, code.TextArea.TextView.DefaultLineHeight * 15 );
        studio.UpdateLayout();
        Dispatcher.UIThread.RunJobs();
        Assert.True( Math.Abs( scroll.Offset.Y - initial ) < 1 );
        ScrollSecondDesignTo( studio, scroll, "Paragraph 25:" );
        var y = scroll.Offset.Y;
        var sourceY = code.VerticalOffset;
        Pump( studio.RefreshLiveAsync() );
        code = studio.Views[ BookSide.Revision ].Editors[ "second.xhtml" ];
        scroll = studio.EditorHost.GetVisualDescendants().OfType<DocumentFlowPanel>().Single().GetVisualAncestors().OfType<ScrollViewer>().First();
        Assert.True( Math.Abs( code.VerticalOffset - sourceY ) < 2 && Math.Abs( scroll.Offset.Y - y ) < 2 && buffer.Modified && buffer.Draft.Contains( "Pending paragraph 1:" ) );
        Execute( studio, "split-scroll-link" );
        Assert.True( Math.Abs( code.VerticalOffset - sourceY ) < 2 && Math.Abs( scroll.Offset.Y - y ) < 2, "Enabling linkage jumped before navigation" );
        Execute( studio, "split-scroll-link" );
        var path = Path.Combine( TempDirectory, "independent-split.bookproof" );
        Pump( studio.SaveProjectToAsync( path ) );
        var loaded = OpenStudio( "edit" );
        Pump( loaded.LoadProjectLiveAsync( path ) );
        var restored = loaded.Views[ BookSide.Revision ].Editors[ "second.xhtml" ];
        var restoredScroll = loaded.EditorHost.GetVisualDescendants().OfType<DocumentFlowPanel>().Single().GetVisualAncestors().OfType<ScrollViewer>().First();
        Assert.True( !loaded.State.IsSplitScrollLinked( BookSide.Revision ) && Math.Abs( restored.VerticalOffset - sourceY ) < 2 && Math.Abs( restoredScroll.Offset.Y - y ) < 2 );
        loaded.CloseTestSession();
    }

    [ AvaloniaFact( DisplayName = "Split scrolling spans resources while retaining Split presentation and cannot follow invalid Code" ) ]
    public void SplitScrollingSpansResources()
    {
        var ( studio, code ) = OpenNavigationRevisionView( "view-split", "second.xhtml" );
        code.TextArea.Focus();
        Assert.True( studio.State is { Editor: EditorView.Split, ActivePath: "second.xhtml" },
            $"Actual {studio.State.Editor}/{studio.State.ActivePath}; focus={code.IsKeyboardFocusWithin}; document={studio.State.ViewFor( BookSide.Revision, "second.xhtml" ).Editor}" );
        var outer = code.GetVisualAncestors().OfType<ScrollViewer>().First( s => s.Content is StackPanel );
        var scroll = DesignScrollOf( studio, "target-paragraph" );
        outer.Offset = new( 0, code.TranslatePoint( default, ( Control ) outer.Content! )!.Value.Y + code.TextArea.TextView.DefaultLineHeight * 22 );
        studio.UpdateLayout();
        Dispatcher.UIThread.RunJobs();
        Assert.True( studio.State.DesignReadingResources[ BookSide.Revision ] == "second.xhtml" && scroll.Offset.Y > 0 && code.IsKeyboardFocusWithin );
        code.Text = "<html";
        Settle( studio );
        scroll = studio.EditorHost.GetVisualDescendants().OfType<DocumentFlowPanel>().Single().GetVisualAncestors().OfType<ScrollViewer>().First();
        var before = scroll.Offset.Y;
        outer.Offset = default;
        studio.UpdateLayout();
        Dispatcher.UIThread.RunJobs();
        Assert.True( code.Text == "<html" && studio.Session.Open( BookSide.Revision, "second.xhtml" ).Error is not null && Math.Abs( scroll.Offset.Y - before ) < 1 );
    }

    [ AvaloniaFact( DisplayName = "Split scrolling preferences remain independent per source with read-only originals" ) ]
    public void SplitScrollingPreferencesRemainIndependentPerSource()
    {
        var studio = OpenBooks( NavigationBook(), NavigationBook() );
        Execute( studio, "sync-manual", "current-html" );
        studio.ActivateBookSource( BookSide.Original, "second.xhtml" );
        Execute( studio, "view-split" );
        studio.ActivateBookSource( BookSide.Revision, "second.xhtml" );
        Execute( studio, "view-split" );
        var original = studio.Views[ BookSide.Original ].Editors[ "second.xhtml" ];
        var revision = studio.Views[ BookSide.Revision ].Editors[ "second.xhtml" ];
        var originalFlow = DesignFlowOf( studio, BookSide.Original );
        var originalScroll = originalFlow.GetVisualAncestors().OfType<ScrollViewer>().First();
        original.TextArea.Focus();
        Execute( studio, "split-scroll-link" );
        var start = originalScroll.Offset.Y;
        ScrollSource( original, original.TextArea.TextView.DefaultLineHeight * 15 );
        studio.UpdateLayout();
        Dispatcher.UIThread.RunJobs();
        Assert.True( original.IsReadOnly && ( studio.Views[ BookSide.Original ].CodeScroll?.Offset.Y ?? original.VerticalOffset ) > 0 && Math.Abs( originalScroll.Offset.Y - start ) < 1 && !studio.State.IsSplitScrollLinked( BookSide.Original ) );
        var originalY = studio.Views[ BookSide.Original ].CodeScroll?.Offset.Y ?? original.VerticalOffset;
        revision.TextArea.Focus();
        Settle( studio );
        Assert.True( studio.State.IsSplitScrollLinked( BookSide.Revision ) && CommandMenuItems( studio, "split-scroll-link" ).All( item => item.IsChecked ) );
        ScrollSource( revision, revision.TextArea.TextView.DefaultLineHeight * 15 );
        studio.UpdateLayout();
        Dispatcher.UIThread.RunJobs();
        var revised = DesignFlowOf( studio, BookSide.Revision );
        Assert.True( revised.GetVisualAncestors().OfType<ScrollViewer>().First().Offset.Y > 0 && Math.Abs( ( studio.Views[ BookSide.Original ].CodeScroll?.Offset.Y ?? original.VerticalOffset ) - originalY ) < 1 && Math.Abs( originalScroll.Offset.Y - start ) < 1 && !studio.Session.HasDrafts );
    }

    /// <summary>Shows Design for second.xhtml and scrolls its pane to the editable paragraph that starts with <paramref name="prefix"/>.</summary>
    private static void ScrollSecondDesignTo( StudioWindow studio, ScrollViewer scroll, string prefix )
    {
        studio.State.ViewFor( BookSide.Revision, "second.xhtml" ).ActiveSubview = EditorView.Design;
        var candidate = studio.EditorHost.GetVisualDescendants().OfType<Grid>().First( c => c.Tag is DocumentLocation { Path: "second.xhtml" } && c.Children.OfType<TextBox>().Any( t => t.Text?.StartsWith( prefix, StringComparison.Ordinal ) == true ) );
        scroll.Offset = new( 0, candidate.TranslatePoint( default, ( Control ) scroll.Content! )!.Value.Y );
        studio.UpdateLayout();
        Dispatcher.UIThread.RunJobs();
    }

    /// <summary>
    /// Selects the first change in the Changes list again, as a reader does, and waits for its navigation. Four selected
    /// change checks shared these steps once their waits became the idle wait (TD-87, #640).
    /// </summary>
    private static void SelectFirstChange( StudioWindow studio )
    {
        var list = Find<ListBox>( studio, "StudioChanges" );
        list.SelectedIndex = - 1;
        list.SelectedIndex = 0;
        Dispatcher.UIThread.RunJobs();
        Pump( studio.WhenIdleAsync() );
    }

    private static double SourceScrollY( TextEditor editor )
    {
        var ( scroll, origin, outer ) = SourceViewport( editor );
        return scroll.Offset.Y - origin + ( outer ? editor.VerticalOffset : 0 );
    }
}
