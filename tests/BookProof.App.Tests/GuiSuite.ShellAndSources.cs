namespace Vipl.BookProof.App.Tests;

internal sealed partial class GuiSuite
{
    /// <summary>The most dispatcher and layout passes the header gets to stop moving after a theme or width change (#617).</summary>
    private const int HeaderSettlePasses = 10;

    private void ShellAndSources()
    {
        Test( "Input leases preserve originally disabled controls and overlapping load or write locks",
            () =>
        {
            var gate = new InputGate();
            var enabled = new TextBox();
            var disabled = new TextBox
            {
                IsEnabled = false
            };
            var first = gate.Lock( enabled, disabled );
            var second = gate.Lock( enabled );
            Check( gate.IsLocked && !enabled.IsEnabled && !disabled.IsEnabled );
            first.Dispose();
            Check( !enabled.IsEnabled && !disabled.IsEnabled );
            second.Dispose();
            Check( enabled.IsEnabled && !disabled.IsEnabled && !gate.IsLocked );
            second.Dispose();
        } );
        Test( "Command registry shares execution availability keyboard aliases and rejects duplicate wiring",
            () =>
        {
            var blocked = false;
            var calls = 0;
            var router = new CommandRouter( () => blocked ? "Blocked" : null );
            router.RegisterPrefix( "act", _ => Task.CompletedTask, () => "Prefix blocked" );
            router.Register( [ "action" ], _ =>
                    {
                        calls ++;
                    } );
            Pump( router.ExecuteAsync( "action" ) );
            Check( calls == 1 );
            blocked = true;
            var task = router.ExecuteAsync( "action" );
            Pump( task );
            Check( task.Result == "Blocked" && calls == 1 );
            var duplicate = false;
            try
            {
                router.Register( [ "action" ], _ =>
                {
                } );
            }
            catch ( InvalidOperationException )
            {
                duplicate = true;
            }
            Check( duplicate );
            blocked = false;
            var localBlock = true;
            router.Register( [ "compare-main" ], _ => Task.CompletedTask, id => localBlock ? id : null );
            Check( router.Search( "compare-main", [] ).Single( match => match.Id == "compare-main" ).DisabledReason == "compare-main" );
            var unavailable = router.ExecuteAsync( "compare-main" );
            Pump( unavailable );
            Check( unavailable.Result == "compare-main" && !router.IsExecuting );
            localBlock = false;
            Check( router.Unavailable( "compare-main" ) is null && router.Unavailable( "actor" ) == "Prefix blocked" );
            var release = new TaskCompletionSource( TaskCreationOptions.RunContinuationsAsynchronously );
            router.Register( "pending", () => release.Task );
            var pending = router.ExecuteAsync( "pending" );
            Check( router is { IsExecuting: true, CurrentId: "pending" } && ReferenceEquals( router.LastExecution, pending ) );
            Pump( router.ExecuteAsync( "action" ) );
            Check( calls == 1 );
            release.SetResult();
            Pump( pending );
            Check( router is { IsExecuting: false, CurrentId: null } );
            var command = ShortcutConvention.Current.CommandKey;
            foreach ( var ( key, modifiers, source, expected ) in new[]
            {
                ( Key.S, command, false, "save" ),
                ( Key.F, command, false, "focus-find" ),
                ( Key.F, command, true, "source-find" ),
                ( Key.B, command | KeyModifiers.Shift, true, "source-match-bracket" ),
                ( Key.Y, command, false, "redo" )
            } )
            {
                Check( CommandRouter.Shortcut( new KeyEventArgs
                {
                    Key = key,
                    KeyModifiers = modifiers
                }, source ) == expected );
            }
        } );
        // TD-82 (#635, audit #527): content command availability comes from one walk over the placed controls instead of hand-kept
        // ID lists, so after opening books, focusing the PDF and returning to the Revision every placed control is enabled exactly
        // when the router finds its command available.
        Test( "Every placed command control is enabled exactly when its command is available, with books open and with the PDF focused",
            () =>
        {
            var studio = OpenBooks( NavigationBook(), NavigationBook() );
            CheckPlacedAvailability( studio, "with books open" );
            studio.CloseTestSession();
            var demo = PdfFocusedDemo();
            CheckPlacedAvailability( demo, "with the PDF focused" );
            Execute( demo, "edit" );
            CheckPlacedAvailability( demo, "back in the Revision" );
            demo.CloseTestSession();
        } );
        Test( "Operation tickets reject late publication and old cleanup cannot cancel a newer request",
            () =>
        {
            using var owner = new LatestOperation();
            var first = owner.Begin();
            var second = owner.Begin();
            Check( first.Token.IsCancellationRequested && !first.IsCurrent && second.IsCurrent );
            first.Dispose();
            Check( second.IsCurrent && owner.IsRunning );
            second.Dispose();
            Check( !second.IsCurrent && !owner.IsRunning );
            var third = owner.Begin();
            owner.Cancel();
            Check( third is { IsCurrent: false, Token.IsCancellationRequested: true } );
        } );
        // Issue #95 (QUALITY-11): a crash report is written to the fallback folder when the application folder is not
        // writable.
        Test( "Crash report falls back when the application folder is not writable", () => CrashReportChecks.Check( "startup", TempDirectory, true ) );
        // Issue #63 (QUALITY-09: report locations per platform, docs/PLATFORMS.md): a macOS executable inside BookProof.app writes its
        // reports beside the bundle rather than into the signed bundle, while every other layout and platform writes beside the executable.
        Test( "Crash reports are placed beside a macOS application bundle and beside the executable elsewhere",
            () =>
        {
            var root = Path.Combine( TempDirectory, "bundle-layout" );
            var inside = Path.Combine( root, "BookProof.app", "Contents", "MacOS" );
            var plain = Path.Combine( root, "BookProof", "MacOS" );
            Check( CrashReporting.ApplicationDirectoryFor( inside, macOS: true ) == root && CrashReporting.ApplicationDirectoryFor( inside, macOS: false ) == inside
                && CrashReporting.ApplicationDirectoryFor( plain, macOS: true ) == plain,
                "Crash reports were not placed beside the macOS bundle or beside the executable elsewhere" );
        } );

        Test( "Application assembly no longer contains the legacy GUI",
            () =>
        {
            Check( typeof( StudioWindow ).Assembly.GetType( "Vipl.BookProof.App.MainWindow" ) is null );
            Check( !Avalonia.Platform.AssetLoader.Exists( new Uri( "avares://BookProof/MainWindow.axaml" ) ) );
            Check( Track( App.CreateMainWindow( [], Scripted ) ) is StudioWindow { Mockup: false } );
        } );
        Test( "Long titles and resource paths remain bounded accessible and nonoverlapping across themes widths and three sources",
            () =>
        {
            var title = string.Join( " — ", Enumerable.Repeat( "A very long editorial project title", 60 ) ) + "\nA second metadata line";
            var name = new string( 'b', 220 ) + ".epub";
            var path = new string( 'd', 100 ) + "/" + new string( 'f', 190 ) + ".xhtml";
            var book = Task.Run( async () =>
                    {
                        var input = NavigationBook();
                        EditPackage( input, ( package, _ ) => package.Descendants().First( e => e.Name.LocalName == "title" ).Value = title );
                        AddSpineDocument( input, "long-chrome", path, "<html xmlns='http://www.w3.org/1999/xhtml'><head><title>Long path</title></head><body><p>Keep this draft intact.</p></body></html>" );
                        return await Book.LoadBytesAsync( name, await input.ExportBytesAsync() );
                    } ).GetAwaiter().GetResult();
            var studio = OpenBooks( Task.Run( () => Book.LoadBytesAsync( "original-" + name, [ .. book.OriginalContent ] ) ).GetAwaiter().GetResult(), book, "edit" );
            Execute( studio, "mode-edit" );
            studio.ActivateBookSource( BookSide.Revision, path );
            Execute( studio, "view-code" );
            var buffer = studio.Session.Open( BookSide.Revision, path );
            studio.Session.UpdateDraft( buffer, buffer.Draft + "<!-- retained long-path draft -->" );
            var draft = buffer.Draft;
            var baseline = Snapshot( book );
            foreach ( var theme in new[] { "theme-light", "theme-dark" } )
            {
                foreach ( var width in new[] { 980, 1480 } )
                {
                    Pump( studio.ExecuteAsync( theme ) );
                    studio.Width = width;
                    studio.Height = 800;
                    var search = studio.Commands[ "search-everywhere" ].OfType<Button>().Single();
                    SettleHeader( search );
                    Check( studio.ProjectLabel.Text == title && studio.ProjectLabel.Bounds.Width < studio.Bounds.Width - 450 && HeaderFits( search ),
                        $"Title/search overlap at {theme} {width}: window {studio.Bounds}, title {Bounds( studio.ProjectLabel )}, save {Bounds( studio.SaveLabel )}, search {Bounds( search )}" );
                    Check( ToolTip.GetTip( studio.ProjectLabel ) as string == title && Avalonia.Automation.AutomationProperties.GetName( studio.ProjectLabel ) == title );
                    var ribbonTabs = studio.Ribbon.Items.OfType<TabItem>().Where( tab => tab.IsVisible ).Select( Bounds ).ToArray();
                    Check( ribbonTabs.All( header => header.Y < Bounds( search ).Bottom && header.Bottom > Bounds( search ).Y ) && ribbonTabs.Max( header => header.Right ) <= Bounds( studio.ProjectLabel ).X + .1,
                        $"The ribbon tabs left the title and search row at {theme} {width}" );
                    Check( !studio.LeftHost.IsVisible || Math.Abs( Bounds( studio.LeftHost ).Y - Bounds( studio.DocumentTabs ).Y ) < 1,
                        $"An empty strip remained above the side panels at {theme} {width}" );
                    var tab = studio.DocumentTabs.Items.OfType<TabItem>().Single( item => item.Tag is DocumentLocation location && location.Path == path );
                    Check( tab.Bounds.Width <= 230.1 && tab.Header is TextBlock tabLabel && tabLabel.TextTrimming == Avalonia.Media.TextTrimming.CharacterEllipsis && ToolTip.GetTip( tab ) as string == "Revision · " + path && Avalonia.Automation.AutomationProperties.GetName( tab ) == "Revision · " + path );
                    studio.GlobalStatus.Text = title + path;
                    Check( ToolTip.GetTip( studio.GlobalStatus ) as string == title + path && Avalonia.Automation.AutomationProperties.GetName( studio.GlobalStatus ) == title + path );
                    var tree = Find<TreeView>( studio, "StudioBookTree" );
                    if ( tree.IsEffectivelyVisible )
                    {
                        foreach ( var branch in TreeNodes( tree ).Where( item => item.Tag is "Revision:root" or "Revision:group:Text" ) )
                        {
                            branch.IsExpanded = true;
                        }

                        studio.UpdateLayout();
                        var nodes = TreeNodes( tree ).Where( item => item.Tag is DocumentLocation { Side: BookSide.Revision } location && location.Path == path ).ToArray();
                        Check( nodes.Length == 1, "Long resource node missing from Book tree" );
                        var node = nodes[ 0 ];
                        node.BringIntoView();
                        Dispatcher.UIThread.RunJobs();
                        studio.UpdateLayout();
                        var headerLabels = node.GetVisualDescendants().OfType<TextBlock>().Where( text => text.Text == node.Header as string ).ToArray();
                        Check( headerLabels.Length == 1, "Long resource header not realized: " + string.Join( " | ", node.GetVisualDescendants().OfType<TextBlock>().Select( text => text.Text ) ) );
                        var label = headerLabels[ 0 ];
                        Check( label.Bounds.Width <= tree.Bounds.Width && label.TextTrimming == Avalonia.Media.TextTrimming.CharacterEllipsis && ToolTip.GetTip( node )!.ToString()!.Contains( path ) );
                    }
                    Check( buffer.Draft == draft && Preserved( book, baseline ) );
                    if ( width == 1480 )
                    {
                        SaveCapture( studio, "long-chrome-" + theme + ".png" );
                    }
                }
            }

            // Issue #617, macOS build 856: a save status measured after the initial fit must leave room for the title.
            // Grow the status without resizing the window to exercise the refit on all test platforms.
            studio.Width = 980;
            var headerSearch = studio.Commands[ "search-everywhere" ].OfType<Button>().Single();
            SettleHeader( headerSearch );
            var previousSaveMinimum = studio.SaveLabel.MinWidth;
            studio.SaveLabel.MinWidth = 185;
            SettleHeader( headerSearch );
            Check( studio.SaveLabel.Bounds.Width >= 185 && HeaderFits( headerSearch ),
                $"The title did not refit after the save status grew: title {Bounds( studio.ProjectLabel )}, save {Bounds( studio.SaveLabel )}, search {Bounds( headerSearch )}" );
            studio.SaveLabel.MinWidth = previousSaveMinimum;

            var pdfName = new string( 's', 220 ) + "-scan.pdf";
            studio.PdfRenderer = new PdfPageCache( studio.Options.Pdf, ( _, _ ) => PdfPng( 80 ) );
            Pump( studio.LoadLivePdfAsync( SampleBytes( "source.pdf" ), pdfName ) );
            studio.State.ActiveResources[ BookSide.Original ] = path;
            studio.State.ViewFor( BookSide.Original, path ).Editor = EditorView.Code;
            Execute( studio, "three-way" );
            studio.Width = 980;
            studio.UpdateLayout();
            var labels = studio.EditorHost.GetVisualDescendants().OfType<TextBlock>().Where( text => text.Classes.Contains( "studio-source-filename" ) ).ToArray();
            Check( labels.Length == 3 && labels.Any( text => text.Text == pdfName ) );
            foreach ( var label in labels )
            {
                Check( label.TextTrimming == Avalonia.Media.TextTrimming.CharacterEllipsis && ToolTip.GetTip( label ) as string == label.Text && Avalonia.Automation.AutomationProperties.GetName( label ) == label.Text && Bounds( label ).Right <= Bounds( studio.EditorHost ).Right + .1 );
            }

            studio.Views[ BookSide.Original ].Editors[ path ].TextArea.Focus();
            Dispatcher.UIThread.RunJobs();
            studio.UpdateLayout();
            var activeTab = studio.DocumentTabs.Items.OfType<TabItem>().Single( item => item.Tag is BookSide.Original );
            Check( activeTab.Header is TextBlock activeLabel && activeLabel.TextTrimming == Avalonia.Media.TextTrimming.CharacterEllipsis && ToolTip.GetTip( activeTab ) as string == "Original · original-" + name && activeTab.Bounds.Width <= 230.1 );
            Check( buffer.Draft == draft && Preserved( book, baseline ) );
            return;
            Rect Bounds( Control control ) => new( control.TranslatePoint( default, studio )!.Value, control.Bounds.Size );

            bool HeaderFits( Button search ) => studio.ProjectLabel.Bounds.Width > 20 &&
                Bounds( studio.ProjectLabel ).Right <= Bounds( studio.SaveLabel ).X + .1 &&
                Bounds( studio.SaveLabel ).Right <= Bounds( search ).X + .1 && Bounds( search ).Right <= studio.Bounds.Width;

            // Issue #617: on macOS a theme switch combined with a narrower window sometimes needed more than one dispatcher
            // pass before the header measured its new text, so the check read the previous width's geometry. Layout passes
            // repeat until the header stops moving; the assertion itself is unchanged.
            void SettleHeader( Button search )
            {
                ( Rect, Rect, Rect, Rect ) previous = default;
                for ( var pass = 0; pass < HeaderSettlePasses; pass ++ )
                {
                    Dispatcher.UIThread.RunJobs();
                    studio.UpdateLayout();
                    var current = ( studio.Bounds, Bounds( studio.ProjectLabel ), Bounds( studio.SaveLabel ), Bounds( search ) );
                    if ( pass > 0 && current == previous )
                        return;
                    previous = current;
                }
            }
        } );
        Test( "Compact ribbon collapses and expands",
            () =>
        {
            Check( FixtureWindow.State.RibbonTab == StudioRibbonTab.Compare, "Two loaded review sources should select Compare" );
            FixtureWindow.UpdateLayout();
            var expanded = FixtureWindow.Ribbon.Bounds.Height;
            Execute( FixtureWindow, "collapse-ribbon" );
            Check( FixtureWindow.Ribbon.Classes.Contains( "collapsed" ) );
            FixtureWindow.UpdateLayout();
            Check( FixtureWindow.Ribbon.Bounds.Height < expanded - 40 );
            Execute( FixtureWindow, "collapse-ribbon" );
            Check( !FixtureWindow.Ribbon.Classes.Contains( "collapsed" ) );
            var save = FixtureWindow.Commands[ "save" ].OfType<Button>().First( button => button.IsEffectivelyVisible && button.TranslatePoint( default, FixtureWindow ) is { Y: < 80 } );
            Check( !string.IsNullOrWhiteSpace( Avalonia.Automation.AutomationProperties.GetName( save ) ) );
            Check( Find<Button>( FixtureWindow, "StudioApplicationMenu" ).IsEffectivelyVisible );
        } );
        Test( "Ribbon shortcut and header expansion retain the pending editor context",
            () =>
        {
            const string path = "book.xhtml";
            var studio = OpenRevision( Sample( "revision.epub" ) );
            var buffer = studio.Session.Open( BookSide.Revision, path );
            var editor = PlaceCodeCaret( studio, BookSide.Revision, path, "OCR error", 1 );
            studio.Session.UpdateDraft( buffer, buffer.Draft.Replace( "OCR error", "Pending ribbon edit" ) );
            editor.Select( 10, 5 );
            editor.CaretOffset = 15;
            editor.Focus();
            var location = studio.State.ActivePath;
            var revision = buffer.Revision;
            var tab = studio.Ribbon.SelectedIndex;
            KeyStroke( studio, Key.F1, CommandKey, PhysicalKey.F1, null );
            Check( studio.State.RibbonCollapsed && studio.Ribbon.Classes.Contains( "collapsed" ) );
            studio.UpdateLayout();
            var header = ( TabItem ) studio.Ribbon.SelectedItem!;
            var point = header.TranslatePoint( new Point( header.Bounds.Width / 2, 16 ), studio )!.Value;
            ClickAt( studio, point );
            Check( studio.State.RibbonCollapsed && studio.Ribbon.Classes.Contains( "peeking" ), "Selecting a collapsed tab did not open its temporary overlay" );
            KeyStroke( studio, Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null );
            Check( studio.State.RibbonCollapsed && !studio.Ribbon.Classes.Contains( "peeking" ) );
            Check( ReferenceEquals( editor, studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ] ) && editor is { SelectionLength: 5, CaretOffset: 15 } );
            Check( buffer.Modified && buffer.Draft.Contains( "Pending ribbon edit" ) && buffer.Revision == revision && studio.State.ActivePath == location && studio.Ribbon.SelectedIndex == tab );
            studio.Commands[ "collapse-ribbon" ].OfType<Button>().Single( b => b.Classes.Contains( "studio-ribbon-toggle" ) ).RaiseEvent( new RoutedEventArgs( Button.ClickEvent ) );
            Dispatcher.UIThread.RunJobs();
            Check( !studio.State.RibbonCollapsed );
        } );
        Test( "Task ribbon exposes its selected tab and stable content geometry",
            () =>
        {
            FixtureWindow.Ribbon.SelectedItem = FixtureWindow.Ribbon.Items.OfType<TabItem>().Single( item => Equals( item.Tag, StudioRibbonTab.Compare ) );
            FixtureWindow.UpdateLayout();
            var selected = ( TabItem ) FixtureWindow.Ribbon.SelectedItem!;
            var line = selected.GetVisualDescendants().OfType<Border>().Single( b => b.Name == "SelectionLine" );
            Check( line is { IsVisible: true, Bounds.Width: > 40 }, "The selected ribbon tab has no visible underline" );
            Check( line.TranslatePoint( default, FixtureWindow )!.Value.Y < 74, "The ribbon surface covers the selected tab underline" );
            var compareHeight = FixtureWindow.Ribbon.Bounds.Height;
            foreach ( var tab in FixtureWindow.Ribbon.Items.OfType<TabItem>() )
            {
                FixtureWindow.Ribbon.SelectedItem = tab;
                FixtureWindow.UpdateLayout();
                Check( Math.Abs( FixtureWindow.Ribbon.Bounds.Height - compareHeight ) < 1, "Ribbon height changes between tasks" );
            }
            FixtureWindow.Ribbon.SelectedItem = selected;
        } );
        Test( "EPUB tree opens a heading at its source offset",
            () =>
        {
            Execute( FixtureWindow, "view-code" );
            var tree = Find<TreeView>( "StudioBookTree" );
            var file = TreeNodes( tree ).Single( n => n.Tag is DocumentLocation { Side: BookSide.Revision, Path: "book.xhtml", SourceOffset: null } );
            var heading = ( TreeViewItem ) file.Items[ 0 ]!;
            tree.SelectedItem = heading;
            Dispatcher.UIThread.RunJobs();
            var editor = FixtureWindow.Views[ BookSide.Revision ].Editors[ "book.xhtml" ];
            Check( !editor.IsReadOnly && editor.Text[ editor.SelectionStart .. ].StartsWith( "<h1", StringComparison.Ordinal ), "Heading navigation missed source tag" );
        } );
        Test( "Source buffers keep drafts while navigating and apply with Undo",
            () =>
        {
            Execute( FixtureWindow, "view-code" );
            var buffer = FixtureWindow.Session.Open( BookSide.Revision, "book.xhtml" );
            FixtureWindow.Session.UpdateDraft( buffer, buffer.Draft.Replace( "OCR error", "OCR correction" ) );
            var nav = FixtureWindow.Session.Open( BookSide.Revision, "nav.xhtml" );
            FixtureWindow.ActivateBookSource( BookSide.Revision, nav.Path );
            Execute( FixtureWindow, "view-code" );
            FixtureWindow.ActivateBookSource( BookSide.Revision, buffer.Path );
            Pump( FixtureWindow.RefreshLiveAsync() );
            Check( FixtureWindow.Views[ BookSide.Revision ].Editors[ "book.xhtml" ].Text.Contains( "OCR correction" ) );
            var previous = FixtureWindow.Session.Project.After;
            Execute( FixtureWindow, "apply-drafts" );
            Check( !ReferenceEquals( previous, FixtureWindow.Session.Project.After ) && FixtureWindow.Session.CanUndo );
            Check( FixtureWindow.Session.Project.After!.GetDocumentSource( "book.xhtml" ).Contains( "OCR correction" ) );
            Execute( FixtureWindow, "undo" );
            Check( FixtureWindow.Session.Project.After.GetDocumentSource( "book.xhtml" ).Contains( "OCR error" ) );
        } );
        Test( "An invalid draft leaves every document unchanged and keeps drafts open",
            () =>
        {
            var before = FixtureWindow.Session.Project.After!;
            var source = before.GetDocumentSource( "book.xhtml" );
            var main = FixtureWindow.Session.Open( BookSide.Revision, "book.xhtml" );
            var nav = FixtureWindow.Session.Open( BookSide.Revision, "nav.xhtml" );
            FixtureWindow.Session.UpdateDraft( main, source.Replace( "OCR error", "Pending correction" ) );
            FixtureWindow.Session.UpdateDraft( nav, "<html><broken>" );
            var rejected = false;
            try
            {
                Pump( FixtureWindow.Session.ApplyDraftsAsync() );
            }
            catch ( InvalidDataException )
            {
                rejected = true;
            }
            Check( rejected && ReferenceEquals( before, FixtureWindow.Session.Project.After ) );
            Check( before.GetDocumentSource( "book.xhtml" ) == source && main.Draft.Contains( "Pending correction" ) );
            nav.Discard();
            main.Discard();
        } );
        Test( "Original and binary sources stay read only while Revision package XML is editable",
            () =>
        {
            Check( FixtureWindow.Session.Open( BookSide.Original, "original.html" ).ReadOnly );
            Check( !FixtureWindow.Session.Open( BookSide.Revision, "book.opf" ).ReadOnly );
            Check( FixtureWindow.Session.Open( BookSide.Revision, "mimetype" ).ReadOnly );
        } );
        Test( "Docking component preserves editor content and forwards shortcuts",
            () =>
        {
            var host = Track( new Window
            {
                Width = 800,
                Height = 600
            } );
            var container = new Grid();
            host.Content = container;
            var source = new TextBox
            {
                Text = "Pending source",
                AcceptsReturn = true
            };
            var panel = new Border
            {
                Child = source
            };
            var workspace = DockTools( host, container, ( "html", "HTML editor", panel ) );
            var shortcut = false;
            workspace.FloatingKeyDown += ( _, e ) => shortcut = e.Key == Key.F1;
            host.Show();
            Dispatcher.UIThread.RunJobs();
            workspace.Dock( "html", DockRegion.Right );
            Check( panel.Parent is TabItem && source.Text == "Pending source" );
            workspace.Float( "html" );
            Dispatcher.UIThread.RunJobs();
            var floating = workspace.FloatingWindow( "html" )!;
            Check( floating.IsVisible && source.Text == "Pending source" );
            floating.RaiseEvent( new KeyEventArgs
            {
                RoutedEvent = InputElement.KeyDownEvent,
                Key = Key.F1,
                KeyModifiers = CommandKeyModifiers
            } );
            Check( shortcut );
            floating.Close();
            Dispatcher.UIThread.RunJobs();
            Check( !workspace.IsFloating( "html" ) && panel.Parent is TabItem );
            host.Close();
        } );

