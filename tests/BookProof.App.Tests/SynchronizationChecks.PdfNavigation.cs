using System.Text;
using Avalonia.Automation;
using Avalonia.Media.Imaging;
using TextEditor = AvaloniaEdit.TextEditor;

namespace Vipl.BookProof.App.Tests;

public sealed partial class SynchronizationChecks
{
    // Shared by the position status and split scrolling checks: the navigation book with the current HTML document chosen and the
    // Code caret before its first numbered paragraph, queued UI work left for the check to run. Same gate and owner request as above.
    private ( StudioWindow Studio, TextEditor Code ) OpenNavigationHtmlAtFirstParagraph( string view = "view-code" )
    {
        var studio = OpenRevision( NavigationBook() );
        Execute( studio, "current-html" );
        return ( studio, FocusCodeAt( studio, BookSide.Revision, "second.xhtml", "Paragraph 1:", 0, view ) );
    }

    /// <summary>The scroll viewer of the scan page shown in the studio.</summary>
    private static ScrollViewer PdfViewport( StudioWindow studio ) => studio.EditorHost.GetVisualDescendants()
        .OfType<ScrollViewer>()
        .Single( s => s.Content is Image );

    /// <summary>Presses the left button at a point, drags by a vector, releases there and lays the window out again.</summary>
    private static void DragLeftButton( StudioWindow studio, Point from, Vector by )
    {
        studio.MouseDown( from, MouseButton.Left );
        studio.MouseMove( from + by );
        studio.MouseUp( from + by, MouseButton.Left );
        Dispatcher.UIThread.RunJobs();
        studio.UpdateLayout();
    }

    /// <summary>Whether the pane weights are the expected ones.</summary>
    private static bool SameWeights( IEnumerable<double> actual, IEnumerable<double> expected ) => actual.Zip( expected ).All( p => Math.Abs( p.First - p.Second ) < 1e-9 );

    /// <summary>Focuses the scan and returns the position status it reports.</summary>
    private static string PdfPositionStatus( StudioWindow studio )
    {
        studio.PdfPages.ActivatePdfSource();
        Settle( studio );
        return studio.PositionStatus.Text!;
    }

    [ AvaloniaFact( DisplayName = "Position status distinguishes printed labels editor sheets physical PDF and paragraph context" ) ]
    public void PositionStatusSeparatesLabelsSheetsAndPdf()
    {
        var studio = StartupDemo();
        Execute( studio, "three-way", "sync-manual" );
        var tree = Find<TreeView>( studio, "StudioBookTree" );
        SelectTreeHeading( tree, location => location is { Side: BookSide.Revision, ElementId: "page3" } );
        Settle( studio );
        var status = studio.PositionStatus.Text!;
        Assert.True( status.Contains( "EPUB p. 3" ) && status.Contains( "PDF page 2/3" ) && status.Contains( "¶5" ) && status.Contains( "Editor sheet" ), status );
        Assert.Contains( "book.xhtml", AutomationProperties.GetHelpText( studio.PositionStatus ), StringComparison.Ordinal );
        Execute( studio, "continuous" );
        Settle( studio );
        Assert.DoesNotContain( "Editor sheet", studio.PositionStatus.Text, StringComparison.Ordinal );
        Assert.True( studio.Session.Project.PdfPage == 2 && !studio.Session.HasDrafts );
        SaveCapture( studio, "source-position-numbering.png" );
    }

    [ AvaloniaFact( DisplayName = "Position status uses calibrated roman labels and refuses ambiguous or missing inverse pages" ) ]
    public void PositionStatusUsesCalibratedRomanLabels()
    {
        var studio = OpenRomanBooks();
        AnchorRomanPdfPage( studio );
        var status = PdfPositionStatus( studio );
        Assert.True( status.Contains( "PDF page 2/3" ) && status.Contains( "EPUB p. ii" ) && status.Contains( "¶3" ), status );
        CalibrateFirstRomanPageToo( studio );
        status = PdfPositionStatus( studio );
        Assert.True( status.Contains( "ambiguous" ) && !status.Contains( "¶" ) );
        UnmapRomanPdfPages( studio );
        status = PdfPositionStatus( studio );
        Assert.True( status.Contains( "unmapped" ) && status.Contains( "PDF page 2/3" ) && studio.Session.Project.PdfPage == 2 );
    }

    [ AvaloniaFact( DisplayName = "Position status follows reading separately from the caret and never describes invalid Code as a known page" ) ]
    public void PositionStatusFollowsReadingSeparatelyFromCaret()
    {
        var ( studio, code ) = OpenNavigationHtmlAtFirstParagraph();
        Settle( studio );
        var caret = code.CaretOffset;
        Assert.True( studio.PositionStatus.Text!.Contains( "¶3" ) && studio.PositionStatus.Text.Contains( "EPUB p. 3" ), studio.PositionStatus.Text! );
        ScrollSource( code, code.TextArea.TextView.DefaultLineHeight * 17 );
        studio.UpdateLayout();
        Dispatcher.UIThread.RunJobs();
        Settle( studio );
        Assert.True( studio.PositionStatus.Text!.Contains( "Reading ¶17" ) && code.CaretOffset == caret && studio.SourcePositionStatus.Text!.Contains( "Source 4:" ), studio.PositionStatus.Text! );
        code.Text = "<html";
        Settle( studio );
        Assert.True( studio.PositionStatus.Text!.Contains( "unavailable" ) && studio.PositionStatus.Text.Contains( "invalid Code" ), studio.PositionStatus.Text! );
    }

