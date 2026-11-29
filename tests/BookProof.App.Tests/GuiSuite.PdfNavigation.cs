internal sealed partial class GuiSuite
{
    /// <summary>The sample original with its second printed page relabelled ii, and the sample revision, in manual synchronization.</summary>
    private StudioWindow OpenRomanBooks()
    {
        var studio = OpenStudio();
        Execute( studio, "sync-manual" );
        var source = File.ReadAllText( Path.Combine( root, "samples/original.html" ) ).Replace( "aria-label=\"2\"", "aria-label=\"ii\"" );
        Pump( studio.LoadBookAsync( BookSide.Original, Task.Run( () => Book.LoadBytesAsync( "roman.html", System.Text.Encoding.UTF8.GetBytes( source ) ) ).GetAwaiter().GetResult() ) );
        Pump( studio.LoadBookAsync( BookSide.Revision, Sample( "revision.epub" ) ) );
        return studio;
    }

    /// <summary>Opens the sample scan in three-way comparison and calibrates its second page to the selected printed page.</summary>
    private void AnchorRomanPdfPage( StudioWindow studio )
    {
        Pump( studio.LoadLivePdfAsync( SampleBytes( "source.pdf" ), "source.pdf" ) );
        Execute( studio, "three-way" );
        Find<NumericUpDown>( studio, "StudioPdfAlignmentPage" ).Value = 2;
        Dispatcher.UIThread.RunJobs();
        Execute( studio, "set-anchor" );
    }

    /// <summary>Focuses the scan and returns the position status it reports.</summary>
    private string PdfPositionStatus( StudioWindow studio )
    {
        studio.ActivatePdfSource();
        PumpPosition( studio );
        return studio.PositionStatus.Text!;
    }

    /// <summary>Calibrates the first printed page to the same PDF page, so that page has two printed labels.</summary>
    private static void CalibrateFirstRomanPageToo( StudioWindow studio ) =>
        studio.Session.Project.PageMapping.Calibrate( TextProjection.Build( studio.Session.Project.Before!, new() ).Pages[ 0 ], 2 );

    /// <summary>Removes every calibration and moves the offset so far that no printed label falls on a PDF page.</summary>
    private static void UnmapRomanPdfPages( StudioWindow studio )
    {
        studio.Session.Project.PageMapping.Anchors.Clear();
        studio.Session.Project.PageMapping.Offset = - 99;
    }

    private void PdfNavigation()
    {
        Test( "Position status distinguishes printed labels editor sheets physical PDF and paragraph context",
            () =>
        {
            var studio = StartupDemo();
            Execute( studio, "three-way", "sync-manual" );
            var tree = Find<TreeView>( studio, "StudioBookTree" );
            tree.SelectedItem = TreeNodes( tree ).Single( n => n.Tag is ExplorerHeading { Location: { Side: BookSide.Revision, ElementId: "page3" } } );
            Dispatcher.UIThread.RunJobs();
            PumpPosition( studio );
            var status = studio.PositionStatus.Text!;
            Check( status.Contains( "EPUB p. 3" ) && status.Contains( "PDF page 2/3" ) && status.Contains( "¶5" ) && status.Contains( "Editor sheet" ), status );
            Check( Avalonia.Automation.AutomationProperties.GetHelpText( studio.PositionStatus )!.Contains( "book.xhtml" ) );
            Execute( studio, "continuous" );
            PumpPosition( studio );
            Check( !studio.PositionStatus.Text!.Contains( "Editor sheet" ) );
            Check( studio.Session.Project.PdfPage == 2 && !studio.Session.HasDrafts );
            if ( Environment.GetEnvironmentVariable( "BOOKPROOF_CAPTURE_DIR" ) is { Length: > 0 } captures )
            {
                Directory.CreateDirectory( captures );
                studio.CaptureRenderedFrame()?.Save( Path.Combine( captures, "source-position-numbering.png" ), Avalonia.Media.Imaging.PngBitmapEncoderOptions.Default );
            }
            studio.CloseTestSession();
        } );
        Test( "Position status uses calibrated roman labels and refuses ambiguous or missing inverse pages",
            () =>
        {
            var studio = OpenRomanBooks();
            AnchorRomanPdfPage( studio );
            var status = PdfPositionStatus( studio );
            Check( status.Contains( "PDF page 2/3" ) && status.Contains( "EPUB p. ii" ) && status.Contains( "¶3" ), status );
            CalibrateFirstRomanPageToo( studio );
            status = PdfPositionStatus( studio );
            Check( status.Contains( "ambiguous" ) && !status.Contains( "¶" ) );
            UnmapRomanPdfPages( studio );
            status = PdfPositionStatus( studio );
            Check( status.Contains( "unmapped" ) && status.Contains( "PDF page 2/3" ) && studio.Session.Project.PdfPage == 2 );
            studio.CloseTestSession();
        } );
        Test( "Position status follows reading separately from the caret and never describes invalid Code as a known page",
            () =>
        {
            var studio = OpenRevision( NavigationBook() );
            Execute( studio, "current-html" );
            studio.ActivateBookSource( BookSide.Revision, "second.xhtml" );
            Execute( studio, "view-code" );
            var code = studio.Views[ BookSide.Revision ].Editors[ "second.xhtml" ];
            code.TextArea.Focus();
            code.CaretOffset = code.Text.IndexOf( "Paragraph 1:", StringComparison.Ordinal );
            PumpPosition( studio );
            var caret = code.CaretOffset;
            Check( studio.PositionStatus.Text!.Contains( "¶3" ) && studio.PositionStatus.Text.Contains( "EPUB p. 3" ), studio.PositionStatus.Text! );
            ScrollSource( code, code.TextArea.TextView.DefaultLineHeight * 17 );
            studio.UpdateLayout();
            Dispatcher.UIThread.RunJobs();
            PumpPosition( studio );
            Check( studio.PositionStatus.Text!.Contains( "Reading ¶17" ) && code.CaretOffset == caret && studio.SourcePositionStatus.Text!.Contains( "Source 4:" ), studio.PositionStatus.Text! );
            code.Text = "<html";
            PumpPosition( studio );
            Check( studio.PositionStatus.Text!.Contains( "unavailable" ) && studio.PositionStatus.Text.Contains( "invalid Code" ), studio.PositionStatus.Text! );
            studio.CloseTestSession();
        } );

        Test( "Printed EPUB navigation identifies roman pages without IDs separately from editor sheets",
            () =>
        {
            var studio = OpenStudio();
            var source = "<html><head><title>Printed</title></head><body><h1>Printed pages</h1><p><span role='doc-pagebreak' aria-label='vii'></span>Printed text.</p></body></html>";
            Pump( studio.LoadBookAsync( BookSide.Original, Task.Run( () => Book.LoadBytesAsync( "printed.html", System.Text.Encoding.UTF8.GetBytes( source ) ) ).GetAwaiter().GetResult() ) );
            foreach ( var flow in new[] { "pages", "continuous" } )
            {
                Pump( studio.ExecuteAsync( flow ) );
                var tree = Find<TreeView>( studio, "StudioBookTree" );
                var page = TreeNodes( tree ).Single( n => n.Header is string label && label == "EPUB page vii" );
                Check( Avalonia.Automation.AutomationProperties.GetName( page )!.Contains( "EPUB page vii" ) );
                tree.SelectedItem = page;
                Dispatcher.UIThread.RunJobs();
                PumpPosition( studio );
                Check( studio.PositionStatus.Text!.Contains( "EPUB p. vii" ), studio.PositionStatus.Text! );
                Check( studio.PositionStatus.Text.Contains( "Editor sheet" ) == ( flow == "pages" ) );
            }
            Check( !studio.Session.HasDrafts && studio.Session.Project.Before!.Resources[ "printed.html" ].SequenceEqual( System.Text.Encoding.UTF8.GetBytes( source ) ) );
            studio.CloseTestSession();
        } );

        Test( "Three-source semantic navigation retains independent zoom and distinct paragraph geometry",
            () =>
        {
            var studio = StartupDemo();
            Execute( studio, "three-way", "sync-manual", "sync-all" );
            var original = studio.Session.Project.Before!.Resources.ToDictionary( r => r.Key, r => r.Value.ToArray() );
            var revision = studio.Session.Project.After!.Resources.ToDictionary( r => r.Key, r => r.Value.ToArray() );
            var pdf = studio.Session.Project.PdfContent;
            studio.ActivateBookSource( BookSide.Original, "original.html" );
            studio.ZoomSlider.Value = 125;
            Dispatcher.UIThread.RunJobs();
            studio.ActivateBookSource( BookSide.Revision, "book.xhtml" );
            studio.ZoomSlider.Value = 175;
            Dispatcher.UIThread.RunJobs();
            studio.ActivatePdfSource();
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
                    tree.SelectedItem = TreeNodes( tree ).Single( n => n.Tag is ExplorerHeading { Location: { Side: BookSide.Revision, ElementId: "page3" } } );
                    Dispatcher.UIThread.RunJobs();
                    if ( mode == "sync-manual" )
                    {
                        Execute( studio, "sync-now" );
                    }
                    else
                    {
                        Pump( studio.SynchronizationTask );
                    }

                    PumpPosition( studio );
                    Check( studio.Session.Project.PdfPage == 3,
                        $"{flow}/{mode}: PDF {studio.Session.Project.PdfPage}; {studio.GlobalStatus.Text}; active={studio.State.ActiveSide}/{studio.State.PdfFocused}; position={studio.State.ViewFor( BookSide.Revision, "book.xhtml" ).Position}; reading={studio.State.ViewFor( BookSide.Revision, "book.xhtml" ).Reading}" );
                    Check( studio.State.ViewFor( BookSide.Original, "original.html" ).Position is { BlockIndex: 5 } && studio.State.ViewFor( BookSide.Revision, "book.xhtml" ).Position is { ElementId: "page3" } && studio.StyleSelection is { Index: 4 },
                        studio.GlobalStatus.Text! );
                    Check( studio.State.ViewFor( BookSide.Original, "original.html" ).Zoom == 1.25 && studio.State.ViewFor( BookSide.Revision, "book.xhtml" ).Zoom == 1.75 && studio.State.PdfView.Zoom == 2 );
                    Check( studio.State.ActiveSide == BookSide.Revision && !studio.State.PdfFocused && studio.PositionStatus.Text!.Contains( "EPUB p. 3" ) && studio.PositionStatus.Text.Contains( "PDF page 3/3" ) );
                }
            }

            Check( original.All( r => studio.Session.Project.Before!.Resources[ r.Key ].SequenceEqual( r.Value ) ) && revision.All( r => studio.Session.Project.After!.Resources[ r.Key ].SequenceEqual( r.Value ) ) && pdf.SequenceEqual( studio.Session.Project.PdfContent ) && !studio.Session.HasDrafts );
            studio.CloseTestSession();
        } );

        Test( "PDF anchor manager selects adjusts removes and reopens piecewise calibration without moving source views",
            () =>
        {
            var studio = StartupDemo();
            Execute( studio, "three-way", "sync-manual", "focus-pdf-alignment" );
            studio.ActivateBookSource( BookSide.Revision, "book.xhtml" );
            Execute( studio, "view-code" );
            var code = studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ];
            code.CaretOffset = 80;
            var buffer = studio.Session.Open( BookSide.Revision, "book.xhtml" );
            studio.Session.UpdateDraft( buffer, buffer.Draft.Replace( "OCR error", "Calibration draft" ) );
            var draft = buffer.Draft;
            var original = studio.Session.Project.Before!.Resources.ToDictionary( r => r.Key, r => r.Value.ToArray() );
            var pdf = studio.Session.Project.PdfContent;
            var markers = Find<ComboBox>( studio, "StudioPdfMarkers" );
            var anchors = Find<ListBox>( studio, "StudioPdfAnchors" );
            var details = Find<TextBlock>( studio, "StudioPdfMapping" );
            var page = studio.Session.Project.PdfPage;
            var position = studio.State.ViewFor( BookSide.Revision, "book.xhtml" ).Position;
            Execute( studio, "sync-locked" );
            markers.SelectedIndex = 1;
            Dispatcher.UIThread.RunJobs();
            Check( studio.Session.Project.PdfPage == page && ReferenceEquals( code, studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ] ) && studio.State.ViewFor( BookSide.Revision, "book.xhtml" ).Position == position );
            Execute( studio, "sync-manual" );
            Find<NumericUpDown>( studio, "StudioPdfAlignmentPage" ).Value = 1;
            Dispatcher.UIThread.RunJobs();
            Execute( studio, "set-anchor" );
            Check( studio.Session.Project.PageMapping.Anchors.Single() is { MarkerKey: "original.html#page1", PdfPage: 1 } && details.Text!.Contains( "Direct calibrated anchor" ) );
            Find<NumericUpDown>( studio, "StudioPdfAlignmentPage" ).Value = 2;
            Dispatcher.UIThread.RunJobs();
            Execute( studio, "set-anchor" );
            Check( studio.Session.Project.PageMapping.Anchors.Count == 1 && studio.Session.Project.PageMapping.Anchors[ 0 ].PdfPage == 2 );
            markers.SelectedIndex = 3;
            Dispatcher.UIThread.RunJobs();
            Check( details.Text!.Contains( "Physical PDF page 4" ) && details.Text.Contains( "outside the loaded PDF" ) && details.Text.Contains( "Numeric label difference" ) && details.Text.Contains( "original.html#page1" ) );
            Find<NumericUpDown>( studio, "StudioPdfAlignmentPage" ).Value = 3;
            Dispatcher.UIThread.RunJobs();
            Execute( studio, "set-anchor" );
            Check( anchors.ItemCount == 2 && details.Text!.Contains( "Direct calibrated anchor" ) && studio.Session.Project.PdfPage == 3 );
            anchors.SelectedIndex = 0;
            Dispatcher.UIThread.RunJobs();
            Check( studio.Session.Project.PdfPage == 3 && markers.SelectedIndex == 1 );
            Execute( studio, "remove-anchor" );
            Check( anchors.ItemCount == 1 && studio.Session.Project.PageMapping.Anchors.Single().MarkerKey == "original.html#page3" );
            Check( details.Text!.Contains( "fallback offset" ) && details.Text.Contains( "Physical PDF page 1" ) && studio.Session.Project.PdfPage == 3 );
            Check( buffer.Draft == draft && buffer.Modified && code.CaretOffset == 80 && original.All( r => studio.Session.Project.Before!.Resources[ r.Key ].SequenceEqual( r.Value ) ) && pdf.SequenceEqual( studio.Session.Project.PdfContent ) );
            var path = Path.Combine( temp, "anchor-manager.bookproof" );
            Pump( studio.SaveProjectToAsync( path ) );
            Pump( studio.LoadProjectLiveAsync( path ) );
            markers = Find<ComboBox>( studio, "StudioPdfMarkers" );
            markers.SelectedIndex = 3;
            Dispatcher.UIThread.RunJobs();
            Check( studio.Session.Project.PageMapping.Anchors.Single() is { MarkerKey: "original.html#page3", PdfPage: 3 } && details.Text!.Contains( "Direct calibrated anchor" ) );
            if ( Environment.GetEnvironmentVariable( "BOOKPROOF_CAPTURE_DIR" ) is { Length: > 0 } captures )
            {
                Directory.CreateDirectory( captures );
                Execute( studio, "focus-pdf-alignment" );
                studio.UpdateLayout();
                studio.CaptureRenderedFrame()?.Save( Path.Combine( captures, "pdf-anchor-manager.png" ), Avalonia.Media.Imaging.PngBitmapEncoderOptions.Default );
            }
            studio.CloseTestSession();
        } );
        Test( "PDF anchor manager explains missing identities removes orphan anchors and uses the current original caret",
            () =>
        {
            var studio = StartupDemo();
            Execute( studio, "sync-manual" );
            studio.ActivateBookSource( BookSide.Original, "original.html" );
            Execute( studio, "view-code" );
            var code = studio.Views[ BookSide.Original ].Editors[ "original.html" ];
            code.TextArea.Focus();
            code.CaretOffset = code.Text.IndexOf( "Numbers matter", StringComparison.Ordinal ) + 3;
            Pump( studio.FollowLivePdfAsync( false ) );
            var details = Find<TextBlock>( studio, "StudioPdfMapping" );
            Check( details.Text!.Contains( "EPUB p. 3" ), details.Text! );
            studio.Session.Project.PageMapping.Anchors.Add( new( "missing.xhtml#lost", 2 ) );
            Pump( studio.FollowLivePdfAsync( false ) );
            var anchors = Find<ListBox>( studio, "StudioPdfAnchors" );
            anchors.SelectedIndex = 0;
            Dispatcher.UIThread.RunJobs();
            var page = studio.Session.Project.PdfPage;
            Check( details.Text!.Contains( "Missing or ambiguous" ) && anchors.Items[ 0 ]!.ToString()!.Contains( "missing marker" ) );
            Check( studio.Commands[ "set-anchor" ].All( c => !c.IsEnabled ) && studio.Commands[ "remove-anchor" ].All( c => c.IsEnabled ) );
            Execute( studio, "remove-anchor" );
            Check( studio.Session.Project.PageMapping.Anchors.Count == 0 && studio.Session.Project.PdfPage == page );
            Check( studio.SearchCommandsFor( "Reset PDF page anchors" ).Single().DisabledReason is not null && !studio.Session.HasDrafts );
            studio.CloseTestSession();
        } );

        Test( "PDF lifecycle retains calibration while hidden rejects invalid replacements and resets the new scan viewport",
            () =>
        {
            var studio = StartupDemo();
            Execute( studio, "three-way", "sync-manual" );
            studio.ActivateBookSource( BookSide.Revision, "book.xhtml" );
            Execute( studio, "view-code" );
            var code = studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ];
            code.CaretOffset = 90;
            var buffer = studio.Session.Open( BookSide.Revision, "book.xhtml" );
            studio.Session.UpdateDraft( buffer, buffer.Draft.Replace( "OCR error", "Retained draft" ) );
            var draft = buffer.Draft;
            var original = studio.Session.Project.Before!.Resources.ToDictionary( r => r.Key, r => r.Value.ToArray() );
            var revision = studio.Session.Project.After!.Resources.ToDictionary( r => r.Key, r => r.Value.ToArray() );
            var mapping = studio.Session.Project.PageMapping;
            mapping.Offset = 4;
            var markers = TextProjection.Build( studio.Session.Project.Before!, new() ).Pages;
            mapping.Calibrate( markers[ 1 ], 2 );
            Execute( studio, "pdf-previous" );
            Check( studio.Session.Project.PdfPage == 1 );
            studio.ActivatePdfSource();
            studio.ZoomSlider.Value = 200;
            Dispatcher.UIThread.RunJobs();
            studio.UpdateLayout();
            var viewport = studio.EditorHost.GetVisualDescendants().OfType<ScrollViewer>().Single( s => s.Content is Image );
            viewport.Offset = new( 50, 400 );
            Dispatcher.UIThread.RunJobs();
            var x = viewport.Offset.X;
            var y = viewport.Offset.Y;
            foreach ( var mode in new[] { "two-way", "mode-edit", "mode-compare", "three-way" } )
            {
                Pump( studio.ExecuteAsync( mode ) );
            }

            studio.UpdateLayout();
            viewport = studio.EditorHost.GetVisualDescendants().OfType<ScrollViewer>().Single( s => s.Content is Image );
            Check( studio.Session.Project.PdfPage == 1 && studio.State.PdfView.Zoom == 2 && Math.Abs( viewport.Offset.Y - y ) < 2 && Math.Abs( viewport.Offset.X - x ) < 2 && ReferenceEquals( mapping, studio.Session.Project.PageMapping ) && mapping.Offset == 4 && mapping.Anchors.Count == 1 );
            var bytes = studio.Session.Project.PdfContent;
            var name = studio.Session.Project.PdfName;
            var view = studio.State.PdfView;
            try
            {
                Pump( studio.LoadLivePdfAsync( System.Text.Encoding.ASCII.GetBytes( "This is not a PDF." ), "broken.pdf" ) );
                throw new Exception( "Accepted an invalid PDF" );
            }
            catch ( Exception ex ) when ( ex is not Exception { Message: "Accepted an invalid PDF" } )
            {
            }
            Check( bytes == studio.Session.Project.PdfContent && studio.Session.Project.PdfName == name && ReferenceEquals( mapping, studio.Session.Project.PageMapping ) && studio.State.PdfView == view && Math.Abs( viewport.Offset.Y - y ) < 2 );
            Pump( studio.LoadLivePdfAsync( bytes.ToArray(), "replacement.pdf" ) );
            studio.UpdateLayout();
            viewport = studio.EditorHost.GetVisualDescendants().OfType<ScrollViewer>().Single( s => s.Content is Image );
            Check( studio.Session.Project.PdfName == "replacement.pdf" && studio.Session.Project.PdfPage == 1 && studio.Session.Project.PageMapping is { Offset: 0, Anchors.Count: 0 } );
            Check( studio.GlobalStatus.Text!.Contains( "calibration reset" ) );
            Check( studio.State.PdfView.FitWidth && !studio.State.PdfView.FitPage && viewport.Offset.X < 1 && viewport.Offset.Y < 1,
                $"Replacement retained stale viewport: {viewport.Offset}; saved={studio.State.PdfView.ViewportX}/{studio.State.PdfView.ViewportY}" );
            Check( buffer.Draft == draft && buffer.Modified && studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ].CaretOffset == 90 && original.All( r => studio.Session.Project.Before!.Resources[ r.Key ].SequenceEqual( r.Value ) ) && revision.All( r => studio.Session.Project.After!.Resources[ r.Key ].SequenceEqual( r.Value ) ) );
            studio.CloseTestSession();
        } );

        Test( "PDF page cache coalesces workers bounds LRU memory retries errors and cancels retired in-flight requests before native work returns",
            () =>
        {
            var calls = new System.Collections.Concurrent.ConcurrentDictionary<int, int>();
            var returned = new System.Collections.Concurrent.ConcurrentDictionary<int, bool>();
            var entered = new TaskCompletionSource( TaskCreationOptions.RunContinuationsAsynchronously );
            using var gate = new ManualResetEventSlim();
            var blockedPage = 1;
            var ranOnUi = 0;
            var limits = new PdfCacheOptions
            {
                CachedPages = 2,
                CacheBytes = 18,
                PreviewDpi = 110,
                ConcurrentRenders = 2
            };
            using var cache = new PdfPageCache( limits,
                ( bytes, page ) =>
                    {
                        if ( Dispatcher.UIThread.CheckAccess() )
                        {
                            Interlocked.Exchange( ref ranOnUi, 1 );
                        }

                        var count = calls.AddOrUpdate( page, 1, ( _, value ) => value + 1 );
                        if ( page == blockedPage )
                        {
                            entered.TrySetResult();
                            gate.Wait();
                        }
                        if ( page == 5 && count == 1 )
                        {
                            throw new InvalidDataException( "Render failed once" );
                        }

                        returned[ page ] = true;
                        return Enumerable.Repeat( bytes[ 0 ], page == 4 ? 24 : 8 ).ToArray();
                    } );
            cache.Bind( [ 1 ] );
            var first = cache.GetAsync( 1 );
            Check( ReferenceEquals( first, cache.GetAsync( 1 ) ) );
            Pump( entered.Task );
            var dispatched = false;
            Dispatcher.UIThread.Post( () => dispatched = true );
            Dispatcher.UIThread.RunJobs();
            Check( dispatched && !first.IsCompleted && cache.PendingPages == 1 );
            gate.Set();
            Pump( first );
            Pump( cache.GetAsync( 2 ) );
            Pump( cache.GetAsync( 1 ) );
            Pump( cache.GetAsync( 3 ) );
            Check( calls[ 1 ] == 1 && cache.CachedPages == 2 && cache.CachedBytes == 16 && ranOnUi == 0 );
            Pump( cache.GetAsync( 2 ) );
            Check( calls[ 2 ] == 2 );
            Pump( cache.GetAsync( 4 ) );
            Pump( cache.GetAsync( 4 ) );
            Check( calls[ 4 ] == 2 && cache.CachedBytes <= 18 );
            try
            {
                Pump( cache.GetAsync( 5 ) );
                throw new Exception( "Accepted failed render" );
            }
            catch ( InvalidDataException )
            {
            }
            Pump( cache.GetAsync( 5 ) );
            Check( calls[ 5 ] == 2 && cache.PendingPages == 0 );
            entered = new( TaskCreationOptions.RunContinuationsAsynchronously );
            blockedPage = 6;
            gate.Reset();
            var old = cache.GetAsync( 6 );
            Pump( entered.Task );
            cache.Bind( [ 2 ] );
            WaitForUi( () => old.IsCompleted );
            Check( old.IsCanceled && !gate.IsSet && cache.PendingPages == 0 );
            Pump( cache.GetAsync( 1 ) );
            gate.Set();
            WaitForUi( () => returned.ContainsKey( 6 ) );
            Check( cache.CachedPages == 1 && cache.CachedBytes == 8 && cache.GetAsync( 1 ).Result[ 0 ] == 2 );
            entered = new( TaskCreationOptions.RunContinuationsAsynchronously );
            blockedPage = 7;
            gate.Reset();
            var retired = cache.GetAsync( 7 );
            Pump( entered.Task );
            cache.Dispose();
            WaitForUi( () => retired.IsCompleted );
            Check( retired.IsCanceled && !gate.IsSet );
            gate.Set();
            WaitForUi( () => returned.ContainsKey( 7 ) );
            Check( cache.CachedPages == 0 && cache.CachedBytes == 0 && cache.PendingPages == 0 );
        } );
        Test( "Slow PDF rendering keeps Code editable rejects stale pages and offers a page-specific retry",
            () =>
        {
            var studio = StartupDemo();
            Execute( studio, "three-way", "sync-manual" );
            studio.ActivateBookSource( BookSide.Revision, "book.xhtml" );
            Execute( studio, "view-code" );
            var code = studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ];
            using var gate = new ManualResetEventSlim();
            var entered = new TaskCompletionSource( TaskCreationOptions.RunContinuationsAsynchronously );
            var attempts = 0;
            var onUi = 0;
            studio.PdfRenderer.Dispose();
            studio.PdfRenderer = new( studio.Options.Pdf,
                ( _, page ) =>
                    {
                        if ( Dispatcher.UIThread.CheckAccess() )
                        {
                            Interlocked.Exchange( ref onUi, 1 );
                        }

                        if ( page == 3 )
                        {
                            entered.TrySetResult();
                            gate.Wait();
                        }
                        if ( page == 2 && Interlocked.Increment( ref attempts ) == 1 )
                        {
                            throw new InvalidDataException( "Simulated page decode failure" );
                        }

                        return PdfPng( 20 + page );
                    } );
            studio.PdfRenderer.Bind( studio.Session.Project.PdfContent );
            var input = studio.EditorHost.GetVisualDescendants().OfType<NumericUpDown>().Single();
            input.Value = 3;
            Dispatcher.UIThread.RunJobs();
            var delayed = studio.PdfRenderTask;
            Pump( entered.Task );
            var image = studio.EditorHost.GetVisualDescendants().OfType<Image>().Single( i => i.Source is not null );
            Check( !image.IsVisible && studio.EditorHost.GetVisualDescendants().OfType<TextBlock>().Any( t => t.IsVisible && t.Text == "Rendering PDF page 3…" ) );
            code.Text += "\n<!-- Editable while the scan renders -->";
            code.TextArea.Focus();
            code.CaretOffset = 30;
            Check( studio.Session.Open( BookSide.Revision, "book.xhtml" ).Modified && code.Text.Contains( "Editable while" ) && !delayed.IsCompleted && onUi == 0 );
            input.Value = 1;
            Dispatcher.UIThread.RunJobs();
            Pump( studio.PdfRenderTask );
            Check( image.IsVisible && ( ( Avalonia.Media.Imaging.Bitmap ) image.Source! ).PixelSize.Width == 21 );
            gate.Set();
            Pump( delayed );
            Check( studio.Session.Project.PdfPage == 1 && ( ( Avalonia.Media.Imaging.Bitmap ) image.Source! ).PixelSize.Width == 21 && code.CaretOffset == 30 );
            input.Value = 2;
            Dispatcher.UIThread.RunJobs();
            try
            {
                Pump( studio.PdfRenderTask );
            }
            catch ( InvalidDataException )
            {
            }
            Check( !image.IsVisible && studio.EditorHost.GetVisualDescendants().OfType<TextBlock>().Any( t => t.IsVisible && t.Text!.Contains( "PDF page 2 could not be rendered" ) ) );
            Check( studio.EditorHost.GetVisualDescendants().OfType<Button>().Single( button => studio.Commands[ "pdf-retry" ].Contains( button ) ).IsVisible );
            Execute( studio, "pdf-retry" );
            Check( image.IsVisible && ( ( Avalonia.Media.Imaging.Bitmap ) image.Source! ).PixelSize.Width == 22 && attempts == 2 && ReferenceEquals( code, studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ] ) );
            studio.CloseTestSession();
        } );
        Test( "Late PDF workers cannot replace a new scan or repopulate a closed workspace",
            () =>
        {
            var studio = StartupDemo();
            Execute( studio, "three-way", "sync-manual" );
            var original = studio.Session.Project.PdfContent;
            var replacement = original.ToArray();
            using var oldGate = new ManualResetEventSlim();
            using var closeGate = new ManualResetEventSlim();
            var oldEntered = new TaskCompletionSource( TaskCreationOptions.RunContinuationsAsynchronously );
            var closeEntered = new TaskCompletionSource( TaskCreationOptions.RunContinuationsAsynchronously );
            studio.PdfRenderer.Dispose();
            studio.PdfRenderer = new( studio.Options.Pdf,
                ( bytes, page ) =>
                    {
                        if ( page == 2 )
                        {
                            if ( bytes == original )
                            {
                                oldEntered.TrySetResult();
                                oldGate.Wait();
                            }
                            else
                            {
                                closeEntered.TrySetResult();
                                closeGate.Wait();
                            }
                        }
                        return PdfPng( ( bytes == original ? 30 : 40 ) + page );
                    } );
            studio.PdfRenderer.Bind( original );
            var input = studio.EditorHost.GetVisualDescendants().OfType<NumericUpDown>().Single();
            input.Value = 1;
            Dispatcher.UIThread.RunJobs();
            Pump( studio.PdfRenderTask );
            input.Value = 2;
            Dispatcher.UIThread.RunJobs();
            var obsolete = studio.PdfRenderTask;
            Pump( oldEntered.Task );
            Pump( studio.LoadLivePdfAsync( replacement, "new-scan.pdf" ) );
            var image = studio.EditorHost.GetVisualDescendants().OfType<Image>().Single( i => i.Source is not null );
            Check( ( ( Avalonia.Media.Imaging.Bitmap ) image.Source! ).PixelSize.Width == 41 && studio.Session.Project.PdfPage == 1 );
            oldGate.Set();
            Pump( obsolete );
            Check( studio.Session.Project.PdfName == "new-scan.pdf" && ( ( Avalonia.Media.Imaging.Bitmap ) image.Source! ).PixelSize.Width == 41 && studio.PdfRenderer.CachedPages == 1 );
            input = studio.EditorHost.GetVisualDescendants().OfType<NumericUpDown>().Single();
            input.Value = 2;
            Dispatcher.UIThread.RunJobs();
            var closing = studio.PdfRenderTask;
            Pump( closeEntered.Task );
            studio.CloseTestSession();
            closeGate.Set();
            Pump( closing );
            Check( !studio.IsVisible && studio.PdfRenderer.CachedPages == 0 && studio.PdfRenderer.PendingPages == 0 );
        } );

        Test( "Three-source columns resize by keyboard and mouse while Inspector collapse retains live drafts",
            () =>
        {
            var studio = StartupDemo();
            Execute( studio, "three-way", "sync-manual" );
            studio.ActivateBookSource( BookSide.Revision, "book.xhtml" );
            Execute( studio, "view-code" );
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
            Check( dividers[ 0 ].IsFocused );
            KeyStroke( studio, Key.Right, RawInputModifiers.None, PhysicalKey.ArrowRight, null );
            studio.UpdateLayout();
            Check( columns.ColumnDefinitions[ 0 ].ActualWidth > start + 10 && studio.State.ThreeWayPaneWeights[ 0 ] > 1d / 3 );
            // The synchronization control occupies the middle of the divider; the divider is dragged above it.
            var point = dividers[ 0 ].TranslatePoint( new Point( 2, dividers[ 0 ].Bounds.Height / 4 ), studio )!.Value;
            studio.MouseDown( point, MouseButton.Left );
            studio.MouseMove( point + new Vector( - 36, 0 ) );
            studio.MouseUp( point + new Vector( - 36, 0 ), MouseButton.Left );
            Dispatcher.UIThread.RunJobs();
            studio.UpdateLayout();
            Check( columns.ColumnDefinitions[ 0 ].ActualWidth < start && buffer.Draft == draft && source.CaretOffset == 19 && source.SelectionLength == 7 );
            dividers[ 1 ].Focus();
            KeyStroke( studio, Key.Home, RawInputModifiers.None, PhysicalKey.Home, null );
            studio.UpdateLayout();
            Check( studio.State.ThreeWayPaneWeights.All( v => Math.Abs( v - 1d / 3 ) < 1e-9 ) && Math.Abs( columns.ColumnDefinitions[ 0 ].ActualWidth - columns.ColumnDefinitions[ 4 ].ActualWidth ) < 2 );
            Check( Avalonia.Automation.AutomationProperties.GetName( dividers[ 0 ] )!.Contains( "PDF and Original" ) && Avalonia.Automation.AutomationProperties.GetHelpText( dividers[ 1 ] )!.Contains( "Left/Right" ) );
            Execute( studio, "focus-inspector" );
            studio.UpdateLayout();
            Check( studio.InspectorHost.IsVisible );
            ClickCommandButton( studio, "hide-inspector" );
            studio.UpdateLayout();
            Check( !studio.InspectorHost.IsVisible && studio.State.InspectorHidden && ReferenceEquals( columns, studio.EditorHost.Content ) && ReferenceEquals( source, studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ] ) );
            ResizeStudio( studio, 980 );
            Check( columns.ColumnDefinitions.Where( ( _, i ) => i % 2 == 0 ).All( c => c.ActualWidth >= 179 ) && !studio.LeftHost.IsVisible );
            Check( buffer.Modified && buffer.Draft == draft && source.SelectionLength == 7 && pdf.SequenceEqual( studio.Session.Project.PdfContent ) && original.SequenceEqual( studio.Session.Project.Before.OriginalContent ) );
            if ( Environment.GetEnvironmentVariable( "BOOKPROOF_CAPTURE_DIR" ) is { Length: > 0 } captures )
            {
                Directory.CreateDirectory( captures );
                studio.CaptureRenderedFrame()?.Save( Path.Combine( captures, "resizable-three-source-columns.png" ), Avalonia.Media.Imaging.PngBitmapEncoderOptions.Default );
            }
            studio.CloseTestSession();
        } );
        Test( "Source column layouts remain independent through mode changes project reopen and explicit panel hiding",
            () =>
        {
            var studio = StartupDemo();
            Execute( studio, "sync-manual" );
            void Resize()
            {
                Execute( studio, "focus-source-divider" );
                KeyStroke( studio, Key.Right, RawInputModifiers.None, PhysicalKey.ArrowRight, null );
                studio.UpdateLayout();
            }
            Execute( studio, "two-way" );
            Resize();
            var two = studio.State.TwoWayPaneWeights.ToArray();
            Execute( studio, "three-way" );
            Resize();
            var three = studio.State.ThreeWayPaneWeights.ToArray();
            Check( two[ 0 ] > .5 && three[ 0 ] > 1d / 3 );
            Execute( studio, "focus-inspector", "hide-inspector", "continuous" );
            Check( studio.State.ThreeWayPaneWeights.SequenceEqual( three ) );
            var path = Path.Combine( temp, "source-columns.bookproof" );
            Pump( studio.SaveProjectToAsync( path ) );
            Execute( studio, "balance-source-columns", "focus-inspector" );
            Pump( studio.LoadProjectLiveAsync( path ) );
            studio.UpdateLayout();
            Check( studio.State.InspectorHidden && !studio.InspectorHost.IsVisible && studio.State.ThreeWayPaneWeights.Zip( three ).All( p => Math.Abs( p.First - p.Second ) < 1e-9 ) );
            Execute( studio, "two-way" );
            Check( studio.State.TwoWayPaneWeights.Zip( two ).All( p => Math.Abs( p.First - p.Second ) < 1e-9 ) );
            var columns = ( Grid ) studio.EditorHost.Content!;
            Check( columns.ColumnDefinitions[ 0 ].ActualWidth > columns.ColumnDefinitions[ 2 ].ActualWidth );
            Execute( studio, "mode-edit" );
            Check( studio.SearchCommandsFor( "Resize source columns with keyboard" ).Single().DisabledReason is not null );
            Check( studio.Commands[ "focus-source-divider" ].All( c => !c.IsEnabled ) && studio.Commands[ "balance-source-columns" ].All( c => !c.IsEnabled ) );
            Execute( studio, "mode-compare" );
            Check( studio.State.TwoWayPaneWeights.Zip( two ).All( p => Math.Abs( p.First - p.Second ) < 1e-9 ) );
            Execute( studio, "focus-inspector" );
            Check( !studio.State.InspectorHidden && studio.InspectorHost.IsVisible );
            studio.CloseTestSession();
        } );

        Test( "Source editor groups compose independent Code Split and PDF layouts without crossing input ownership",
            () =>
        {
            var studio = StartupDemo();
            Execute( studio, "three-way", "sync-manual" );
            var originalBytes = studio.Session.Project.Before!.Resources.ToDictionary( r => r.Key, r => r.Value.ToArray() );
            var pdf = studio.Session.Project.PdfContent;
            studio.ActivateBookSource( BookSide.Original, "original.html" );
            Execute( studio, "view-code" );
            studio.ActivateBookSource( BookSide.Revision, "book.xhtml" );
            Execute( studio, "view-split" );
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
            Check( ratio > .5 && studio.State.ThreeWayPaneWeights.SequenceEqual( parentWeights ) );
            Execute( studio, "focus-source-divider" );
            KeyStroke( studio, Key.Right, RawInputModifiers.None, PhysicalKey.ArrowRight, null );
            studio.UpdateLayout();
            Check( studio.State.ThreeWayPaneWeights[ 0 ] > 1d / 3 && studio.State.ViewFor( BookSide.Revision, "book.xhtml" ).SplitRatio == ratio && ReferenceEquals( original, studio.Views[ BookSide.Original ].Editors[ "original.html" ] ) && ReferenceEquals( revision, studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ] ) );
            original.TextArea.Focus();
            Dispatcher.UIThread.RunJobs();
            Check( studio.State.ActiveSide == BookSide.Original && studio.State.Editor == EditorView.Code && original.IsReadOnly );
            revision.TextArea.Focus();
            Dispatcher.UIThread.RunJobs();
            Check( studio.State.ActiveSide == BookSide.Revision && studio.State.Editor == EditorView.Split && !revision.IsReadOnly );
            studio.ActivatePdfSource();
            Check( studio.DocumentStatus.Text!.Contains( "PDF" ) && studio.Commands[ "view-code" ].All( c => !c.IsVisible ) );
            Check( buffer.Modified && buffer.Draft == draft && revision.SelectionLength == 7 && revision.CaretOffset == 19 && originalBytes.All( r => studio.Session.Project.Before.Resources[ r.Key ].SequenceEqual( r.Value ) ) && pdf.SequenceEqual( studio.Session.Project.PdfContent ) );
            Execute( studio, "two-way" );
            Check( ( ( Grid ) studio.EditorHost.Content! ).ColumnDefinitions.Count == 3 && studio.State.ViewFor( BookSide.Original, "original.html" ).Editor == EditorView.Code && studio.State.ViewFor( BookSide.Revision, "book.xhtml" ).Editor == EditorView.Split );
            Check( ReferenceEquals( buffer, studio.Session.Open( BookSide.Revision, "book.xhtml" ) ) && buffer.Draft == draft && studio.State.ViewFor( BookSide.Revision, "book.xhtml" ).SplitRatio == ratio );
            studio.CloseTestSession();
        } );

        Test( "Heading ID and printed-page navigation reveals spine and auxiliary resources in every book view",
            () =>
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
                foreach ( var scope in new[] { "current-html", "entire-epub" } )
                {
                    foreach ( var flow in new[] { "pages", "continuous" } )
                    {
                        foreach ( var document in book.AllDocuments )
                        {
                            studio.State.ViewFor( BookSide.Revision, document.Path ).Editor = editor == "view-code" ? EditorView.Code : editor == "view-split" ? EditorView.Split : EditorView.Design;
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
                            PumpPosition( studio );
                            var path = target == "target-heading" ? "second.xhtml" : "nav.xhtml";
                            Check( studio.State.ActivePath == path && studio.State.Scope == ( scope == "entire-epub" ? BookViewScope.EntireEpub : BookViewScope.CurrentHtml ) && studio.State.Editor == ( editor == "view-code" ? EditorView.Code : editor == "view-split" ? EditorView.Split : EditorView.Design ),
                                $"{editor}/{scope}/{flow}/{target}: {studio.GlobalStatus.Text}" );
                            if ( target == "page" )
                            {
                                Check( studio.PositionStatus.Text!.Contains( "EPUB p. ix" ) && studio.PositionStatus.Text.Contains( "¶2" ), studio.PositionStatus.Text! );
                            }

                            if ( editor != "view-code" )
                            {
                                var block = studio.EditorHost.GetVisualDescendants().OfType<Grid>().First( c => c.Tag is DocumentLocation { Side: BookSide.Revision } location && location.Path == path && ( ( target == "page" || target == "aux-text" ) ? location.ElementId == "aux-text" : location.ElementId == target ) );
                                var scroll = block.GetVisualAncestors().OfType<ScrollViewer>().First();
                                var y = block.TranslatePoint( default, scroll )!.Value.Y;
                                Check( y >= - 2 && y < scroll.Bounds.Height, $"Hidden target {target}: {y} / {scroll.Bounds.Height}" );
                            }
                        }
                    }
                }
            }

            Check( !studio.Session.HasDrafts && Preserved( book, bytes ) );
            studio.CloseTestSession();
        } );

        Test( "Explicit auxiliary navigation survives scope and project changes then yields to real wheel scrolling",
            () =>
        {
            var studio = OpenStudio( "edit" );
            var book = NavigationBook();
            Pump( studio.LoadBookAsync( BookSide.Revision, book ) );
            foreach ( var document in book.AllDocuments )
            {
                studio.State.ViewFor( BookSide.Revision, document.Path ).Editor = EditorView.Code;
            }

            Execute( studio, "view-code", "entire-epub" );
            var tree = Find<TreeView>( studio, "StudioBookTree" );
            tree.SelectedItem = TreeNodes( tree ).Single( n => n.Tag is ExplorerHeading { Location: { Path: "nav.xhtml", ElementId: "toc-heading" } } );
            Dispatcher.UIThread.RunJobs();
            PumpPosition( studio );
            Check( studio.State.ActivePath == "nav.xhtml" && !studio.PositionStatus.Text!.Contains( "Reading" ), studio.PositionStatus.Text! );
            Execute( studio, "current-html" );
            Check( studio.State.ActivePath == "nav.xhtml" );
            Execute( studio, "entire-epub" );
            var path = Path.Combine( temp, "auxiliary-navigation.bookproof" );
            Pump( studio.SaveProjectToAsync( path ) );
            Pump( studio.LoadProjectLiveAsync( path ) );
            studio.UpdateLayout();
            Check( studio.State.Scope == BookViewScope.EntireEpub && studio.State.ActivePath == "nav.xhtml" && studio.Views[ BookSide.Revision ].Editors.ContainsKey( "nav.xhtml" ) );
            var auxiliary = studio.Views[ BookSide.Revision ].Editors[ "nav.xhtml" ];
            var point = auxiliary.TranslatePoint( new Point( 20, Math.Min( 20, auxiliary.Bounds.Height / 2 ) ), studio )!.Value;
            studio.MouseWheel( point, new Vector( 0, 20 ), RawInputModifiers.None );
            Dispatcher.UIThread.RunJobs();
            studio.UpdateLayout();
            PumpPosition( studio );
            Check( studio.PositionStatus.Text!.Contains( "Reading" ) && studio.State.ReadingResources[ BookSide.Revision ] != "nav.xhtml", studio.PositionStatus.Text! );
            var reading = studio.State.ReadingResources[ BookSide.Revision ];
            Execute( studio, "current-html" );
            Check( studio.State.ActivePath == reading && !studio.Session.HasDrafts );
            studio.CloseTestSession();
        } );

        Test( "Whole-book source selection and invalid typing remain inside one explained resource boundary",
            () =>
        {
            var studio = OpenRevision( NavigationBook() );
            Execute( studio, "view-code", "entire-epub" );
            var first = studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ];
            var second = studio.Views[ BookSide.Revision ].Editors[ "second.xhtml" ];
            var preserved = second.Text;
            first.TextArea.Focus();
            KeyStroke( studio, Key.A, RawInputModifiers.Control, PhysicalKey.A, "a" );
            Check( first.SelectionLength == first.Text.Length && second.SelectionLength == 0 );
            var boundaries = studio.EditorHost.GetVisualDescendants().OfType<TextBlock>().Where( t => Avalonia.Automation.AutomationProperties.GetName( t )?.Contains( "resource boundary:" ) == true ).ToArray();
            Check( boundaries.Length == 2 && boundaries.All( t => Avalonia.Automation.AutomationProperties.GetHelpText( t )!.Contains( "not available here" ) ) );
            first.Text = "<html";
            Execute( studio, "view-split" );
            Check( studio.Session.Open( BookSide.Revision, "book.xhtml" ) is { Draft: "<html", Error: not null } && studio.Session.Open( BookSide.Revision, "second.xhtml" ).Draft == preserved );
            Check( studio.Session.Project.After!.GetDocumentSource( "book.xhtml" ) != "<html" && studio.Session.Project.After.GetDocumentSource( "second.xhtml" ) == preserved );
            studio.CloseTestSession();
        } );

        Test( "Split immediately labels invalid and updating previews without letting stale Design overwrite Code",
            () =>
        {
            var studio = OpenRevision( NavigationBook() );
            Execute( studio, "view-split" );
            var source = studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ];
            var original = source.Text;
            var buffer = studio.Session.Open( BookSide.Revision, "book.xhtml" );
            var stale = studio.EditorHost.GetVisualDescendants().OfType<TextBox>().First( t => t.Text?.Contains( "judgement of taste" ) == true );
            source.Text = "<html";
            var label = studio.EditorHost.GetVisualDescendants().OfType<TextBlock>().Single( t => t.Classes.Contains( "studio-preview-state" ) );
            Check( label.IsVisible && label.Text!.Contains( "last valid XHTML" ) && label.Text.Contains( "book.xhtml" ) );
            stale.Text = "Attempt from an old Design editor";
            Dispatcher.UIThread.RunJobs();
            Check( buffer.Draft == "<html" && stale.IsReadOnly );
            WaitForUi( () => !stale.GetVisualAncestors().Contains( studio ) );
            Check( buffer.Error is not null && buffer.Draft == "<html" && label.IsVisible );
            source.Text = original.Replace( "OCR error", "Recovered source" );
            Check( label.IsVisible && label.Text == "Updating Design preview…" );
            WaitForUi( () => !label.IsVisible );
            Check( !label.IsVisible && buffer.Error is null && buffer.Draft.Contains( "Recovered source" ) && studio.Session.Project.After!.GetDocumentSource( "book.xhtml" ) == original );
            Check( studio.EditorHost.GetVisualDescendants().OfType<TextBox>().Any( t => t.Text?.Contains( "Recovered source" ) == true ) );
            studio.CloseTestSession();
        } );
    }
}