        Test( "The mockup fixture presents its sample change and available commands while the product reads availability from its session",
            () =>
        {
            var preview = Track( new StudioWindow( ScriptedRuntime(), "compare", mockup: true ) );
            preview.Show();
            Dispatcher.UIThread.RunJobs();
            var product = OpenStudio();

            Check( Find<TextBlock>( preview, "StudioCorrectionCaption" ).Text == UiText.Change1Of24OCRCorrection
                   && Find<TextBox>( preview, "StudioBeforeChange" ).Text is { Length: > 0 } && Find<TextBox>( preview, "StudioAfterChange" ).Text is { Length: > 0 },
                "The preview did not show its sample change." );
            var cards = Avalonia.LogicalTree.LogicalExtensions.GetLogicalDescendants( preview ).OfType<Button>().Where( button => button.Classes.Contains( "studio-style-card" ) ).ToArray();
            Check( preview.Commands.Values.All( controls => controls.All( control => control.IsEnabled ) ) && cards.All( card => card.IsEnabled ),
                $"The preview left a placed command unavailable: {cards.Count( card => !card.IsEnabled )} of {cards.Length} gallery cards." );
            Check( Find<TextBlock>( product, "StudioCorrectionCaption" ).Text != UiText.Change1Of24OCRCorrection && Find<TextBox>( product, "StudioBeforeChange" ).Text == "",
                "The product showed the preview's sample change." );
            Check( StyleButtons( product ) is { Length: > 0 } styles && styles.All( button => !button.IsEnabled ),
                "Without a revision the product offered a named style." );
            preview.Close();
            product.CloseTestSession();
            return;

            Button[] StyleButtons( StudioWindow window ) =>
            [
                .. window.Commands
                    .Where( entry => entry.Key.StartsWith( "select-style:", StringComparison.Ordinal ) )
                    .SelectMany( entry => entry.Value )
                    .OfType<Button>()
            ];
        } );