    // Issue #125 (FLOW-07): editor page numbers, printed EPUB page labels and PDF page indices stay distinct in
    // status and navigation; this protects printed Roman pages that have no IDs.
    [ AvaloniaFact( DisplayName = "Printed EPUB navigation identifies roman pages without IDs separately from editor sheets" ) ]
    public void NavigationIdentifiesRomanPagesWithoutIds()
    {
        var studio = OpenStudio();
        const string source = "<html><head><title>Printed</title></head><body><h1>Printed pages</h1><p><span role='doc-pagebreak' aria-label='vii'></span>Printed text.</p></body></html>";
        LoadOriginalSource( studio, "printed.html", source );
        foreach ( var flow in new[] { "pages", "continuous" } )
        {
            Pump( studio.ExecuteAsync( flow ) );
            var tree = Find<TreeView>( studio, "StudioBookTree" );
            var page = TreeNodes( tree ).Single( n => n.Header is "EPUB page vii" );
            Assert.Contains( "EPUB page vii", AutomationProperties.GetName( page ), StringComparison.Ordinal );
            tree.SelectedItem = page;
            Dispatcher.UIThread.RunJobs();
            Settle( studio );
            Assert.True( studio.PositionStatus.Text!.Contains( "EPUB p. vii" ), studio.PositionStatus.Text! );
            Assert.True( studio.PositionStatus.Text.Contains( "Editor sheet" ) == ( flow == "pages" ) );
        }
        Assert.True( !studio.Session.HasDrafts && studio.Session.Project.Before!.Resources[ "printed.html" ].SequenceEqual( Encoding.UTF8.GetBytes( source ) ) );
    }

    [ AvaloniaFact( DisplayName = "Three-source semantic navigation retains independent zoom and distinct paragraph geometry" ) ]
    public void ThreeSourceSemanticNavigationRetainsIndependentZoom()
    {
        var studio = StartupDemo();
        Execute( studio, "three-way", "sync-manual", "sync-all" );
        var project = ProjectBytes.Capture( studio );
        studio.ActivateBookSource( BookSide.Original, "original.html" );
        studio.ZoomSlider.Value = 125;
        Dispatcher.UIThread.RunJobs();
        studio.ActivateBookSource( BookSide.Revision, "book.xhtml" );
        studio.ZoomSlider.Value = 175;
        Dispatcher.UIThread.RunJobs();
        studio.PdfPages.ActivatePdfSource();
        studio.ZoomSlider.Value = 200;
        Dispatcher.UIThread.RunJobs();
        studio.ActivateBookSource( BookSide.Revision, "book.xhtml" );
        foreach ( var flow in new[] { "pages", "continuous" } )
        {
            foreach ( var mode in new[] { "sync-manual", "sync-locked" } )
            {
                Pump( studio.ExecuteAsync( mode ) );
                Pump( studio.ExecuteAsync( flow ) );
                var tree = Find<TreeView>( studio, "StudioBookTree" );
                tree.SelectedItem = null;
                SelectTreeHeading( tree, location => location is { Side: BookSide.Revision, ElementId: "page3" } );
                if ( mode == "sync-manual" )
                {
                    Execute( studio, "sync-now" );
                }
                else
                {
                    Pump( studio.WhenIdleAsync() );
                }

                Settle( studio );
                Assert.True( studio.Session.Project.PdfPage == 3,
                    $"{flow}/{mode}: PDF {studio.Session.Project.PdfPage}; {studio.GlobalStatus.Text}; active={studio.State.ActiveSide}/{studio.State.PdfFocused}; position={studio.State.ViewFor( BookSide.Revision, "book.xhtml" ).Position}; reading={studio.State.ViewFor( BookSide.Revision, "book.xhtml" ).Reading}" );
                Assert.True( studio.State.ViewFor( BookSide.Original, "original.html" ).Position is { BlockIndex: 5 } && studio.State.ViewFor( BookSide.Revision, "book.xhtml" ).Position is { ElementId: "page3" } && studio.StyleSelection is { Index: 4 },
                    studio.GlobalStatus.Text! );
                Assert.True( studio.State.ViewFor( BookSide.Original, "original.html" ).Zoom == 1.25 && studio.State.ViewFor( BookSide.Revision, "book.xhtml" ).Zoom == 1.75 && studio.State.PdfView.Zoom == 2 );
                Assert.True( studio.State is { ActiveSide: BookSide.Revision, PdfFocused: false } && studio.PositionStatus.Text!.Contains( "EPUB p. 3" ) && studio.PositionStatus.Text.Contains( "PDF page 3/3" ) );
            }
        }

        Assert.True( project.Preserved( studio, ProjectPart.Original | ProjectPart.Revision | ProjectPart.Pdf ) && !studio.Session.HasDrafts );
    }

