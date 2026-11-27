internal sealed partial class GuiSuite
{
    private void Synchronization()
    {
        Test( "Sync planning skips the leader and excluded panes and moves the PDF only to a resolved scan page",
            () =>
        {
            using var map = new NavigationMap( NavigationInput.Capture( NavigationBook(), [] ), NavigationInput.Capture( NavigationBook(), [] ) );
            var location = new DocumentLocation( BookSide.Original, "second.xhtml", "target-paragraph" );
            var all = SyncPlanner.Plan( map, SyncPanes.Original, SyncPanes.All, location, 1, new PageMapping(), 0 );
            Check( all.Targets is [ { Location: { Side: BookSide.Revision, Path: "second.xhtml" } } ] && all.PdfPage is null && all.Messages.Count == 1 );
            var books = SyncPlanner.Plan( map, SyncPanes.Original, SyncPanes.Original | SyncPanes.Revision, location, 1, new PageMapping(), 0 );
            Check( books.Targets.Count == 1 && books.PdfPage is null && books.Messages.Count == 0 );
            var excluded = SyncPlanner.Plan( map, SyncPanes.Original, SyncPanes.Original | SyncPanes.Pdf, location, 1, new PageMapping(), 0 );
            Check( excluded.Targets.Count == 0 && excluded.Messages.Count == 1 );
            var fromPdf = SyncPlanner.Plan( map, SyncPanes.Pdf, SyncPanes.All, null, PageMapping.MaximumOffset, new PageMapping(), 1 );
            Check( fromPdf.Targets.Count == 0 && fromPdf.PdfPage is null && fromPdf.Messages.Count == 2 );
        } );
        Test( "Synchronization group choices retain live editors drafts focus and excluded PDF position",
            () =>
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
                Check( studio.State.EffectiveSyncGroup == group );
                Check( ReferenceEquals( editor, studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ] ) && editor.IsKeyboardFocusWithin && buffer.Modified && buffer.Draft.Contains( "Group draft" ) );
                Check( CommandMenuItems( studio, id ).All( item => item.IsChecked ) && studio.Session.Project.PdfPage == page );
                Check( studio.SearchCommandsFor( "sync group" ).Any( c => c.Id == id ) );
            }
            Execute( studio, "sync-pdf-original" );
            Pump( studio.FollowLivePdfAsync() );
            Check( studio.Session.Project.PdfPage == page, "An excluded revision initiated PDF movement" );
            Execute( studio, "sync-books" );
            studio.Session.ShowPdfPage( 1 );
            Pump( studio.FollowLivePdfAsync() );
            Check( studio.Session.Project.PdfPage == 1, "Excluded PDF moved" );
            Execute( studio, "two-way" );
            Check( studio.State.EffectiveSyncGroup == SyncPanes.Books );
            studio.CloseTestSession();
        } );

        Test( "Manual synchronization aligns across resources only on demand and preserves leader focus",
            () =>
        {
            var studio = OpenBooks( NavigationBook(), NavigationBook() );
            Execute( studio, "sync-manual", "sync-books" );
            studio.ActivateBookSource( BookSide.Original, "book.xhtml" );
            Execute( studio, "view-code" );
            studio.ActivateBookSource( BookSide.Revision, "second.xhtml" );
            Execute( studio, "view-code" );
            var leader = studio.Views[ BookSide.Revision ].Editors[ "second.xhtml" ];
            leader.TextArea.Focus();
            var offset = leader.Text.IndexOf( "Target <span", StringComparison.Ordinal ) + 2;
            leader.CaretOffset = offset;
            Dispatcher.UIThread.RunJobs();
            Check( studio.State.ActiveResources[ BookSide.Original ] == "book.xhtml" );
            Execute( studio, "sync-now" );
            Check( studio.State.ActiveResources[ BookSide.Original ] == "second.xhtml",
                $"{studio.GlobalStatus.Text}; caret={studio.State.ViewFor( BookSide.Revision, "second.xhtml" ).Position}; reading={studio.State.ReadingResources.GetValueOrDefault( BookSide.Revision )}" );
            Check( ReferenceEquals( leader, studio.Views[ BookSide.Revision ].Editors[ "second.xhtml" ] ) && leader.IsKeyboardFocusWithin && leader.CaretOffset == offset, "Leader was replaced or lost focus" );
            Check( studio.State.ViewFor( BookSide.Original, "second.xhtml" ).Position is { ElementId: "target-paragraph", TextOffset: 2 } );
            var original = studio.State.ViewFor( BookSide.Original, "second.xhtml" ).Position;
            leader.CaretOffset = leader.Text.IndexOf( "Paragraph 10", StringComparison.Ordinal );
            Pump( () => studio.SynchronizationTask );
            Check( studio.State.ViewFor( BookSide.Original, "second.xhtml" ).Position == original, "Manual caret movement repositioned the peer" );
            var path = Path.Combine( temp, "manual-sync.bookproof" );
            Pump( studio.SaveProjectToAsync( path ) );
            var restored = OpenStudio();
            Pump( restored.LoadProjectLiveAsync( path ) );
            Check( restored.State.EffectiveSyncMode == SynchronizationMode.Manual && restored.State.EffectiveSyncGroup == SyncPanes.Books );
            restored.CloseTestSession();
            studio.CloseTestSession();
        } );
        Test( "Locked synchronization follows semantic caret and scrolling without replacing either current editor",
            () =>
        {
            var ( studio, leader ) = OpenLockedSecondChapter();
            var peer = studio.Views[ BookSide.Original ].Editors[ "second.xhtml" ];
            var offset = leader.Text.IndexOf( "Paragraph 20", StringComparison.Ordinal ) + 5;
            studio.Views[ BookSide.Revision ].ScrollCodeLine( leader, offset, 0 );
            studio.UpdateLayout();
            Dispatcher.UIThread.RunJobs();
            Check( leader.TextArea.Focus(), "The revealed Code resource could not receive keyboard focus" );
            leader.CaretOffset = offset;
            Pump( () => studio.SynchronizationTask );
            Check( studio.State.ViewFor( BookSide.Original, "second.xhtml" ).Position?.TextOffset == 5,
                $"{studio.GlobalStatus.Text}; leader={studio.State.ViewFor( BookSide.Revision, "second.xhtml" ).Position}; peer={studio.State.ViewFor( BookSide.Original, "second.xhtml" ).Position}; reading={studio.State.ViewFor( BookSide.Revision, "second.xhtml" ).CodeReading}; logical={studio.State.ViewFor( BookSide.Revision, "second.xhtml" ).Reading}; leaderY={SourceScrollY( leader )}; current={ReferenceEquals( leader, studio.Views[ BookSide.Revision ].Editors[ "second.xhtml" ] )}; task={studio.SynchronizationTask.Status}" );
            Check( leader.IsKeyboardFocusWithin && peer.CaretOffset == offset && ReferenceEquals( peer, studio.Views[ BookSide.Original ].Editors[ "second.xhtml" ] ) );
            ScrollSource( leader, leader.TextArea.TextView.DefaultLineHeight * 25 );
            SettleSynchronization( studio );
            Check( SourceScrollY( leader ) > 0 && SourceScrollY( peer ) > 0 && Math.Abs( SourceScrollY( peer ) - SourceScrollY( leader ) ) < 2,
                $"Locked source scrolling failed: leader={SourceScrollY( leader )}, peer={SourceScrollY( peer )}; native={leader.VerticalOffset}/{peer.VerticalOffset}; reading={studio.State.ViewFor( BookSide.Revision, "second.xhtml" ).CodeReading}/{studio.State.ViewFor( BookSide.Original, "second.xhtml" ).CodeReading}; {studio.GlobalStatus.Text}" );
            Execute( studio, "sync-manual" );
            var y = SourceScrollY( peer );
            ScrollSource( leader, 0 );
            Dispatcher.UIThread.RunJobs();
            Pump( () => studio.SynchronizationTask );
            Check( Math.Abs( SourceScrollY( peer ) - y ) < 2 );
            studio.CloseTestSession();
        } );
        Test( "Locked synchronization keeps following the caret when scrolling returns to the same reading",
            () =>
        {
            var ( studio, leader ) = OpenLockedSecondChapter();
            var lineHeight = leader.TextArea.TextView.DefaultLineHeight;
            ScrollSource( leader, lineHeight * 12 );
            SettleSynchronization( studio );
            var reading = studio.State.ViewFor( BookSide.Revision, "second.xhtml" ).CodeReading;
            Check( reading?.Location.BlockIndex is not null, "Scrolling the leader recorded no Code reading" );
            Check( leader.TextArea.Focus(), "The Code resource could not receive keyboard focus" );
            leader.CaretOffset = leader.Text.IndexOf( "Paragraph 14", StringComparison.Ordinal ) + 5;
            Dispatcher.UIThread.RunJobs();

            // A layout pass may move the viewport and restore it before its reading is taken; the caret still leads.
            ScrollSource( leader, lineHeight * 20 );
            ScrollSource( leader, lineHeight * 12 );
            Pump( () => studio.SynchronizationTask );
            Check( studio.State.ViewFor( BookSide.Revision, "second.xhtml" ).CodeReading == reading,
                $"The restored viewport changed the reading: {reading} -> {studio.State.ViewFor( BookSide.Revision, "second.xhtml" ).CodeReading}" );
            Check( studio.State.ViewFor( BookSide.Original, "second.xhtml" ).Position is { TextOffset: 5, BlockIndex: 15 },
                $"An unmoved reading replaced the caret: peer={studio.State.ViewFor( BookSide.Original, "second.xhtml" ).Position}; {studio.GlobalStatus.Text}" );
            studio.CloseTestSession();
        } );
        Test( "Manual synchronization supports every PDF pair and leaves the excluded book editor untouched",
            () =>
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
                Check( studio.Session.Project.PdfPage == 2, studio.GlobalStatus.Text! );
                Check( ReferenceEquals( excluded, studio.Views[ excludedSide ].Editors[ ( ( DocumentLocation ) excluded.Tag! ).Path ] ) && studio.State.ViewFor( excludedSide, ( ( DocumentLocation ) excluded.Tag! ).Path ).Position == before && leader.IsKeyboardFocusWithin );
                studio.ActivatePdfSource();
                studio.Session.ShowPdfPage( 1 );
                Execute( studio, "sync-now" );
                Check( studio.State.ViewFor( leaderSide, ( ( DocumentLocation ) leader.Tag! ).Path ).Position?.BlockIndex is not null, studio.GlobalStatus.Text! );
                Check( studio.State.ViewFor( excludedSide, ( ( DocumentLocation ) excluded.Tag! ).Path ).Position == before && studio.State.PdfFocused );
            }
            Execute( studio, "sync-all" );
            studio.ActivatePdfSource();
            studio.Session.ShowPdfPage( 2 );
            Execute( studio, "sync-now" );
            Check( studio.State.ViewFor( BookSide.Original, "original.html" ).Position?.BlockIndex is not null && studio.State.ViewFor( BookSide.Revision, "book.xhtml" ).Position?.BlockIndex is not null );
            studio.CloseTestSession();
        } );
        Test( "Synchronization retains invalid drafts and reports unavailable or ambiguous page anchors",
            () =>
        {
            var studio = StartupDemo();
            Execute( studio, "three-way", "sync-manual" );
            studio.ActivateBookSource( BookSide.Revision, "book.xhtml" );
            Execute( studio, "view-code" );
            var buffer = studio.Session.Open( BookSide.Revision, "book.xhtml" );
            studio.Session.UpdateDraft( buffer, "<html" );
            var editor = studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ];
            editor.TextArea.Focus();
            editor.CaretOffset = 3;
            var page = studio.Session.Project.PdfPage;
            Execute( studio, "sync-now" );
            Check( buffer.Draft == "<html" && buffer.Error is not null && studio.Session.Project.PdfPage == page && studio.GlobalStatus.Text!.Contains( "invalid" ) );
            studio.ActivatePdfSource();
            Execute( studio, "sync-now" );
            Check( buffer.Draft == "<html" && studio.GlobalStatus.Text!.Contains( "invalid Code draft retained" ) );
            Execute( studio, "sync-books", "sync-now" );
            Check( studio.GlobalStatus.Text!.Contains( "outside" ) );
            studio.CloseTestSession();
        } );

        Test( "Locked synchronization preserves semantic Design anchors through different zoom wrapping and both flows",
            () =>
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
                var leader = studio.EditorHost.GetVisualDescendants().OfType<Grid>().Single( c => c.Tag is DocumentLocation { Side: BookSide.Revision, Path: "second.xhtml" } && c.Children.OfType<SelectableTextBlock>().Any( t => t.Text?.StartsWith( "Paragraph 20:" ) == true || t.Inlines?.OfType<Run>().Any( r => r.Text?.StartsWith( "Paragraph 20:" ) == true ) == true ) );
                var scroll = leader.GetVisualAncestors().OfType<ScrollViewer>().First();
                scroll.Offset = new( 0, leader.TranslatePoint( default, ( Control ) scroll.Content! )!.Value.Y + leader.Bounds.Height * .3 );
                SettleSynchronization( studio );
                var reading = studio.State.ViewFor( BookSide.Revision, "second.xhtml" ).Reading!;
                var peer = studio.State.ViewFor( BookSide.Original, "second.xhtml" ).Reading;
                Check( peer is not null && peer.Location.BlockIndex == reading.Location.BlockIndex && Math.Abs( peer.Fraction - reading.Fraction ) < .01, studio.GlobalStatus.Text! );
                Check( studio.State.ActiveSide == BookSide.Revision && studio.State.ReadingResources[ BookSide.Original ] == "second.xhtml" );
            }
            studio.CloseTestSession();
        } );
        Test( "Locked PDF page navigation leads only selected sources and manual shortcut aligns on demand",
            () =>
        {
            var studio = StartupDemo();
            Execute( studio, "three-way", "sync-pdf-revision", "sync-locked" );
            var original = studio.EditorHost.GetVisualDescendants().OfType<SelectableTextBlock>().First( t => t.Tag is DocumentLocation { Side: BookSide.Original } );
            var before = studio.State.ViewFor( BookSide.Original, "original.html" ).Position;
            var pdfBytes = studio.Session.Project.PdfContent;
            Execute( studio, "pdf-previous" );
            Pump( () => studio.SynchronizationTask );
            Check( studio.Session.Project.PdfPage == 1 && studio.State.ViewFor( BookSide.Revision, "book.xhtml" ).Position is { BlockIndex: 1 },
                $"{studio.GlobalStatus.Text}; PDF={studio.Session.Project.PdfPage}; position={studio.State.ViewFor( BookSide.Revision, "book.xhtml" ).Position}" );
            Check( studio.State.ViewFor( BookSide.Original, "original.html" ).Position == before && original.GetVisualAncestors().Any() );
            Execute( studio, "sync-manual", "pdf-next" );
            Pump( () => studio.SynchronizationTask );
            Check( studio.State.ViewFor( BookSide.Revision, "book.xhtml" ).Position?.BlockIndex == 1, "Manual PDF navigation moved a peer" );
            KeyStroke( studio, Key.J, RawInputModifiers.Control | RawInputModifiers.Shift, PhysicalKey.J, "J" );
            Pump( () => studio.SynchronizationTask );
            Check( studio.State.ViewFor( BookSide.Revision, "book.xhtml" ).Position?.BlockIndex == 2 && studio.State.PdfFocused, studio.GlobalStatus.Text! );
            Check( CommandMenuItems( studio, "sync-manual" ).All( item => item.IsChecked ) && CommandMenuItems( studio, "sync-pdf-revision" ).All( item => item.IsChecked ) );
            Check( pdfBytes.SequenceEqual( studio.Session.Project.PdfContent ) && !studio.Session.HasDrafts );
            if ( Environment.GetEnvironmentVariable( "BOOKPROOF_CAPTURE_DIR" ) is { Length: > 0 } captures )
            {
                Directory.CreateDirectory( captures );
                Execute( studio, "sync" );
                var button = studio.Commands[ "sync" ].OfType<Button>().Single( b => b.ContextMenu is not null );
                Dispatcher.UIThread.RunJobs();
                studio.CaptureRenderedFrame()?.Save( Path.Combine( captures, "synchronization-options.png" ), Avalonia.Media.Imaging.PngBitmapEncoderOptions.Default );
                button.ContextMenu!.Close();
            }
            studio.CloseTestSession();
        } );

        Test( "Selected change locates exact Code ranges in both sources Correction and Inspector without stealing focus",
            () =>
        {
            var studio = StartupDemo();
            Execute( studio, "three-way" );
            studio.ActivateBookSource( BookSide.Original, "original.html" );
            Execute( studio, "view-code" );
            studio.ActivateBookSource( BookSide.Revision, "book.xhtml" );
            Execute( studio, "view-code" );
            var leader = studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ];
            leader.TextArea.Focus();
            var list = Find<ListBox>( studio, "StudioChanges" );
            list.SelectedIndex = list.ItemCount - 1;
            list.SelectedIndex = 0;
            Dispatcher.UIThread.RunJobs();
            Pump( studio.SelectedChangeTask );
            var change = ( TextChange ) list.SelectedItem!;
            var original = studio.Views[ BookSide.Original ].Editors[ "original.html" ];
            Check( original.SelectedText == change.BeforeText && leader.SelectedText == change.AfterText, studio.GlobalStatus.Text! );
            Check( leader.IsKeyboardFocusWithin && ReferenceEquals( leader, studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ] ) && studio.State.ActiveSide == BookSide.Revision );
            Check( Find<TextBox>( studio, "StudioAfterChange" ).Text == change.AfterText && Find<TextBlock>( studio, "StudioSelectedChangeDetails" ).Text!.Contains( "Change " + change.Number ) );
            Check( Find<TextBlock>( studio, "StudioSelectedChangeDetails" ).Text!.Contains( "original.html" ) && studio.Session.Project.PdfPage == 2 && !studio.Session.HasDrafts );
            var before = studio.State.ViewFor( BookSide.Original, "original.html" ).Position;
            var page = studio.Session.Project.PdfPage;
            Execute( studio, "sync-manual", "next" );
            Pump( studio.SelectedChangeTask );
            Check( studio.State.ViewFor( BookSide.Original, "original.html" ).Position == before && studio.Session.Project.PdfPage == page && leader.IsKeyboardFocusWithin );
            studio.CloseTestSession();
        } );
        Test( "Selected change navigates cross-file Design anchors in both flows and both book scopes",
            () =>
        {
            var studio = OpenStudio();
            Pump( studio.LoadBookAsync( BookSide.Original, NavigationBook() ) );
            var revised = Task.Run( async () =>
                    {
                        var book = NavigationBook();
                        await book.ReplaceDocumentSourceAsync( "second.xhtml", book.GetDocumentSource( "second.xhtml" ).Replace( "Paragraph 20:", "Paragraph twenty:" ) );
                        return book;
                    } ).GetAwaiter().GetResult();
            Pump( studio.LoadBookAsync( BookSide.Revision, revised ) );
            Execute( studio, "sync-books" );
            foreach ( var flow in new[] { "pages", "continuous" } )
            {
                foreach ( var scope in new[] { "current-html", "entire-epub" } )
                {
                    Pump( studio.ExecuteAsync( flow ) );
                    Pump( studio.ExecuteAsync( scope ) );
                    var list = Find<ListBox>( studio, "StudioChanges" );
                    list.SelectedIndex = - 1;
                    list.SelectedIndex = 0;
                    Dispatcher.UIThread.RunJobs();
                    Pump( studio.SelectedChangeTask );
                    studio.UpdateLayout();
                    Check( studio.State.ActiveResources[ BookSide.Original ] == "second.xhtml" && studio.State.ActiveResources[ BookSide.Revision ] == "second.xhtml", studio.GlobalStatus.Text! );
                    var flows = studio.EditorHost.GetVisualDescendants().OfType<DocumentFlowPanel>().ToArray();
                    Check( flows.Length == 2 && flows.All( f => f.SelectedChangeBlock?.Tag is DocumentLocation { Path: "second.xhtml" } ), studio.GlobalStatus.Text! );
                    Check( flows.All( f => f.GetVisualAncestors().OfType<ScrollViewer>().First().Offset.Y > 0 ) );
                }
            }

            if ( Environment.GetEnvironmentVariable( "BOOKPROOF_CAPTURE_DIR" ) is { Length: > 0 } captures )
            {
                Directory.CreateDirectory( captures );
                studio.CaptureRenderedFrame()?.Save( Path.Combine( captures, "selected-change-navigation.png" ), Avalonia.Media.Imaging.PngBitmapEncoderOptions.Default );
            }
            studio.CloseTestSession();
        } );
        Test( "Selected change retains pending revision drafts and locates committed footnotes independently",
            () =>
        {
            var studio = StartupDemo();
            studio.ActivateBookSource( BookSide.Revision, "book.xhtml" );
            Execute( studio, "view-code" );
            var buffer = studio.Session.Open( BookSide.Revision, "book.xhtml" );
            studio.Session.UpdateDraft( buffer, buffer.Draft.Replace( "OCR error", "Pending editor text" ) );
            var draft = buffer.Draft;
            var editor = studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ];
            editor.TextArea.Focus();
            editor.Select( 10, 4 );
            var caret = editor.CaretOffset;
            Execute( studio, "next" );
            Pump( studio.SelectedChangeTask );
            Check( buffer.Draft == draft && buffer.Modified && editor.CaretOffset == caret && editor.SelectionLength == 4 && editor.IsKeyboardFocusWithin );
            Check( studio.GlobalStatus.Text!.Contains( "drafts retained" ) && Find<TextBlock>( studio, "StudioSelectedChangeDetails" ).Text!.Contains( "revision drafts not located" ) );
            buffer.Discard();
            Execute( studio, "compare-notes" );
            studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ].TextArea.Focus();
            var list = Find<ListBox>( studio, "StudioChanges" );
            Check( list.ItemCount == 1 );
            list.SelectedIndex = - 1;
            list.SelectedIndex = 0;
            Dispatcher.UIThread.RunJobs();
            Pump( studio.SelectedChangeTask );
            Check( studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ].SelectedText == "may" && studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ].IsKeyboardFocusWithin,
                studio.GlobalStatus.Text! );
            Check( studio.State.ViewFor( BookSide.Revision, "book.xhtml" ).Position?.BlockIndex == 5 );
            studio.CloseTestSession();
        } );

        Test( "Selected change retains Code presentation typing focus and active tab across a file boundary",
            () =>
        {
            var studio = OpenStudio();
            Pump( studio.LoadBookAsync( BookSide.Original, NavigationBook() ) );
            var revised = Task.Run( async () =>
                    {
                        var book = NavigationBook();
                        await book.ReplaceDocumentSourceAsync( "second.xhtml", book.GetDocumentSource( "second.xhtml" ).Replace( "Paragraph 20:", "Paragraph twenty:" ) );
                        return book;
                    } ).GetAwaiter().GetResult();
            Pump( studio.LoadBookAsync( BookSide.Revision, revised ) );
            studio.ActivateBookSource( BookSide.Original, "book.xhtml" );
            Execute( studio, "view-code" );
            studio.ActivateBookSource( BookSide.Revision, "book.xhtml" );
            Execute( studio, "view-code" );
            studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ].TextArea.Focus();
            var list = Find<ListBox>( studio, "StudioChanges" );
            list.SelectedIndex = - 1;
            list.SelectedIndex = 0;
            Dispatcher.UIThread.RunJobs();
            Pump( studio.SelectedChangeTask );
            Check( studio.Views[ BookSide.Original ].Editors.TryGetValue( "second.xhtml", out var original ) && original.IsReadOnly, studio.GlobalStatus.Text! );
            Check( studio.Views[ BookSide.Revision ].Editors.TryGetValue( "second.xhtml", out var revision ) && revision.IsKeyboardFocusWithin && revision.SelectedText == "twenty", studio.GlobalStatus.Text! );
            Check( studio.DocumentTabs.SelectedItem is TabItem { Tag: BookSide.Revision } && studio.State.ActivePath == "second.xhtml" );
            Check( studio.StyleSelection is { Side: BookSide.Revision, Path: "second.xhtml" } && Find<TextBlock>( studio, "StudioParagraphTag" ).Text == "p" );
            studio.CloseTestSession();
        } );

        Test( "Selected change locates external notes in both scopes without changing the visible scope",
            () =>
        {
            Book ExternalNote( string text ) => Task.Run( async () =>
            {
                var book = NavigationBook();
                await book.ReplaceDocumentSourceAsync( "nav.xhtml", "<html xmlns='http://www.w3.org/1999/xhtml' xmlns:epub='http://www.idpf.org/2007/ops'><head><title>Notes</title></head><body><aside id='outside' epub:type='footnote'><p>" + text + " note.</p></aside></body></html>" );
                return book;
            } ).GetAwaiter().GetResult();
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

                        var list = Find<ListBox>( studio, "StudioChanges" );
                        Check( list.ItemCount == 1 );
                        list.SelectedIndex = - 1;
                        list.SelectedIndex = 0;
                        Dispatcher.UIThread.RunJobs();
                        Pump( studio.SelectedChangeTask );
                        Check( studio.State.Scope == BookViewScope.EntireEpub && studio.State.ActiveResources[ BookSide.Original ] == "nav.xhtml" && studio.State.ActiveResources[ BookSide.Revision ] == "nav.xhtml",
                            $"{editor}/{flow}/{scope}: {studio.GlobalStatus.Text}; original={studio.State.ActiveResources[ BookSide.Original ]}, revision={studio.State.ActiveResources[ BookSide.Revision ]}" );
                        Check( studio.State.ViewFor( BookSide.Revision, "nav.xhtml" ).Selection?.Active.BlockIndex == 0 );
                        if ( editor != EditorView.Code && scope == "entire-epub" )
                        {
                            Check( studio.EditorHost.GetVisualDescendants().OfType<TextBlock>().Any( t => t.Text == "nav.xhtml · Auxiliary HTML · outside the spine" ) );
                        }
                    }
                }
            }

            var before = studio.State.ViewFor( BookSide.Revision, "nav.xhtml" ).Position;
            var invalid = studio.Session.Open( BookSide.Revision, "book.xhtml" );
            studio.Session.UpdateDraft( invalid, "<html" );
            var changes = Find<ListBox>( studio, "StudioChanges" );
            changes.SelectedIndex = - 1;
            changes.SelectedIndex = 0;
            Dispatcher.UIThread.RunJobs();
            Pump( studio.SelectedChangeTask );
            Check( invalid.Draft == "<html" && studio.State.ViewFor( BookSide.Revision, "nav.xhtml" ).Position == before && studio.GlobalStatus.Text!.Contains( "Revision drafts retained" ) );
            Check( bytes.All( r => studio.Session.Project.Before.Resources[ r.Key ].SequenceEqual( r.Value ) ) );
            studio.CloseTestSession();
        } );

        Test( "Previous Next change shortcuts cross files and scopes respect filters and never edit Code",
            () =>
        {
            var studio = OpenStudio();
            Pump( studio.LoadBookAsync( BookSide.Original, NavigationBook() ) );
            var revised = Task.Run( async () =>
                    {
                        var book = NavigationBook();
                        await book.ReplaceDocumentSourceAsync( "book.xhtml", book.GetDocumentSource( "book.xhtml" ).Replace( "OCR error", "OCR mistake" ) );
                        await book.ReplaceDocumentSourceAsync( "second.xhtml", book.GetDocumentSource( "second.xhtml" ).Replace( "Paragraph 20:", "Paragraph twenty:" ) );
                        return book;
                    } ).GetAwaiter().GetResult();
            Pump( studio.LoadBookAsync( BookSide.Revision, revised ) );
            studio.ActivateBookSource( BookSide.Revision, "book.xhtml" );
            Execute( studio, "view-code" );
            var list = Find<ListBox>( studio, "StudioChanges" );
            Check( list.ItemCount == 2 );
            foreach ( var scope in new[] { "current-html", "entire-epub" } )
            {
                Pump( studio.ExecuteAsync( scope ) );
                list.SelectedIndex = - 1;
                Execute( studio, "next" );
                Check( studio.State.ActivePath == "book.xhtml" && ( ( TextChange ) list.SelectedItem! ).AfterText == "mistake" );
                studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ].TextArea.Focus();
                var input = studio.Session.Project.After!.Documents.ToDictionary( d => d.Path, d => d.Serialize() );
                KeyStroke( studio, Key.Down, RawInputModifiers.Alt, PhysicalKey.ArrowDown, null );
                Pump( studio.ChangeShortcutTask );
                Check( studio.State.ActivePath == "second.xhtml" && ( ( TextChange ) list.SelectedItem! ).AfterText == "twenty",
                    $"{scope}: {studio.GlobalStatus.Text}; path={studio.State.ActivePath}; selected={list.SelectedIndex}; drafts={studio.Session.HasDrafts}" );
                Check( studio.Views[ BookSide.Revision ].Editors[ "second.xhtml" ].IsKeyboardFocusWithin && !studio.Session.HasDrafts && input.All( p => studio.Session.Project.After.GetDocumentSource( p.Key ) == p.Value ),
                    "Alt+Down edited source or lost input focus" );
                Execute( studio, "next" );
                Check( studio.GlobalStatus.Text == "Last visible change", $"{scope}: {studio.GlobalStatus.Text}" );
                KeyStroke( studio, Key.Up, RawInputModifiers.Alt, PhysicalKey.ArrowUp, null );
                Pump( studio.ChangeShortcutTask );
                Check( studio.State.ActivePath == "book.xhtml" && ( ( TextChange ) list.SelectedItem! ).AfterText == "mistake" );
                Execute( studio, "previous" );
                Check( studio.GlobalStatus.Text == "First visible change", $"{scope}: {studio.GlobalStatus.Text}" );
            }
            Execute( studio, "reviewed" );
            Find<ComboBox>( studio, "StudioReviewFilter" ).SelectedIndex = 1;
            Dispatcher.UIThread.RunJobs();
            Check( list.ItemCount == 1 );
            list.SelectedIndex = - 1;
            Execute( studio, "next" );
            Check( ( ( TextChange ) list.SelectedItem! ).AfterText == "twenty" );
            Find<TextBox>( studio, "StudioChangeSearch" ).Text = "missing query";
            Dispatcher.UIThread.RunJobs();
            Check( list.ItemCount == 0 && studio.Commands[ "next" ].All( c => !c.IsEnabled ) );
            Check( studio.SearchCommandsFor( "Next change" ).Single().DisabledReason is not null );
            Execute( studio, "next" );
            Check( studio.GlobalStatus.Text!.Contains( "No changes match" ) );
            studio.CloseTestSession();
        } );

        Test( "Linked element selection maps reverse Code and Design ranges without moving typing focus",
            () =>
        {
            var studio = OpenRevision( NavigationBook() );
            studio.ActivateBookSource( BookSide.Revision, "second.xhtml" );
            Execute( studio, "view-split" );
            var code = studio.Views[ BookSide.Revision ].Editors[ "second.xhtml" ];
            code.TextArea.Focus();
            var start = code.Text.IndexOf( "inline anchor</span>", StringComparison.Ordinal );
            var end = start + 13;
            code.TextArea.Selection = AvaloniaEdit.Editing.Selection.Create( code.TextArea, end, start );
            code.CaretOffset = start;
            Dispatcher.UIThread.RunJobs();
            studio.UpdateLayout();
            var cell = studio.EditorHost.GetVisualDescendants().OfType<Grid>().Single( c => c.Tag is DocumentLocation { Side: BookSide.Revision, ElementId: "target-paragraph" } );
            var flow = cell.GetVisualAncestors().OfType<DocumentFlowPanel>().First();
            var display = cell.Children.OfType<SelectableTextBlock>().Single();
            Check( flow.SelectedElementBlock == cell && code.IsKeyboardFocusWithin );
            Check( display.SelectionStart == 20 && display.SelectionEnd == 7 && studio.State.ViewFor( BookSide.Revision, "second.xhtml" ).Selection?.Direction == SelectionDirection.Backward );
            Check( Find<TextBlock>( studio, "StudioParagraphStructure" ).Text!.Contains( "span" ) && Find<TextBlock>( studio, "StudioParagraphStructure" ).Text!.Contains( "inline-anchor" ) );
            code.Select( start + 3, 0 );
            code.CaretOffset = start + 3;
            Dispatcher.UIThread.RunJobs();
            Check( display.SelectionStart == 7 && display.SelectionEnd == 20 && studio.State.ViewFor( BookSide.Revision, "second.xhtml" ).Selection?.Direction == SelectionDirection.None );
            var edit = cell.Children.OfType<TextBox>().Single();
            display.IsVisible = false;
            edit.IsVisible = true;
            edit.Focus();
            edit.SelectionStart = 6;
            edit.SelectionEnd = 0;
            edit.CaretIndex = 0;
            Dispatcher.UIThread.RunJobs();
            Check( edit.IsKeyboardFocusWithin && code.SelectedText == "Target" && code.CaretOffset == code.Text.IndexOf( "Target <span", StringComparison.Ordinal ) );
            var outer = code.GetVisualAncestors().OfType<ScrollViewer>().First( s => s.Content is StackPanel );
            Check( outer.Offset.Y > 0, "Design selection did not navigate the whole-book source viewport" );
            var view = code.TextArea.TextView;
            var caret = view.TranslatePoint( view.GetVisualPosition( code.TextArea.Caret.Position, AvaloniaEdit.Rendering.VisualYPosition.LineMiddle ) - view.ScrollOffset, outer )!.Value;
            Check( caret.X >= 0 && caret.X <= outer.Bounds.Width && caret.Y >= 0 && caret.Y <= outer.Bounds.Height, "The mapped source caret is clipped outside its viewport" );
            if ( Environment.GetEnvironmentVariable( "BOOKPROOF_CAPTURE_DIR" ) is { Length: > 0 } captures )
            {
                Directory.CreateDirectory( captures );
                studio.CaptureRenderedFrame()?.Save( Path.Combine( captures, "linked-element-selection.png" ), Avalonia.Media.Imaging.PngBitmapEncoderOptions.Default );
            }

            Check( studio.State.ViewFor( BookSide.Revision, "second.xhtml" ).Selection?.Direction == SelectionDirection.Backward && Find<TextBlock>( studio, "StudioParagraphTag" ).Text == "p" );
            Check( !studio.Session.HasDrafts && studio.State.ViewFor( BookSide.Revision, "second.xhtml" ).ActiveSubview == EditorView.Design );
            Execute( studio, "view-design" );
            var designOnly = studio.EditorHost.GetVisualDescendants().OfType<TextBox>().Single( t => t.IsVisible && t.Text == "Target inline anchor." );
            designOnly.SelectionStart = designOnly.SelectionEnd = designOnly.CaretIndex = 10;
            Dispatcher.UIThread.RunJobs();
            Check( !studio.Views.Editors.Any() && Find<TextBlock>( studio, "StudioParagraphStructure" ).Text!.Contains( "inline-anchor" ) );
            studio.CloseTestSession();
        } );
        Test( "Linked element selection refreshes valid previews and never maps an invalid draft to source",
            () =>
        {
            var studio = OpenRevision( NavigationBook() );
            studio.ActivateBookSource( BookSide.Revision, "second.xhtml" );
            Execute( studio, "view-split" );
            var code = studio.Views[ BookSide.Revision ].Editors[ "second.xhtml" ];
            var buffer = studio.Session.Open( BookSide.Revision, "second.xhtml" );
            code.TextArea.Focus();
            code.Text = code.Text.Replace( "Target <span", "Draft target <span" );
            code.CaretOffset = code.Text.IndexOf( "Draft target", StringComparison.Ordinal ) + 2;
            Settle( studio );
            var target = studio.EditorHost.GetVisualDescendants().OfType<Grid>().Single( c => c.Tag is DocumentLocation { Side: BookSide.Revision, ElementId: "target-paragraph" } );
            Check( target.GetVisualAncestors().OfType<DocumentFlowPanel>().First().SelectedElementBlock == target && code.IsKeyboardFocusWithin && buffer.Modified && buffer.Error is null );
            Check( !studio.Session.Project.After!.GetDocumentSource( "second.xhtml" ).Contains( "Draft target" ) );
            code.Text = "<html";
            code.CaretOffset = 2;
            Settle( studio );
            var caret = code.CaretOffset;
            var preview = studio.EditorHost.GetVisualDescendants().OfType<SelectableTextBlock>().Single( c => c.Tag is DocumentLocation { Side: BookSide.Revision, ElementId: "target-paragraph" } );
            preview.SelectionStart = 0;
            preview.SelectionEnd = 4;
            Dispatcher.UIThread.RunJobs();
            Check( buffer.Draft == "<html" && buffer.Error is not null && code.Text == "<html" && code.CaretOffset == caret );
            studio.CloseTestSession();
        } );
        Test( "Linked element selection supports a read-only original without changing either book",
            () =>
        {
            var studio = OpenBooks( NavigationBook(), NavigationBook() );
            Execute( studio, "sync-manual" );
            var before = studio.Session.Project.Before!.Resources.ToDictionary( p => p.Key, p => p.Value.ToArray() );
            studio.ActivateBookSource( BookSide.Original, "second.xhtml" );
            Execute( studio, "view-split" );
            var code = studio.Views[ BookSide.Original ].Editors[ "second.xhtml" ];
            code.TextArea.Focus();
            code.CaretOffset = code.Text.IndexOf( "inline anchor</span>", StringComparison.Ordinal ) + 3;
            Dispatcher.UIThread.RunJobs();
            var display = studio.EditorHost.GetVisualDescendants().OfType<SelectableTextBlock>().Single( c => c.Tag is DocumentLocation { Side: BookSide.Original, ElementId: "target-paragraph" } );
            Check( code.IsReadOnly && display.GetVisualAncestors().OfType<DocumentFlowPanel>().First().SelectedElementBlock == display );
            display.SelectionStart = display.SelectionEnd = 0;
            display.SelectionStart = 7;
            display.SelectionEnd = 20;
            Dispatcher.UIThread.RunJobs();
            Check( code.SelectedText == "inline anchor" && code.IsReadOnly );
            Check( !studio.Session.HasDrafts && before.All( p => studio.Session.Project.Before.Resources[ p.Key ].SequenceEqual( p.Value ) ) );
            studio.CloseTestSession();
        } );

        Test( "Split scrolling follows semantic positions in both directions without moving selection or focus",
            () =>
        {
            var studio = OpenRevision( NavigationBook() );
            Execute( studio, "current-html" );
            studio.ActivateBookSource( BookSide.Revision, "second.xhtml" );
            Execute( studio, "view-split" );
            var code = studio.Views[ BookSide.Revision ].Editors[ "second.xhtml" ];
            code.TextArea.Focus();
            code.CaretOffset = code.Text.IndexOf( "Paragraph 1:", StringComparison.Ordinal );
            var caret = code.CaretOffset;
            var selection = code.SelectionLength;
            foreach ( var flowName in new[] { "pages", "continuous" } )
            {
                Pump( studio.ExecuteAsync( flowName ) );
                code = studio.Views[ BookSide.Revision ].Editors[ "second.xhtml" ];
                code.TextArea.Focus();
                Settle( studio );
                var block = studio.EditorHost.GetVisualDescendants().OfType<Grid>().Single( c => c.Tag is DocumentLocation { ElementId: "target-paragraph" } );
                var scroll = block.GetVisualAncestors().OfType<ScrollViewer>().First();
                var line = code.Document.GetLineByOffset( code.Text.IndexOf( "Paragraph 15:", StringComparison.Ordinal ) ).LineNumber;
                ScrollSource( code, ( line - 1 ) * code.TextArea.TextView.DefaultLineHeight );
                studio.UpdateLayout();
                Dispatcher.UIThread.RunJobs();
                Check( scroll.Offset.Y > 0 && studio.State.ViewFor( BookSide.Revision, "second.xhtml" ).DesignReading?.Location.BlockIndex == studio.State.ViewFor( BookSide.Revision, "second.xhtml" ).CodeReading?.Location.BlockIndex,
                    $"{flowName}: y={scroll.Offset.Y}, code={studio.State.ViewFor( BookSide.Revision, "second.xhtml" ).CodeReading}, design={studio.State.ViewFor( BookSide.Revision, "second.xhtml" ).DesignReading}, mode={studio.State.ViewFor( BookSide.Revision, "second.xhtml" ).ActiveSubview}, offset={code.VerticalOffset}/{code.TextArea.TextView.ScrollOffset.Y}, bounds={code.Bounds}, lines={code.Document.LineCount}, same={ReferenceEquals( code, studio.Views[ BookSide.Revision ].Editors[ "second.xhtml" ] )}, height={code.TextArea.TextView.DefaultLineHeight}" );
                Check( code.IsKeyboardFocusWithin && code.CaretOffset == caret && code.SelectionLength == selection && !studio.Session.HasDrafts );
                studio.State.ViewFor( BookSide.Revision, "second.xhtml" ).ActiveSubview = EditorView.Design;
                var candidate = studio.EditorHost.GetVisualDescendants().OfType<Grid>().First( c => c.Tag is DocumentLocation { Path: "second.xhtml" } && c.Children.OfType<TextBox>().Any( t => t.Text?.StartsWith( "Paragraph 25:" ) == true ) );
                scroll.Offset = new( 0, candidate.TranslatePoint( default, ( Control ) scroll.Content! )!.Value.Y );
                studio.UpdateLayout();
                Dispatcher.UIThread.RunJobs();
                var mapped = code.TextArea.TextView.GetVisualPosition( new AvaloniaEdit.TextViewPosition( code.Document.GetLineByOffset( code.Text.IndexOf( "Paragraph 25:", StringComparison.Ordinal ) ).LineNumber, 1 ), AvaloniaEdit.Rendering.VisualYPosition.LineMiddle ) - code.TextArea.TextView.ScrollOffset;
                Check( code.VerticalOffset > 0 && mapped.Y >= 0 && mapped.Y <= code.TextArea.TextView.Bounds.Height, "The semantic target is outside the source viewport" );
                Check( code.CaretOffset == caret && code.IsKeyboardFocusWithin && code.SelectionLength == selection );
                var y = scroll.Offset.Y;
                var sourceY = code.VerticalOffset;
                for ( var i = 0; i < 4; i ++ )
                {
                    studio.UpdateLayout();
                    Dispatcher.UIThread.RunJobs();
                }
                Check( Math.Abs( scroll.Offset.Y - y ) < 1 && Math.Abs( code.VerticalOffset - sourceY ) < 1, "Split scrolling oscillated after layout callbacks" );
            }
            studio.CloseTestSession();
        } );
        Test( "Split scrolling can stay independent across view rebuild and project reopen without losing a draft",
            () =>
        {
            var studio = OpenRevision( NavigationBook() );
            Execute( studio, "current-html" );
            studio.ActivateBookSource( BookSide.Revision, "second.xhtml" );
            Execute( studio, "view-split", "split-scroll-link" );
            Check( !studio.State.IsSplitScrollLinked( BookSide.Revision ) && CommandMenuItems( studio, "split-scroll-link" ).All( item => !item.IsChecked ) );
            var code = studio.Views[ BookSide.Revision ].Editors[ "second.xhtml" ];
            code.TextArea.Focus();
            var buffer = studio.Session.Open( BookSide.Revision, "second.xhtml" );
            studio.Session.UpdateDraft( buffer, buffer.Draft.Replace( "Paragraph 1:", "Pending paragraph 1:" ) );
            Settle( studio );
            var block = studio.EditorHost.GetVisualDescendants().OfType<Grid>().Single( c => c.Tag is DocumentLocation { ElementId: "target-paragraph" } );
            var scroll = block.GetVisualAncestors().OfType<ScrollViewer>().First();
            var initial = scroll.Offset.Y;
            ScrollSource( code, code.TextArea.TextView.DefaultLineHeight * 15 );
            studio.UpdateLayout();
            Dispatcher.UIThread.RunJobs();
            Check( Math.Abs( scroll.Offset.Y - initial ) < 1 );
            studio.State.ViewFor( BookSide.Revision, "second.xhtml" ).ActiveSubview = EditorView.Design;
            var candidate = studio.EditorHost.GetVisualDescendants().OfType<Grid>().First( c => c.Tag is DocumentLocation { Path: "second.xhtml" } && c.Children.OfType<TextBox>().Any( t => t.Text?.StartsWith( "Paragraph 25:" ) == true ) );
            scroll.Offset = new( 0, candidate.TranslatePoint( default, ( Control ) scroll.Content! )!.Value.Y );
            studio.UpdateLayout();
            Dispatcher.UIThread.RunJobs();
            var y = scroll.Offset.Y;
            var sourceY = code.VerticalOffset;
            Pump( studio.RefreshLiveAsync() );
            code = studio.Views[ BookSide.Revision ].Editors[ "second.xhtml" ];
            scroll = studio.EditorHost.GetVisualDescendants().OfType<DocumentFlowPanel>().Single().GetVisualAncestors().OfType<ScrollViewer>().First();
            Check( Math.Abs( code.VerticalOffset - sourceY ) < 2 && Math.Abs( scroll.Offset.Y - y ) < 2 && buffer.Modified && buffer.Draft.Contains( "Pending paragraph 1:" ) );
            Execute( studio, "split-scroll-link" );
            Check( Math.Abs( code.VerticalOffset - sourceY ) < 2 && Math.Abs( scroll.Offset.Y - y ) < 2, "Enabling linkage jumped before navigation" );
            Execute( studio, "split-scroll-link" );
            var path = Path.Combine( temp, "independent-split.bookproof" );
            Pump( studio.SaveProjectToAsync( path ) );
            var loaded = OpenStudio( "edit" );
            Pump( loaded.LoadProjectLiveAsync( path ) );
            var restored = loaded.Views[ BookSide.Revision ].Editors[ "second.xhtml" ];
            var restoredScroll = loaded.EditorHost.GetVisualDescendants().OfType<DocumentFlowPanel>().Single().GetVisualAncestors().OfType<ScrollViewer>().First();
            Check( !loaded.State.IsSplitScrollLinked( BookSide.Revision ) && Math.Abs( restored.VerticalOffset - sourceY ) < 2 && Math.Abs( restoredScroll.Offset.Y - y ) < 2 );
            loaded.CloseTestSession();
            studio.CloseTestSession();
        } );
        Test( "Split scrolling spans resources while retaining Split presentation and cannot follow invalid Code",
            () =>
        {
            var studio = OpenRevision( NavigationBook() );
            Execute( studio, "view-split" );
            var code = studio.Views[ BookSide.Revision ].Editors[ "second.xhtml" ];
            code.TextArea.Focus();
            Check( studio.State.Editor == EditorView.Split && studio.State.ActivePath == "second.xhtml",
                $"Actual {studio.State.Editor}/{studio.State.ActivePath}; focus={code.IsKeyboardFocusWithin}; document={studio.State.ViewFor( BookSide.Revision, "second.xhtml" ).Editor}" );
            var outer = code.GetVisualAncestors().OfType<ScrollViewer>().First( s => s.Content is StackPanel );
            var block = studio.EditorHost.GetVisualDescendants().OfType<Grid>().Single( c => c.Tag is DocumentLocation { ElementId: "target-paragraph" } );
            var scroll = block.GetVisualAncestors().OfType<ScrollViewer>().First();
            outer.Offset = new( 0, code.TranslatePoint( default, ( Control ) outer.Content! )!.Value.Y + code.TextArea.TextView.DefaultLineHeight * 22 );
            studio.UpdateLayout();
            Dispatcher.UIThread.RunJobs();
            Check( studio.State.DesignReadingResources[ BookSide.Revision ] == "second.xhtml" && scroll.Offset.Y > 0 && code.IsKeyboardFocusWithin );
            code.Text = "<html";
            Settle( studio );
            scroll = studio.EditorHost.GetVisualDescendants().OfType<DocumentFlowPanel>().Single().GetVisualAncestors().OfType<ScrollViewer>().First();
            var before = scroll.Offset.Y;
            outer.Offset = default;
            studio.UpdateLayout();
            Dispatcher.UIThread.RunJobs();
            Check( code.Text == "<html" && studio.Session.Open( BookSide.Revision, "second.xhtml" ).Error is not null && Math.Abs( scroll.Offset.Y - before ) < 1 );
            studio.CloseTestSession();
        } );

        Test( "Split scrolling preferences remain independent per source with read-only originals",
            () =>
        {
            var studio = OpenBooks( NavigationBook(), NavigationBook() );
            Execute( studio, "sync-manual", "current-html" );
            studio.ActivateBookSource( BookSide.Original, "second.xhtml" );
            Execute( studio, "view-split" );
            studio.ActivateBookSource( BookSide.Revision, "second.xhtml" );
            Execute( studio, "view-split" );
            var original = studio.Views[ BookSide.Original ].Editors[ "second.xhtml" ];
            var revision = studio.Views[ BookSide.Revision ].Editors[ "second.xhtml" ];
            var originalFlow = studio.EditorHost.GetVisualDescendants().OfType<DocumentFlowPanel>().Single( f => f.Children.Any( c => c.Tag is DocumentLocation { Side: BookSide.Original } ) );
            var originalScroll = originalFlow.GetVisualAncestors().OfType<ScrollViewer>().First();
            original.TextArea.Focus();
            Execute( studio, "split-scroll-link" );
            var start = originalScroll.Offset.Y;
            ScrollSource( original, original.TextArea.TextView.DefaultLineHeight * 15 );
            studio.UpdateLayout();
            Dispatcher.UIThread.RunJobs();
            Check( original.IsReadOnly && ( studio.Views[ BookSide.Original ].CodeScroll?.Offset.Y ?? original.VerticalOffset ) > 0 && Math.Abs( originalScroll.Offset.Y - start ) < 1 && !studio.State.IsSplitScrollLinked( BookSide.Original ) );
            var originalY = studio.Views[ BookSide.Original ].CodeScroll?.Offset.Y ?? original.VerticalOffset;
            revision.TextArea.Focus();
            Settle( studio );
            Check( studio.State.IsSplitScrollLinked( BookSide.Revision ) && CommandMenuItems( studio, "split-scroll-link" ).All( item => item.IsChecked ) );
            ScrollSource( revision, revision.TextArea.TextView.DefaultLineHeight * 15 );
            studio.UpdateLayout();
            Dispatcher.UIThread.RunJobs();
            var revised = studio.EditorHost.GetVisualDescendants().OfType<DocumentFlowPanel>().Single( f => f.Children.Any( c => c.Tag is DocumentLocation { Side: BookSide.Revision } ) );
            Check( revised.GetVisualAncestors().OfType<ScrollViewer>().First().Offset.Y > 0 && Math.Abs( ( studio.Views[ BookSide.Original ].CodeScroll?.Offset.Y ?? original.VerticalOffset ) - originalY ) < 1 && Math.Abs( originalScroll.Offset.Y - start ) < 1 && !studio.Session.HasDrafts );
            studio.CloseTestSession();
        } );
    }
}