        foreach ( var screen in new[]
        {
            "compare",
            "edit",
            "split",
            "code",
            "pdf"
        } )
        {
            Test( "Native mockup route constructs without book actions: " + screen,
                () =>
            {
                var preview = Track( new StudioWindow( ScriptedRuntime(), screen, mockup: true ) );
                preview.Show();
                Dispatcher.UIThread.RunJobs();
                Check( preview.FindControl<Control>( "StudioEditorContent" ) is not null );
                Check( preview.FindControl<TextBlock>( "StudioDocumentStatus" ) is not null );
                Check( Find<TextBlock>( preview, "StudioStatus" ).Text!.Contains( "no book actions" ) );
                if ( Environment.GetEnvironmentVariable( "BOOKPROOF_CAPTURE_DIR" ) is { Length: > 0 } captures )
                {
                    Directory.CreateDirectory( captures );
                    preview.CaptureRenderedFrame()?.Save( Path.Combine( captures, screen + ".png" ), Avalonia.Media.Imaging.PngBitmapEncoderOptions.Default );
                }
                preview.Close();
            } );
        }

        Test( "Edit-only workspace opens a single revision without a baseline",
            () =>
        {
            var studio = OpenStudio( "edit" );
            var book = Sample( "revision.epub" );
            Pump( studio.LoadBookAsync( BookSide.Revision, book ) );
            Check( studio.Session.Project.Before is null );
            Check( studio.State.Mode == WorkMode.Edit );
            Check( Find<TextBlock>( studio, "StudioProjectTitle" ).Text == book.Title );
            Check( studio.Session.Buffers.Any( b => b is { Side: BookSide.Revision, ReadOnly: false } ) );
        } );