    [ AvaloniaFact( DisplayName = "PDF anchor manager selects adjusts removes and reopens piecewise calibration without moving source views" ) ]
    public void PdfAnchorManagerSelectsAdjustsRemoves()
    {
        var ( studio, buffer, code ) = StartupThreeWayRevision( "view-code", "focus-pdf-alignment" );
        code.CaretOffset = 80;
        var draft = ReplaceDemoError( studio, buffer, "Calibration draft" );
        var project = ProjectBytes.Capture( studio );
        var markers = Find<ComboBox>( studio, "StudioPdfMarkers" );
        var anchors = Find<ListBox>( studio, "StudioPdfAnchors" );
        var details = Find<TextBlock>( studio, "StudioPdfMapping" );
        var page = studio.Session.Project.PdfPage;
        var position = studio.State.ViewFor( BookSide.Revision, "book.xhtml" ).Position;
        Execute( studio, "sync-locked" );
        markers.SelectedIndex = 1;
        Dispatcher.UIThread.RunJobs();
        Assert.True( studio.Session.Project.PdfPage == page && ReferenceEquals( code, studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ] ) && studio.State.ViewFor( BookSide.Revision, "book.xhtml" ).Position == position );
        Execute( studio, "sync-manual" );
        AnchorPdfPage( studio, 1 );
        CheckOnlyAnchor( new( "original.html#page1", 1 ) );
        AnchorPdfPage( studio, 2 );
        Assert.True( studio.Session.Project.PageMapping.Anchors is [ { PdfPage: 2 } ] );
        markers.SelectedIndex = 3;
        Dispatcher.UIThread.RunJobs();
        Assert.True( details.Text!.Contains( "Physical PDF page 4" ) && details.Text.Contains( "outside the loaded PDF" ) && details.Text.Contains( "Numeric label difference" ) && details.Text.Contains( "original.html#page1" ) );
        AnchorPdfPage( studio, 3 );
        Assert.True( anchors.ItemCount == 2 && details.Text!.Contains( "Direct calibrated anchor" ) && studio.Session.Project.PdfPage == 3 );
        anchors.SelectedIndex = 0;
        Dispatcher.UIThread.RunJobs();
        Assert.True( studio.Session.Project.PdfPage == 3 && markers.SelectedIndex == 1 );
        Execute( studio, "remove-anchor" );
        Assert.True( anchors.ItemCount == 1 && studio.Session.Project.PageMapping.Anchors.Single().MarkerKey == "original.html#page3" );
        Assert.True( details.Text!.Contains( "fallback offset" ) && details.Text.Contains( "Physical PDF page 1" ) && studio.Session.Project.PdfPage == 3 );
        Assert.True( buffer.Draft == draft && buffer.Modified && code.CaretOffset == 80 && project.Preserved( studio, ProjectPart.Original | ProjectPart.Pdf ) );
        ReopenProject( studio, "anchor-manager.bookproof" );
        markers = Find<ComboBox>( studio, "StudioPdfMarkers" );
        markers.SelectedIndex = 3;
        Dispatcher.UIThread.RunJobs();
        CheckOnlyAnchor( new( "original.html#page3", 3 ) );
        if ( Environment.GetEnvironmentVariable( "BOOKPROOF_CAPTURE_DIR" ) is not { Length: > 0 } captures )
            return;

        Directory.CreateDirectory( captures );
        Execute( studio, "focus-pdf-alignment" );
        studio.UpdateLayout();
        studio.CaptureRenderedFrame()?.Save( Path.Combine( captures, "pdf-anchor-manager.png" ), PngBitmapEncoderOptions.Default );
        return;