        Test( "Edit and Compare switches retain the same pending revision draft",
            () =>
        {
            var studio = OpenBooks( Sample( "original.html" ), Sample( "revision.epub" ) );
            var buffer = studio.Session.Open( BookSide.Revision, "book.xhtml" );
            studio.Session.UpdateDraft( buffer, buffer.Draft.Replace( "OCR error", "Pending draft" ) );
            Execute( studio, "mode-edit", "mode-compare" );
            Check( studio.State.Mode == WorkMode.Compare );
            Check( ReferenceEquals( buffer, studio.Session.Open( BookSide.Revision, "book.xhtml" ) ) );
            Check( buffer.Modified && buffer.Draft.Contains( "Pending draft" ) );
            Check( studio.Session.Project.After!.GetDocumentSource( "book.xhtml" ).Contains( "OCR error" ) );
            Check( Find<ListBox>( studio, "StudioChanges" ).ItemCount > 0 );
        } );

        Test( "Contextual editor switch changes one source and original stays read only",
            () =>
        {
            var studio = OpenBooks( Sample( "original.html" ), Sample( "revision.epub" ) );
            var before = studio.Session.Project.Before!;
            studio.State.ActiveSide = BookSide.Original;
            studio.State.ActivePath = before.Documents[ 0 ].Path;
            Execute( studio, "view-code" );
            Check( studio.State.ViewFor( BookSide.Original, before.Documents[ 0 ].Path ).Editor == EditorView.Code );
            Check( studio.State.ViewFor( BookSide.Revision, "book.xhtml" ).Editor is null );
            var buffer = studio.Session.Open( BookSide.Original, before.Documents[ 0 ].Path );
            var rejected = false;
            try
            {
                studio.Session.UpdateDraft( buffer, "altered" );
            }
            catch ( InvalidOperationException )
            {
                rejected = true;
            }
            Check( rejected && buffer.ReadOnly );
        } );

        Test( "Edit chrome hides review tools and contextual editor actions sit in the global status bar below the document",
            () =>
        {
            var studio = StartupDemo();
            var flow = studio.State.Flow;
            var scope = studio.State.Scope;
            var original = studio.Session.Project.Before!.GetDocumentSource( "original.html" );
            Execute( studio, "mode-edit" );
            studio.UpdateLayout();
            Check( studio.Ribbon.SelectedItem is TabItem { Tag: StudioRibbonTab.Home } && Find<TabControl>( studio, "StudioNavigator" ).SelectedIndex == 1 );
            Check( !Find<TabItem>( studio, "StudioCorrectionTab" ).IsVisible && Find<TabControl>( studio, "StudioToolTabs" ).SelectedIndex != 0 );
            Check( studio.EditorHost.GetVisualDescendants().OfType<SelectableTextBlock>().SelectMany( t => t.Inlines ?? [] ).OfType<Run>().All( r => r.Background is null ),
                "Compare decoration leaked into Edit mode" );
            var documentBottom = studio.DocumentHost.TranslatePoint( default, studio )!.Value.Y + studio.DocumentHost.Bounds.Height;
            var statusBar = studio.GetVisualDescendants().OfType<Grid>().Single( grid => grid.Classes.Contains( "studio-status" ) );
            Check( statusBar.TranslatePoint( default, studio )!.Value.Y >= documentBottom, "The global status bar is not below the document" );
            foreach ( var id in new[] { "view-code", "view-split", "view-design" } )
            {
                var button = StatusViewButton( studio, id );
                var y = button.TranslatePoint( default, studio )!.Value.Y;
                Check( !button.GetVisualAncestors().Contains( statusBar ) && y < documentBottom && button.Bounds.Height <= 24, "The editor switch is not in its pane's header above the document" );
            }
            var buffer = studio.Session.Open( BookSide.Revision, "book.xhtml" );
            studio.Session.UpdateDraft( buffer, buffer.Draft.Replace( "OCR error", "Pending edit" ) );
            Execute( studio, "mode-compare" );
            Check( studio.State.RibbonTab == StudioRibbonTab.Compare && Find<TabControl>( studio, "StudioNavigator" ).SelectedIndex == 0 && Find<TabItem>( studio, "StudioCorrectionTab" ).IsVisible );
            Check( buffer.Modified && buffer.Draft.Contains( "Pending edit" ) && studio.State.Flow == flow && studio.State.Scope == scope );
            Check( studio.Session.Project.Before.GetDocumentSource( "original.html" ) == original );
        } );