        void CheckOnlyAnchor( PageCalibration expected )
        {
            Assert.Equal( expected, studio.Session.Project.PageMapping.Anchors.Single() );
            Assert.Contains( "Direct calibrated anchor", details.Text, StringComparison.Ordinal );
        }
    }

    [ AvaloniaFact( DisplayName = "PDF anchor manager explains missing identities removes orphan anchors and uses the current original caret" ) ]
    public void PdfAnchorManagerRemovesOrphanAnchors()
    {
        var studio = StartupDemo();
        Execute( studio, "sync-manual" );
        FocusCodeAt( studio, BookSide.Original, "original.html", "Numbers matter", 3 );
        Pump( studio.PdfPages.FollowLivePdfAsync( false ) );
        var details = Find<TextBlock>( studio, "StudioPdfMapping" );
        Assert.True( details.Text!.Contains( "EPUB p. 3" ), details.Text! );
        studio.Session.Project.PageMapping.Anchors.Add( new( "missing.xhtml#lost", 2 ) );
        Pump( studio.PdfPages.FollowLivePdfAsync( false ) );
        var anchors = Find<ListBox>( studio, "StudioPdfAnchors" );
        anchors.SelectedIndex = 0;
        Dispatcher.UIThread.RunJobs();
        var page = studio.Session.Project.PdfPage;
        Assert.True( details.Text!.Contains( "Missing or ambiguous" ) && anchors.Items[ 0 ]!.ToString()!.Contains( "missing marker" ) );
        Assert.True( studio.Commands[ "set-anchor" ].All( c => !c.IsEnabled ) && studio.Commands[ "remove-anchor" ].All( c => c.IsEnabled ) );
        Execute( studio, "remove-anchor" );
        Assert.True( studio.Session.Project.PageMapping.Anchors.Count == 0 && studio.Session.Project.PdfPage == page );
        Assert.True( CommandIsDisabled( studio, "Reset PDF page anchors" ) && !studio.Session.HasDrafts );
    }

    // Issue #128 (PDF-12): hiding the PDF retains its calibration, an invalid replacement is rejected, and a new scan
    // resets the viewport. Issue #512 (TD-65): the guard lets its own CheckFailedException through by type instead of
    // matching its message.
    [ AvaloniaFact( DisplayName = "PDF lifecycle retains calibration while hidden rejects invalid replacements and resets the new scan viewport" ) ]
    public void PdfLifecycleRetainsCalibration()
    {
        var ( studio, buffer, code ) = StartupThreeWayRevision( "view-code" );
        code.CaretOffset = 90;
        var draft = ReplaceDemoError( studio, buffer, "Retained draft" );
        var project = ProjectBytes.Capture( studio );
        var mapping = studio.Session.Project.PageMapping;
        mapping.Offset = 4;
        var markers = TextProjection.Build( studio.Session.Project.Before!, new() ).Pages;
        mapping.Calibrate( markers[ 1 ], 2 );
        Execute( studio, "pdf-previous" );
        Assert.Equal( 1, studio.Session.Project.PdfPage );
        studio.PdfPages.ActivatePdfSource();
        studio.ZoomSlider.Value = 200;
        Dispatcher.UIThread.RunJobs();
        studio.UpdateLayout();
        var viewport = PdfViewport( studio );
        viewport.Offset = new( 50, 400 );
        Dispatcher.UIThread.RunJobs();
        var x = viewport.Offset.X;
        var y = viewport.Offset.Y;
        foreach ( var mode in new[] { "two-way", "mode-edit", "mode-compare", "three-way" } )
        {
            Pump( studio.ExecuteAsync( mode ) );
        }

        studio.UpdateLayout();
        viewport = PdfViewport( studio );
        Assert.True( studio.Session.Project.PdfPage == 1 && studio.State.PdfView.Zoom == 2 && Math.Abs( viewport.Offset.Y - y ) < 2 && Math.Abs( viewport.Offset.X - x ) < 2 && ReferenceEquals( mapping, studio.Session.Project.PageMapping ) && mapping is { Offset: 4, Anchors.Count: 1 } );
        var bytes = studio.Session.Project.PdfContent;
        var name = studio.Session.Project.PdfName;
        var view = studio.State.PdfView;
        try
        {
            Pump( studio.LoadLivePdfAsync( [ .. "This is not a PDF."u8 ], "broken.pdf" ) );
            throw new CheckFailedException( "Accepted an invalid PDF" );
        }
        catch ( Exception ex ) when ( ex is not CheckFailedException )
        {
        }
        Assert.True( bytes == studio.Session.Project.PdfContent && studio.Session.Project.PdfName == name && ReferenceEquals( mapping, studio.Session.Project.PageMapping ) && studio.State.PdfView == view && Math.Abs( viewport.Offset.Y - y ) < 2 );
        Pump( studio.LoadLivePdfAsync( [ .. bytes ], "replacement.pdf" ) );
        studio.UpdateLayout();
        viewport = PdfViewport( studio );
        Assert.True( studio.Session.Project is { PdfName: "replacement.pdf", PdfPage: 1, PageMapping: { Offset: 0, Anchors.Count: 0 } } );
        Assert.Contains( "calibration reset", studio.GlobalStatus.Text, StringComparison.Ordinal );
        Assert.True( studio.State.PdfView is { FitWidth: true, FitPage: false } && viewport.Offset is { X: < 1, Y: < 1 },
            $"Replacement retained stale viewport: {viewport.Offset}; saved={studio.State.PdfView.ViewportX}/{studio.State.PdfView.ViewportY}" );
        Assert.True( buffer.Draft == draft && buffer.Modified && studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ].CaretOffset == 90 && project.Preserved( studio, ProjectPart.Original | ProjectPart.Revision ) );
    }

    // #714. Cancel must stop the current page without a navigation event or a return from the native decoder.
    [ AvaloniaFact( DisplayName = "Stopping a blocked PDF page offers retry without showing the previous page" ) ]
    public void CancelBlockedPdfPage()
    {
        var ( studio, _, _ ) = StartupThreeWayRevision( "view-code" );
        using var gate = new ManualResetEventSlim();
        var entered = new TaskCompletionSource( TaskCreationOptions.RunContinuationsAsynchronously );
        var pages = studio.PdfPages;
        pages.Renderer.Dispose();
        pages.Renderer = new( studio.Options.Pdf, ( _, page ) =>
        {
            entered.TrySetResult();
            gate.Wait();
            return PdfPng( 20 + page );
        } );
        pages.Renderer.Bind( studio.Session.Project.PdfContent );
        try
        {
            // The demo opens at page 2; only another page asks the decoder for anything.
            studio.EditorHost.GetVisualDescendants().OfType<NumericUpDown>().Single().Value = 3;
            Pump( entered.Task );
            Assert.True( studio.Work.Cancel( WorkKind.RenderingPdf ) );
            Pump( pages.PdfRenderTask );
            var image = studio.EditorHost.GetVisualDescendants().OfType<Image>().Single( item => item.Source is not null );
            Assert.False( pages.Scan.Rendering );
            Assert.Null( pages.Scan.RenderError );
            Assert.False( image.IsVisible );
            Assert.True( pages.Scan.CanRetry );
        }
        finally
        {
            gate.Set();
        }

        Execute( studio, "pdf-retry" );
        Assert.True( studio.EditorHost.GetVisualDescendants().OfType<Image>().Single( item => item.Source is not null ).IsVisible );
        Assert.Equal( 3, pages.Scan.RenderedPage );
        Assert.False( pages.Scan.CanRetry );
    }

    [ AvaloniaFact( DisplayName = "Slow PDF rendering keeps Code editable rejects stale pages and offers a page-specific retry" ) ]
    public void SlowPdfRenderingKeepsCodeEditable()
    {
        var ( studio, _, code ) = StartupThreeWayRevision( "view-code" );
        using var gate = new ManualResetEventSlim();
        var entered = new TaskCompletionSource( TaskCreationOptions.RunContinuationsAsynchronously );
        var attempts = 0;
        var onUi = 0;
        studio.PdfPages.Renderer.Dispose();
        studio.PdfPages.Renderer = new( studio.Options.Pdf,
            ( _, page ) =>
                {
                    if ( Dispatcher.UIThread.CheckAccess() )
                    {
                        Interlocked.Exchange( ref onUi, 1 );
                    }

                    switch ( page )
                    {
                        case 3:
                            entered.TrySetResult();
                            gate.Wait();
                            break;
                        case 2 when Interlocked.Increment( ref attempts ) == 1:
                            throw new InvalidDataException( "Simulated page decode failure" );
                    }

                    return PdfPng( 20 + page );
                } );
        studio.PdfPages.Renderer.Bind( studio.Session.Project.PdfContent );
        var input = studio.EditorHost.GetVisualDescendants().OfType<NumericUpDown>().Single();
        input.Value = 3;
        Dispatcher.UIThread.RunJobs();
        var delayed = studio.PdfPages.PdfRenderTask;
        Pump( entered.Task );
        var image = studio.EditorHost.GetVisualDescendants().OfType<Image>().Single( i => i.Source is not null );
        Assert.True( !image.IsVisible && studio.EditorHost.GetVisualDescendants().OfType<TextBlock>().Any( t => t is { IsVisible: true, Text: "Rendering PDF page 3…" } ) );
        code.Text += "\n<!-- Editable while the scan renders -->";
        code.TextArea.Focus();
        code.CaretOffset = 30;
        Assert.True( studio.Session.Open( BookSide.Revision, "book.xhtml" ).Modified && code.Text.Contains( "Editable while" ) && !delayed.IsCompleted && onUi == 0 );
        input.Value = 1;
        Dispatcher.UIThread.RunJobs();
        Pump( studio.PdfPages.PdfRenderTask );
        Assert.True( image.IsVisible && ( ( Bitmap ) image.Source! ).PixelSize.Width == 21 );
        gate.Set();
        Pump( delayed );
        Assert.True( studio.Session.Project.PdfPage == 1 && ( ( Bitmap ) image.Source! ).PixelSize.Width == 21 && code.CaretOffset == 30 );
        input.Value = 2;
        Dispatcher.UIThread.RunJobs();
        try
        {
            Pump( studio.PdfPages.PdfRenderTask );
        }
        catch ( InvalidDataException )
        {
        }
        Assert.True( !image.IsVisible && studio.EditorHost.GetVisualDescendants().OfType<TextBlock>().Any( t => t.IsVisible && t.Text!.Contains( "PDF page 2 could not be rendered" ) ) );
        Assert.True( studio.EditorHost.GetVisualDescendants().OfType<Button>().Single( button => studio.Commands[ "pdf-retry" ].Contains( button ) ).IsVisible );
        Execute( studio, "pdf-retry" );
        Assert.True( image.IsVisible && ( ( Bitmap ) image.Source! ).PixelSize.Width == 22 && attempts == 2 && ReferenceEquals( code, studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ] ) );
    }

    [ AvaloniaFact( DisplayName = "Three-source columns resize by keyboard and mouse while Inspector collapse retains live drafts" ) ]
    public void ThreeSourceColumnsResizeByKeyboard()
    {
        var ( studio, _, _ ) = StartupThreeWayRevision( "view-code" );
        studio.UpdateLayout();
        var source = studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ];
        source.Text = source.Text.Replace( "OCR error", "Column draft" );
        source.Select( 12, 7 );
        source.CaretOffset = 19;
        var buffer = studio.Session.Open( BookSide.Revision, "book.xhtml" );
        var draft = buffer.Draft;
        var pdf = studio.Session.Project.PdfContent;
        var original = studio.Session.Project.Before!.OriginalContent.ToArray();
        var columns = ( Grid ) studio.EditorHost.Content!;
        var dividers = columns.Children.OfType<GridSplitter>().ToArray();
        var start = columns.ColumnDefinitions[ 0 ].ActualWidth;
        Execute( studio, "focus-source-divider" );
        Assert.True( dividers[ 0 ].IsFocused );
        KeyStroke( studio, Key.Right, RawInputModifiers.None, PhysicalKey.ArrowRight, null );
        studio.UpdateLayout();
        Assert.True( columns.ColumnDefinitions[ 0 ].ActualWidth > start + 10 && studio.State.ThreeWayPaneWeights[ 0 ] > 1d / 3 );
        // The synchronization control occupies the middle of the divider; the divider is dragged above it.
        var point = dividers[ 0 ].TranslatePoint( new Point( 2, dividers[ 0 ].Bounds.Height / 4 ), studio )!.Value;
        DragLeftButton( studio, point, new( - 36, 0 ) );
        Assert.True( columns.ColumnDefinitions[ 0 ].ActualWidth < start && buffer.Draft == draft && source is { CaretOffset: 19, SelectionLength: 7 } );
        dividers[ 1 ].Focus();
        KeyStroke( studio, Key.Home, RawInputModifiers.None, PhysicalKey.Home, null );
        studio.UpdateLayout();
        Assert.True( studio.State.ThreeWayPaneWeights.All( v => Math.Abs( v - 1d / 3 ) < 1e-9 ) && Math.Abs( columns.ColumnDefinitions[ 0 ].ActualWidth - columns.ColumnDefinitions[ 4 ].ActualWidth ) < 2 );
        Assert.True( AutomationProperties.GetName( dividers[ 0 ] )!.Contains( "PDF and Original" ) && AutomationProperties.GetHelpText( dividers[ 1 ] )!.Contains( "Left/Right" ) );
        Execute( studio, "focus-inspector" );
        studio.UpdateLayout();
        Assert.True( studio.InspectorHost.IsVisible );
        ClickCommandButton( studio, "hide-inspector" );
        studio.UpdateLayout();
        Assert.True( !studio.InspectorHost.IsVisible && studio.State.InspectorHidden && ReferenceEquals( columns, studio.EditorHost.Content ) && ReferenceEquals( source, studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ] ) );
        ResizeStudio( studio, 980 );
        Assert.True( columns.ColumnDefinitions.Where( ( _, i ) => i % 2 == 0 ).All( c => c.ActualWidth >= 179 ) && !studio.LeftHost.IsVisible );
        Assert.True( buffer.Modified && buffer.Draft == draft && source.SelectionLength == 7 && pdf.SequenceEqual( studio.Session.Project.PdfContent ) && original.SequenceEqual( studio.Session.Project.Before.OriginalContent ) );
        SaveCapture( studio, "resizable-three-source-columns.png" );
    }

    [ AvaloniaFact( DisplayName = "Source column layouts remain independent through mode changes project reopen and explicit panel hiding" ) ]
    public void SourceColumnLayoutsRemainIndependent()
    {
        var studio = StartupDemo();
        Execute( studio, "sync-manual" );
        Execute( studio, "two-way" );
        Resize();
        var two = studio.State.TwoWayPaneWeights.ToArray();
        Execute( studio, "three-way" );
        Resize();
        var three = studio.State.ThreeWayPaneWeights.ToArray();
        Assert.True( two[ 0 ] > .5 && three[ 0 ] > 1d / 3 );
        Execute( studio, "focus-inspector", "hide-inspector", "continuous" );
        Assert.True( studio.State.ThreeWayPaneWeights.SequenceEqual( three ) );
        var path = Path.Combine( TempDirectory, "source-columns.bookproof" );
        Pump( studio.SaveProjectToAsync( path ) );
        Execute( studio, "balance-source-columns", "focus-inspector" );
        Pump( studio.LoadProjectLiveAsync( path ) );
        studio.UpdateLayout();
        Assert.True( studio.State.InspectorHidden && !studio.InspectorHost.IsVisible && SameWeights( studio.State.ThreeWayPaneWeights, three ) );
        Execute( studio, "two-way" );
        Assert.True( SameWeights( studio.State.TwoWayPaneWeights, two ) );
        var columns = ( Grid ) studio.EditorHost.Content!;
        Assert.True( columns.ColumnDefinitions[ 0 ].ActualWidth > columns.ColumnDefinitions[ 2 ].ActualWidth );
        Execute( studio, "mode-edit" );
        Assert.True( CommandIsDisabled( studio, "Resize source columns with keyboard" ) );
        Assert.True( studio.Commands[ "focus-source-divider" ].All( c => !c.IsEnabled ) && studio.Commands[ "balance-source-columns" ].All( c => !c.IsEnabled ) );
        Execute( studio, "mode-compare" );
        Assert.True( SameWeights( studio.State.TwoWayPaneWeights, two ) );
        Execute( studio, "focus-inspector" );
        Assert.True( !studio.State.InspectorHidden && studio.InspectorHost.IsVisible );
        return;

        void Resize()
        {
            Execute( studio, "focus-source-divider" );
            KeyStroke( studio, Key.Right, RawInputModifiers.None, PhysicalKey.ArrowRight, null );
            studio.UpdateLayout();
        }
    }

    [ AvaloniaFact( DisplayName = "Source editor groups compose independent Code Split and PDF layouts without crossing input ownership" ) ]
    public void SourceEditorGroupsComposeIndependentCodeSplit()
    {
        var studio = StartupDemo();
        Execute( studio, "three-way", "sync-manual" );
        var project = ProjectBytes.Capture( studio );
        ShowSources( studio, "original.html", "book.xhtml", "view-split" );
        studio.UpdateLayout();
        var original = studio.Views[ BookSide.Original ].Editors[ "original.html" ];
        var revision = studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ];
        revision.Text = revision.Text.Replace( "OCR error", "Grouped draft" );
        revision.Select( 12, 7 );
        revision.CaretOffset = 19;
        var buffer = studio.Session.Open( BookSide.Revision, "book.xhtml" );
        var draft = buffer.Draft;
        var groups = ( Grid ) studio.EditorHost.Content!;
        var nested = groups.GetVisualDescendants().OfType<Grid>().Single( g => g.Classes.Contains( "studio-linked-split" ) );
        var parentWeights = studio.State.ThreeWayPaneWeights.ToArray();
        var inner = nested.Children.OfType<GridSplitter>().Single();
        inner.Focus();
        KeyStroke( studio, Key.Right, RawInputModifiers.None, PhysicalKey.ArrowRight, null );
        studio.UpdateLayout();
        var ratio = studio.State.ViewFor( BookSide.Revision, "book.xhtml" ).SplitRatio;
        Assert.True( ratio > .5 && studio.State.ThreeWayPaneWeights.SequenceEqual( parentWeights ) );
        Execute( studio, "focus-source-divider" );
        KeyStroke( studio, Key.Right, RawInputModifiers.None, PhysicalKey.ArrowRight, null );
        studio.UpdateLayout();
        Assert.True( studio.State.ThreeWayPaneWeights[ 0 ] > 1d / 3 && studio.State.ViewFor( BookSide.Revision, "book.xhtml" ).SplitRatio == ratio && ReferenceEquals( original, studio.Views[ BookSide.Original ].Editors[ "original.html" ] ) && ReferenceEquals( revision, studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ] ) );
        original.TextArea.Focus();
        Dispatcher.UIThread.RunJobs();
        Assert.True( studio.State is { ActiveSide: BookSide.Original, Editor: EditorView.Code } && original.IsReadOnly );
        revision.TextArea.Focus();
        Dispatcher.UIThread.RunJobs();
        Assert.True( studio.State is { ActiveSide: BookSide.Revision, Editor: EditorView.Split } && !revision.IsReadOnly );
        studio.PdfPages.ActivatePdfSource();
        Assert.True( studio.DocumentStatus.Text!.Contains( "PDF" ) && studio.Commands[ "view-code" ].All( c => !c.IsVisible ) );
        Assert.True( buffer.Modified && buffer.Draft == draft && revision is { SelectionLength: 7, CaretOffset: 19 } && project.Preserved( studio, ProjectPart.Original | ProjectPart.Pdf ) );
        Execute( studio, "two-way" );
        Assert.True( ( ( Grid ) studio.EditorHost.Content! ).ColumnDefinitions.Count == 3 && studio.State.ViewFor( BookSide.Original, "original.html" ).Editor == EditorView.Code && studio.State.ViewFor( BookSide.Revision, "book.xhtml" ).Editor == EditorView.Split );
        Assert.True( ReferenceEquals( buffer, studio.Session.Open( BookSide.Revision, "book.xhtml" ) ) && buffer.Draft == draft && studio.State.ViewFor( BookSide.Revision, "book.xhtml" ).SplitRatio == ratio );
    }

    [ AvaloniaFact( DisplayName = "Heading ID and printed-page navigation reveals spine and auxiliary resources in every book view" ) ]
    public void HeadingIdAndPrintedPageNavigationRevealsSpine()
    {
        var book = Task.Run( async () =>
        {
            var value = NavigationBook();
            await value.ReplaceDocumentSourceAsync( "nav.xhtml", "<html xmlns='http://www.w3.org/1999/xhtml'><head><title>Appendix</title></head><body><h1 id='aux-heading'>Appendix</h1><p id='aux-text'><span role='doc-pagebreak' aria-label='iv'></span>First text. <span role='doc-pagebreak' aria-label='ix'></span>Later text.</p></body></html>" );
            return value;
        } ).GetAwaiter().GetResult();
        var bytes = Snapshot( book );
        var studio = OpenRevision( book );
        foreach ( var editor in new[] { "view-design", "view-code", "view-split" } )
        {
            var editorView = editor switch
            {
                "view-code" => EditorView.Code,
                "view-split" => EditorView.Split,
                _ => EditorView.Design
            };
            foreach ( var scope in new[] { "current-html", "entire-epub" } )
            {
                foreach ( var flow in new[] { "pages", "continuous" } )
                {
                    foreach ( var document in book.AllDocuments )
                    {
                        studio.State.ViewFor( BookSide.Revision, document.Path ).Editor = editorView;
                    }

                    studio.ActivateBookSource( BookSide.Revision, "book.xhtml" );
                    Pump( studio.ExecuteAsync( editor ) );
                    Pump( studio.ExecuteAsync( scope ) );
                    if ( editor != "view-code" )
                    {
                        Pump( studio.ExecuteAsync( flow ) );
                    }

                    foreach ( var target in new[] { "aux-heading", "aux-text", "page", "target-heading" } )
                    {
                        var tree = Find<TreeView>( studio, "StudioBookTree" );
                        tree.SelectedItem = null;
                        tree.SelectedItem = TreeNodes( tree ).Single( n => n.Tag is ExplorerHeading heading && ( target == "page" ? heading.Label == "EPUB page ix" : heading.Location.ElementId == target ) );
                        Dispatcher.UIThread.RunJobs();
                        studio.UpdateLayout();
                        Settle( studio );
                        var path = target == "target-heading" ? "second.xhtml" : "nav.xhtml";
                        Assert.True( studio.State.ActivePath == path && studio.State.Scope == ( scope == "entire-epub" ? BookViewScope.EntireEpub : BookViewScope.CurrentHtml ) && studio.State.Editor == editorView,
                            $"{editor}/{scope}/{flow}/{target}: {studio.GlobalStatus.Text}" );
                        if ( target == "page" )
                        {
                            Assert.True( studio.PositionStatus.Text!.Contains( "EPUB p. ix" ) && studio.PositionStatus.Text.Contains( "¶2" ), studio.PositionStatus.Text! );
                        }

                        if ( editor == "view-code" )
                        {
                            continue;
                        }

                        var block = studio.EditorHost.GetVisualDescendants().OfType<Grid>().First( c => c.Tag is DocumentLocation { Side: BookSide.Revision } location && location.Path == path && ( target is "page" or "aux-text" ? location.ElementId == "aux-text" : location.ElementId == target ) );
                        var scroll = block.GetVisualAncestors().OfType<ScrollViewer>().First();
                        var y = block.TranslatePoint( default, scroll )!.Value.Y;
                        Assert.True( y >= - 2 && y < scroll.Bounds.Height, $"Hidden target {target}: {y} / {scroll.Bounds.Height}" );
                    }
                }
            }
        }

        Assert.True( !studio.Session.HasDrafts && Preserved( book, bytes ) );
    }

    // Introduced by 5da3f9ee "Implement FLOW-12 complete spine and auxiliary navigation in both scopes": explicit
    // auxiliary navigation survives scope changes and a project reopen, then yields to wheel scrolling. Issue #503
    // (TD-56): the project round trip calls the shared ReopenProject, so renaming the temp folder member to
    // TempDirectory leaves no copied block.
    [ AvaloniaFact( DisplayName = "Explicit auxiliary navigation survives scope and project changes then yields to real wheel scrolling" ) ]
    public void ExplicitAuxiliaryNavigationSurvivesScope()
    {
        var ( studio, book ) = OpenEditNavigationRevision();
        foreach ( var document in book.AllDocuments )
        {
            studio.State.ViewFor( BookSide.Revision, document.Path ).Editor = EditorView.Code;
        }

        Execute( studio, "view-code", "entire-epub" );
        var tree = Find<TreeView>( studio, "StudioBookTree" );
        SelectTreeHeading( tree, BookSide.Revision, "nav.xhtml", "toc-heading" );
        Settle( studio );
        Assert.True( studio.State.ActivePath == "nav.xhtml" && !studio.PositionStatus.Text!.Contains( "Reading" ), studio.PositionStatus.Text! );
        Execute( studio, "current-html" );
        Assert.Equal( "nav.xhtml", studio.State.ActivePath );
        Execute( studio, "entire-epub" );
        ReopenProject( studio, "auxiliary-navigation.bookproof" );
        studio.UpdateLayout();
        Assert.True( studio.State is { Scope: BookViewScope.EntireEpub, ActivePath: "nav.xhtml" } && studio.Views[ BookSide.Revision ].Editors.ContainsKey( "nav.xhtml" ) );
        var auxiliary = studio.Views[ BookSide.Revision ].Editors[ "nav.xhtml" ];
        var point = auxiliary.TranslatePoint( new Point( 20, Math.Min( 20, auxiliary.Bounds.Height / 2 ) ), studio )!.Value;
        studio.MouseWheel( point, new Vector( 0, 20 ) );
        Dispatcher.UIThread.RunJobs();
        studio.UpdateLayout();
        Settle( studio );
        Assert.True( studio.PositionStatus.Text!.Contains( "Reading" ) && studio.State.ReadingResources[ BookSide.Revision ] != "nav.xhtml", studio.PositionStatus.Text! );
        var reading = studio.State.ReadingResources[ BookSide.Revision ];
        Execute( studio, "current-html" );
        Assert.True( studio.State.ActivePath == reading && !studio.Session.HasDrafts );
    }

    [ AvaloniaFact( DisplayName = "Whole-book source selection and invalid typing remain inside one explained resource boundary" ) ]
    public void SourceSelectionStaysInsideResource()
    {
        var studio = OpenRevision( NavigationBook() );
        Execute( studio, "view-code", "entire-epub" );
        var first = studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ];
        var second = studio.Views[ BookSide.Revision ].Editors[ "second.xhtml" ];
        var preserved = second.Text;
        first.TextArea.Focus();
        KeyStroke( studio, Key.A, CommandKey, PhysicalKey.A, "a" );
        Assert.True( first.SelectionLength == first.Text.Length && second.SelectionLength == 0 );
        var boundaries = studio.EditorHost.GetVisualDescendants().OfType<TextBlock>().Where( t => AutomationProperties.GetName( t )?.Contains( "resource boundary:" ) == true ).ToArray();
        Assert.True( boundaries.Length == 2 && boundaries.All( t => AutomationProperties.GetHelpText( t )!.Contains( "not available here" ) ) );
        first.Text = "<html";
        Execute( studio, "view-split" );
        Assert.True( studio.Session.Open( BookSide.Revision, "book.xhtml" ) is { Draft: "<html", Error: not null } && studio.Session.Open( BookSide.Revision, "second.xhtml" ).Draft == preserved );
        Assert.True( studio.Session.Project.After!.GetDocumentSource( "book.xhtml" ) != "<html" && studio.Session.Project.After.GetDocumentSource( "second.xhtml" ) == preserved );
    }

    [ AvaloniaFact( DisplayName = "Split immediately labels invalid and updating previews without letting stale Design overwrite Code" ) ]
    public void SplitLabelsInvalidPreview()
    {
        var studio = OpenRevision( NavigationBook() );
        Execute( studio, "view-split" );
        var source = studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ];
        var original = source.Text;
        var buffer = studio.Session.Open( BookSide.Revision, "book.xhtml" );
        var stale = studio.EditorHost.GetVisualDescendants().OfType<TextBox>().First( t => t.Text?.Contains( "judgement of taste" ) == true );
        source.Text = "<html";
        var label = studio.EditorHost.GetVisualDescendants().OfType<TextBlock>().Single( t => t.Classes.Contains( "studio-preview-state" ) );
        Assert.True( label.IsVisible && label.Text!.Contains( "last valid XHTML" ) && label.Text.Contains( "book.xhtml" ) );
        stale.Text = "Attempt from an old Design editor";
        Dispatcher.UIThread.RunJobs();
        Assert.True( buffer.Draft == "<html" && stale.IsReadOnly );
        WaitForUi( () => !stale.GetVisualAncestors().Contains( studio ) );
        Assert.True( buffer.Error is not null && buffer.Draft == "<html" && label.IsVisible );
        source.Text = original.Replace( "OCR error", "Recovered source" );
        Assert.True( label is { IsVisible: true, Text: "Updating Design preview…" } );
        WaitForUi( () => !label.IsVisible );
        Assert.True( !label.IsVisible && buffer.Error is null && buffer.Draft.Contains( "Recovered source" ) && studio.Session.Project.After!.GetDocumentSource( "book.xhtml" ) == original );
        Assert.Contains( studio.EditorHost.GetVisualDescendants().OfType<TextBox>(), t => t.Text?.Contains( "Recovered source" ) == true );
    }

    /// <summary>The bytes of a project's Original, Revision and PDF, captured to show later that a workflow changed none of them.</summary>
    private sealed record ProjectBytes( Dictionary<string, byte[]> Original, Dictionary<string, byte[]>? Revision, ImmutableArray<byte> Pdf )
    {
        internal static ProjectBytes Capture( StudioWindow studio )
        {
            var project = studio.Session.Project;
            return new( Snapshot( project.Before! ), project.After is { } after ? Snapshot( after ) : null, project.PdfContent );
        }

        /// <summary>Whether every captured byte of <paramref name="parts"/> is still in the studio's project.</summary>
        internal bool Preserved( StudioWindow studio, ProjectPart parts )
        {
            var project = studio.Session.Project;
            ( ProjectPart Part, Book? Book, Dictionary<string, byte[]>? Snapshot )[] books = [ ( ProjectPart.Original, project.Before, Original ), ( ProjectPart.Revision, project.After, Revision ) ];
            return books.All( entry => !parts.HasFlag( entry.Part ) || entry.Book is not null && entry.Snapshot is not null && GuiSuite.Preserved( entry.Book, entry.Snapshot ) )
                && ( !parts.HasFlag( ProjectPart.Pdf ) || Pdf.SequenceEqual( project.PdfContent ) );
        }
    }

    /// <summary>Shows the Original source in Code, then makes the Revision source active in <paramref name="revisionView"/>.</summary>
    private static void ShowSources( StudioWindow studio, string originalPath, string revisionPath, string revisionView = "view-code" )
    {
        studio.ActivateBookSource( BookSide.Original, originalPath );
        Execute( studio, "view-code" );
        studio.ActivateBookSource( BookSide.Revision, revisionPath );
        Execute( studio, revisionView );
    }
}