        Test( "Source focus keeps independent files and background synchronization cannot steal context",
            () =>
        {
            var studio = OpenBooks( Sample( "original.html" ), Sample( "revision.epub" ) );
            studio.ActivateBookSource( BookSide.Revision, "nav.xhtml" );
            Execute( studio, "view-code" );
            var buffer = RewriteDraft( studio, "nav.xhtml", "</title>", " pending</title>" );
            studio.ActivateBookSource( BookSide.Original, "original.html" );
            Execute( studio, "view-code" );
            Check( studio.Views[ BookSide.Revision ].Editors.ContainsKey( "nav.xhtml" ) && studio.Views[ BookSide.Original ].Editors.ContainsKey( "original.html" ), "Changing source replaced another pane's file" );
            var original = studio.Views[ BookSide.Original ].Editors[ "original.html" ];
            original.Focus();
            Dispatcher.UIThread.RunJobs();
            studio.Session.UpdateDraft( buffer, buffer.Draft.Replace( " pending</title>", " background</title>" ) );
            Dispatcher.UIThread.RunJobs();
            Check( studio.State is { ActiveSide: BookSide.Original, ActivePath: "original.html" } );
            Check( studio.DocumentStatus.Text!.Contains( "Original · original.html · Read-only" ) && ToolTip.GetTip( studio.DocumentStatus )?.ToString() == studio.DocumentStatus.Text );
            var statusBar = studio.GetVisualDescendants().OfType<Grid>().Single( grid => grid.Classes.Contains( "studio-status" ) );
            Control[] documentContext = [ studio.DocumentStatus, studio.SourcePositionStatus ];
            Check( documentContext.All( control => control.GetVisualAncestors().Contains( statusBar ) ) && ( ( Grid ) studio.DocumentHost.Content! ).RowDefinitions.Count == 4,
                "The document footer kept its own row instead of joining the global status bar" );
            Check( buffer.Modified && studio.State.ActiveResources[ BookSide.Revision ] == "nav.xhtml" );
            studio.ActivateBookSource( BookSide.Revision, "nav.xhtml" );
            Check( studio.DocumentStatus.Text!.Contains( "Revision · nav.xhtml · Draft" ) );
            studio.Views[ BookSide.Revision ].Editors[ "nav.xhtml" ].Focus();
            studio.Views[ BookSide.Revision ].Editors[ "nav.xhtml" ].Text = "<html><broken>";
            Dispatcher.UIThread.RunJobs();
            Check( studio.DocumentStatus.Text!.Contains( "nav.xhtml" ) && studio.DocumentStatus.Text.Contains( "Invalid draft" ) );
        } );
        Test( "PDF toolbar focus identifies the read-only scan and scopes editor actions",
            () =>
        {
            var studio = StartupDemo();
            Execute( studio, "three-way" );
            studio.UpdateLayout();
            var zoom = studio.Commands[ "pdf-zoom-in" ].OfType<Button>().Single();
            var point = zoom.TranslatePoint( new Point( 10, 10 ), studio )!.Value;
            ClickAt( studio, point );
            Check( studio.State.PdfFocused && studio.DocumentStatus.Text!.Contains( "PDF · source.pdf · Read-only · PDF page" ) );
            Check( studio.Commands[ "view-code" ].All( c => !c.IsVisible ) );
            studio.ActivateBookSource( BookSide.Revision, "book.xhtml" );
            Check( studio.DocumentStatus.Text!.StartsWith( "Revision · book.xhtml", StringComparison.Ordinal ) && studio.Commands[ "view-code" ].All( c => c.IsVisible ) );
        } );

        Test( "Pages and Continuous are view-only layouts of the same document",
            () =>
        {
            var studio = OpenStudio( "edit" );
            var book = Sample( "revision.epub" );
            Pump( studio.LoadBookAsync( BookSide.Revision, book ) );
            var before = book.GetDocumentSource( "book.xhtml" );
            Execute( studio, "pages" );
            Dispatcher.UIThread.RunJobs();
            Check( studio.State.Flow == DocumentFlow.Pages );
            Execute( studio, "continuous" );
            Dispatcher.UIThread.RunJobs();
            Check( studio.State.Flow == DocumentFlow.Continuous );
            Check( book.GetDocumentSource( "book.xhtml" ) == before && !studio.Session.HasDrafts );
        } );

        // Issue #70 (FLOW-02): the entire EPUB flows across both spine documents while each keeps its own source buffer. Issue #76
        // (FLOW-03, 7a143f91) added the pages and the check that every code editor holds one well-formed document. Issue #500
        // (TD-53): that check parsed the editor text and dropped the result; the parsed root is checked now.
        Test( "Entire EPUB renders two spine documents and retains separate source buffers",
            () =>
        {
            var book = Sample( "revision.epub" );
            AddSpineDocument( book, "second", "second.xhtml", "<html xmlns='http://www.w3.org/1999/xhtml'><head><title>Second</title></head><body><h1>Second chapter</h1><p>Independent source.</p></body></html>" );
            book = Task.Run( async () => await Book.LoadBytesAsync( book.Name, await book.ExportBytesAsync() ) ).GetAwaiter().GetResult();
            var studio = OpenRevision( book );
            Execute( studio, "continuous", "entire-epub" );
            Check( studio.Session.Buffers.Any( b => b.Path == "book.xhtml" ) && studio.Session.Buffers.Any( b => b.Path == "second.xhtml" ) );
            var second = studio.Session.Open( BookSide.Revision, "second.xhtml" );
            Check( second.Draft.Contains( "Second chapter" ) && !second.Draft.Contains( "OCR error" ) );
            Execute( studio, "pages" );
            studio.UpdateLayout();
            Check( !studio.Session.HasDrafts );
            var paper = studio.EditorHost.GetVisualDescendants().OfType<DocumentFlowPanel>().Single();
            Check( paper.PageCount > 0 );
            var boundaries = paper.Children.OfType<TextBlock>()
                .Where( t => t.Tag is DocumentLocation )
                .Select( t => ( ( DocumentLocation ) t.Tag! ).Path )
                .ToArray();
            Check( boundaries.SequenceEqual( new[] { "book.xhtml", "second.xhtml" } ) );
            Execute( studio, "view-code" );
            Check( studio.Views.Editors.Count() == 2 );
            Check( !ReferenceEquals( studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ].Document, studio.Views[ BookSide.Revision ].Editors[ "second.xhtml" ].Document ) );
            foreach ( var editor in studio.Views.Editors )
            {
                Check( System.Xml.Linq.XDocument.Parse( editor.Text ).Root?.Name.LocalName == HtmlTags.Html, "A code editor does not hold one XHTML document" );
            }

            Check( !studio.Views[ BookSide.Revision ].Editors[ "second.xhtml" ].Text.Contains( "Chapter boundary" ) );
            Check( !studio.Views[ BookSide.Revision ].Editors[ "second.xhtml" ].Text.Contains( "OCR error" ) );
            Execute( studio, "current-html" );
            Check( studio.State.Scope == BookViewScope.CurrentHtml );
            Check( book.GetDocumentSource( "second.xhtml" ) == second.Baseline );
        } );

        // CODE-01 (9ba2090e, native XHTML source editor): highlighting, line numbers and the shared draft. Issue #537 gave
        // opening the sample revision in Code one owner, OpenSampleRevisionCode.
        Test( "Native code editor highlights XHTML, numbers lines and updates the shared draft",
            () =>
        {
            var ( studio, editor ) = OpenSampleRevisionCode();
            Check( editor.ShowLineNumbers && editor.SyntaxHighlighting is not null && !editor.IsReadOnly );
            editor.Text = editor.Text.Replace( "OCR error", "Native editor draft" );
            Dispatcher.UIThread.RunJobs();
            Check( studio.Session.Open( BookSide.Revision, "book.xhtml" ).Draft.Contains( "Native editor draft" ) );
            Check( studio.Session.Project.After!.GetDocumentSource( "book.xhtml" ).Contains( "OCR error" ) );
            studio.Session.Project.After.Resources[ "test.css" ] = [ .. "p { font-weight: bold; }"u8 ];
            studio.State.ActiveSide = BookSide.Revision;
            studio.State.ActivePath = "test.css";
            studio.State.Scope = BookViewScope.CurrentHtml;
            Execute( studio, "view-code" );
            Check( studio.Views[ BookSide.Revision ].Editors[ "test.css" ].SyntaxHighlighting.Name == "CSS" );
        } );
    }

    /// <summary>Checks that every placed command control's enabled state is its command's availability.</summary>
    private static void CheckPlacedAvailability( StudioWindow studio, string when )
    {
        var stale = studio.Commands
            .Where( entry => entry.Value.Any( control => control.IsEnabled != ( studio.CommandUnavailable( entry.Key ) is null ) ) )
            .Select( entry => entry.Key )
            .ToArray();
        Check( stale.Length == 0, $"Placed commands whose enabled state is not their availability {when}: " + string.Join( ", ", stale ) );
    }
}
