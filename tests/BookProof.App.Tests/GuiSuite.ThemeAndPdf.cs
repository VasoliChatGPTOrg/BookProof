internal sealed partial class GuiSuite
{
    private void ThemeAndPdf()
    {
        Test( "Source syntax selection caret and search colors switch live without changing drafts editor identity or shared grammars",
            () =>
        {
            var fixture = new EditingSession( new ReviewProject
            {
                After = NavigationBook()
            } );
            Pump( fixture.ModifyStyleAsync( BookStyles.Defaults[ 0 ] with
            {
                Properties = new()
                {
                    [ "font-family" ] = "Georgia",
                    [ "font-size" ] = "12pt"
                }
            } ) );
            var book = fixture.Project.After!;
            var cssPath = book.Resources.Keys.Single( path => path.EndsWith( ".css", StringComparison.OrdinalIgnoreCase ) );
            var studio = OpenStudio();
            Pump( studio.LoadBookAsync( BookSide.Original, NavigationBook() ) );
            Pump( studio.LoadBookAsync( BookSide.Revision, book ) );
            studio.State.ViewFor( BookSide.Original, "book.xhtml" ).Editor = EditorView.Code;
            Execute( studio, "view-split" );
            Check( studio.Views[ BookSide.Revision ].Editors.TryGetValue( "book.xhtml", out var xml ), studio.GlobalStatus.Text! );
            var original = studio.Views[ BookSide.Original ].Editors[ "book.xhtml" ];
            var buffer = studio.Session.Open( BookSide.Revision, "book.xhtml" );
            xml!.Text += "<!-- pending invalid source";
            xml.Select( 20, 5 );
            xml.CaretOffset = 25;
            xml.TextArea.Focus();
            var draft = buffer.Draft;
            var revision = buffer.Revision;
            var bytes = Snapshot( book );
            var global = AvaloniaEdit.Highlighting.HighlightingManager.Instance.GetDefinition( "XML" );
            var globalColor = global.GetNamedColor( "AttributeValue" ).Foreground!.GetColor( null );
            AvaloniaEdit.Highlighting.IHighlightingDefinition? light = null;
            foreach ( var theme in new[] { "theme-light", "theme-dark", "theme-light" } )
            {
                Pump( studio.ExecuteAsync( theme ) );
                studio.UpdateLayout();
                Check( ReferenceEquals( xml, studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ] ) && buffer.Draft == draft && buffer.Revision == revision && xml.SelectionStart == 20 && xml.SelectionLength == 5 && xml.CaretOffset == 25 && original.IsReadOnly && buffer.CanUndo );
                CheckPalette( xml );
                CheckPalette( original );
                Check( global.GetNamedColor( "AttributeValue" ).Foreground!.GetColor( null ) == globalColor, "Theme changed the shared library grammar" );
                if ( theme == "theme-light" )
                {
                    if ( light is not null )
                    {
                        Check( ReferenceEquals( light, xml.SyntaxHighlighting ) );
                    }

                    light = xml.SyntaxHighlighting;
                }
                else
                {
                    Check( !ReferenceEquals( light, xml.SyntaxHighlighting ) );
                }
            }
            var retired = xml.SyntaxHighlighting;
            studio.ActivateBookSource( BookSide.Revision, cssPath );
            Execute( studio, "view-code" );
            var css = studio.Views[ BookSide.Revision ].Editors[ cssPath ];
            Check( !css.IsReadOnly && css.SyntaxHighlighting.Name == "CSS" );
            foreach ( var theme in new[] { "theme-dark", "theme-light" } )
            {
                Pump( studio.ExecuteAsync( theme ) );
                CheckPalette( css );
                Check( ReferenceEquals( retired, xml.SyntaxHighlighting ), "Retired editor retained its theme handler" );
            }
            Check( buffer.Draft == draft && Preserved( book, bytes ) );
            studio.CloseTestSession();
            void CheckPalette( AvaloniaEdit.TextEditor editor )
            {
                Avalonia.Media.Color Color( Avalonia.Media.IBrush? brush ) => ( ( Avalonia.Media.ISolidColorBrush ) brush! ).Color;
                var background = Color( editor.Background );
                Check( Color( editor.Foreground ).A == 255 && Contrast( Color( editor.Foreground ), background ) >= 4.5 );
                foreach ( var color in editor.SyntaxHighlighting.NamedHighlightingColors )
                {
                    Check( color.Foreground?.GetColor( null ) is { } foreground && foreground.A == 255 && Contrast( foreground, background ) >= 4.5,
                        $"Low source contrast: {editor.SyntaxHighlighting.Name}/{color.Name} in {studio.ActualThemeVariant}" );
                }

                Check( Contrast( Color( editor.TextArea.SelectionForeground ), Color( editor.TextArea.SelectionBrush ) ) >= 4.5 && Contrast( Color( editor.TextArea.CaretBrush ), background ) >= 3 && Contrast( Color( editor.LineNumbersForeground ), background ) >= 4.5 );
                Check( Contrast( Color( editor.Foreground ), Color( editor.SearchResultsBrush ) ) >= 4.5 && Color( editor.TextArea.Caret.CaretBrush ) == Color( editor.TextArea.CaretBrush ) );
                Check( Contrast( Color( editor.TextArea.TextView.LinkTextForegroundBrush ), background ) >= 4.5, "Native hyperlink overlay bypassed the source palette" );
            }
            double Contrast( Avalonia.Media.Color first, Avalonia.Media.Color second )
            {
                double Linear( byte value )
                {
                    var channel = value / 255d;
                    return channel <= .04045 ? channel / 12.92 : Math.Pow( ( channel + .055 ) / 1.055, 2.4 );
                }
                double Light( Avalonia.Media.Color color ) => .2126 * Linear( color.R ) + .7152 * Linear( color.G ) + .0722 * Linear( color.B );
                var a = Light( first );
                var b = Light( second );
                return ( Math.Max( a, b ) + .05 ) / ( Math.Min( a, b ) + .05 );
            }
        } );
        Test( "Optional themed source overview samples large files navigates lines and persists without source mutation",
            () =>
        {
            var book = NavigationBook();
            var source = "<html xmlns='http://www.w3.org/1999/xhtml'><head/><body>\n" + string.Join( "\n", Enumerable.Range( 1, 1800 ).Select( index => $"<p>Source overview paragraph {index}.</p>" ) ) + "\n</body></html>";
            Pump( book.ReplaceDocumentSourceAsync( "book.xhtml", source ) );
            var studio = OpenStudio( "edit" );
            studio.State.ViewFor( BookSide.Revision, "book.xhtml" ).Editor = EditorView.Code;
            studio.State.Scope = BookViewScope.CurrentHtml;
            Pump( studio.LoadBookAsync( BookSide.Revision, book ) );
            var bytes = Snapshot( book );
            var buffer = studio.Session.Open( BookSide.Revision, "book.xhtml" );
            Check( !studio.EditorHost.GetVisualDescendants().OfType<SourceOverview>().Any() );
            studio.DialogAnswers.SourceView = current => Task.FromResult<SourceViewChoice?>( current with
            {
                Overview = true
            } );
            Execute( studio, "source-view-preferences" );
            studio.UpdateLayout();
            var map = studio.EditorHost.GetVisualDescendants().OfType<SourceOverview>().Single();
            var editor = studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ];
            Check( map.Tag is DocumentLocation { Side: BookSide.Revision, Path: "book.xhtml" } && map.Bounds.Width == 16 && map.Bounds.Height <= 320 && map.Bounds.Height > 0 );
            var peer = Avalonia.Automation.Peers.ControlAutomationPeer.CreatePeerForElement( map );
            Check( peer is not null && peer.GetName().Contains( "book.xhtml" ) && peer.GetHelpText().Contains( "source line" ), "Source overview must expose its descriptions through an automation peer" );
            foreach ( var theme in new[] { "theme-dark", "theme-light" } )
            {
                Pump( studio.ExecuteAsync( theme ) );
                studio.UpdateLayout();
                using var frame = studio.CaptureRenderedFrame();
                Check( frame is not null && map.SamplesDrawn > 0 && map.SamplesDrawn <= 512 );
                Check( map.Surface is Avalonia.Media.ISolidColorBrush && map.Density is Avalonia.Media.ISolidColorBrush && map.Accent is Avalonia.Media.ISolidColorBrush && map.Error is Avalonia.Media.ISolidColorBrush );
                map.RaiseEvent( new KeyEventArgs
                {
                    RoutedEvent = InputElement.KeyDownEvent,
                    Key = Key.End
                } );
                Check( editor.TextArea.Caret.Line == editor.Document.LineCount && editor.IsKeyboardFocusWithin );
                map.RaiseEvent( new KeyEventArgs
                {
                    RoutedEvent = InputElement.KeyDownEvent,
                    Key = Key.Home
                } );
                Check( editor.CaretOffset == 0 );
                var point = map.TranslatePoint( new Point( 8, map.Bounds.Height / 2 ), studio )!.Value;
                studio.MouseDown( point, MouseButton.Left );
                studio.MouseUp( point, MouseButton.Left );
                Dispatcher.UIThread.RunJobs();
                Check( Math.Abs( editor.TextArea.Caret.Line - editor.Document.LineCount / 2 ) <= 2 );
                var color = ( ( Avalonia.Media.ISolidColorBrush ) map.Density! ).Color;
                studio.DocumentHost.IsEnabled = false;
                studio.UpdateLayout();
                Check( ( ( Avalonia.Media.ISolidColorBrush ) map.Density! ).Color != color && editor.Opacity < 1 );
                var caret = editor.CaretOffset;
                map.RaiseEvent( new KeyEventArgs
                {
                    RoutedEvent = InputElement.KeyDownEvent,
                    Key = Key.End
                } );
                Check( editor.CaretOffset == caret );
                studio.DocumentHost.IsEnabled = true;
            }
            editor.Text += "<broken>";
            Check( Avalonia.Automation.AutomationProperties.GetName( map )!.Contains( "syntax error at line" ) && buffer.Error is not null );
            editor.Text = source;
            Check( buffer.Error is null && !buffer.Modified );
            var projectPath = Path.Combine( temp, "source-overview.bookproof" );
            Pump( studio.SaveProjectToAsync( projectPath ) );
            Pump( studio.LoadProjectLiveAsync( projectPath ) );
            Check( studio.State.ViewFor( BookSide.Revision, "book.xhtml" ).ShowSourceOverview && studio.EditorHost.GetVisualDescendants().OfType<SourceOverview>().Count() == 1 && bytes.All( item => studio.Session.Project.After!.Resources[ item.Key ].SequenceEqual( item.Value ) ) );
            var current = studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ];
            var offset = current.CaretOffset;
            map.RaiseEvent( new KeyEventArgs
            {
                RoutedEvent = InputElement.KeyDownEvent,
                Key = Key.End
            } );
            Check( current.CaretOffset == offset, "Retired overview navigated the reopened editor" );
            studio.DialogAnswers.SourceView = choice => Task.FromResult<SourceViewChoice?>( choice with
            {
                Overview = false
            } );
            Execute( studio, "source-view-preferences" );
            Check( !studio.EditorHost.GetVisualDescendants().OfType<SourceOverview>().Any() && !studio.Session.HasDrafts );
            studio.CloseTestSession();
        } );
        Test( "Themed diff text validation icons and read-only source overview retain semantic roles across theme changes",
            () =>
        {
            var studio = StartupDemo();
            Execute( studio, "mode-compare", "sync-manual" );
            Avalonia.Media.Color? previousBackground = null;
            foreach ( var theme in new[] { "theme-light", "theme-dark" } )
            {
                Pump( studio.ExecuteAsync( theme ) );
                studio.UpdateLayout();
                var runs = studio.EditorHost.GetVisualDescendants().OfType<SelectableTextBlock>()
                    .SelectMany( text => text.Inlines?.OfType<Run>() ?? [] )
                    .Where( run => run.Background is Avalonia.Media.ISolidColorBrush )
                    .ToArray();
                Check( runs.Length > 0 && runs.Any( run => run.TextDecorations == Avalonia.Media.TextDecorations.Strikethrough ) && runs.Any( run => run.TextDecorations == Avalonia.Media.TextDecorations.Underline ) );
                foreach ( var run in runs )
                {
                    Check( run.Foreground is Avalonia.Media.ISolidColorBrush && run.Background is Avalonia.Media.ISolidColorBrush );
                    var ink = ( ( Avalonia.Media.ISolidColorBrush ) run.Foreground! ).Color;
                    var paper = ( ( Avalonia.Media.ISolidColorBrush ) run.Background! ).Color;
                    double Linear( byte value )
                    {
                        var channel = value / 255d;
                        return channel <= .04045 ? channel / 12.92 : Math.Pow( ( channel + .055 ) / 1.055, 2.4 );
                    }
                    double Light( Avalonia.Media.Color color ) => .2126 * Linear( color.R ) + .7152 * Linear( color.G ) + .0722 * Linear( color.B );
                    var a = Light( ink );
                    var b = Light( paper );
                    Check( ( Math.Max( a, b ) + .05 ) / ( Math.Min( a, b ) + .05 ) >= 4.5, "Low rendered diff contrast" );
                }
                var background = ( ( Avalonia.Media.ISolidColorBrush ) runs[ 0 ].Background! ).Color;
                if ( previousBackground is { } old )
                {
                    Check( old != background, "Diff did not recolor live" );
                }

                previousBackground = background;
                Check( Find<ListBox>( studio, "StudioProblems" ).Items.OfType<InspectionRow>().Any( row => row.Severity == "Warning" ) && studio.GlobalStatus.Foreground is Avalonia.Media.ISolidColorBrush );
            }
            var original = studio.Session.Project.Before!;
            var bytes = Snapshot( original );
            studio.ActivateBookSource( BookSide.Original, "original.html" );
            Execute( studio, "view-code" );
            studio.DialogAnswers.SourceView = choice => Task.FromResult<SourceViewChoice?>( choice with
            {
                Overview = true
            } );
            Execute( studio, "source-view-preferences" );
            var map = studio.EditorHost.GetVisualDescendants().OfType<SourceOverview>().Single();
            map.RaiseEvent( new KeyEventArgs
            {
                RoutedEvent = InputElement.KeyDownEvent,
                Key = Key.End
            } );
            Check( studio.Views[ BookSide.Original ].Editors[ "original.html" ].IsReadOnly && Avalonia.Automation.AutomationProperties.GetName( map )!.Contains( "read-only" ) && Preserved( original, bytes ) && !studio.Session.HasDrafts );
            studio.CloseTestSession();
        } );
        Test( "Inspector PDF preview shares the current raster retains collapsed state and leaves Edit source drafts intact",
            () =>
        {
            var studio = OpenStudio( "edit" );
            Pump( studio.LoadBookAsync( BookSide.Revision, NavigationBook() ) );
            Execute( studio, "view-code" );
            var expander = Find<Expander>( studio, "StudioInspectorPdf" );
            var preview = Find<PdfReferenceImage>( studio, "StudioInspectorPdfImage" );
            var status = Find<TextBlock>( studio, "StudioInspectorPdfStatus" );
            Check( !expander.IsExpanded && preview.Source is null );
            expander.IsExpanded = true;
            studio.UpdateLayout();
            Check( preview.Source is null && status.Text!.Contains( "No PDF" ) && !Find<Button>( studio, "StudioInspectorPdfNext" ).IsEnabled );
            var buffer = studio.Session.Open( BookSide.Revision, "book.xhtml" );
            studio.Session.UpdateDraft( buffer, buffer.Draft + "<!-- preview draft -->" );
            var draft = buffer.Draft;
            var bytes = SampleBytes( "source.pdf" );
            var calls = 0;
            studio.PdfRenderer = new PdfPageCache( studio.Options.Pdf, ( _, page ) =>
                    {
                        Interlocked.Increment( ref calls );
                        return PdfPng( 80 + page );
                    } );
            Pump( studio.LoadLivePdfAsync( bytes, "inspector.pdf" ) );
            var editor = studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ];
            editor.Select( 15, 5 );
            editor.CaretOffset = 20;
            var raster = preview.Source;
            Check( raster is not null && status.Text!.Contains( "PDF page 1 of " + studio.LivePdfCount ) && calls == 1 );
            var version = studio.Session.ChangeVersion;
            expander.IsExpanded = false;
            Check( preview.Source is null );
            expander.IsExpanded = true;
            Check( ReferenceEquals( raster, preview.Source ) && calls == 1 && studio.Session.ChangeVersion == version && editor.SelectionLength == 5 );
            Find<Button>( studio, "StudioInspectorPdfNext" ).RaiseEvent( new RoutedEventArgs( Button.ClickEvent ) );
            Pump( studio.PdfRenderTask );
            Check( studio.Session.Project.PdfPage == 2 && !studio.State.PdfFocused && studio.State.Mode == WorkMode.Edit && studio.State.ActivePath == "book.xhtml" && ReferenceEquals( editor, studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ] ) && buffer.Draft == draft );
            Execute( studio, "pdf-night-colors" );
            Check( status.Text!.Contains( "Night colors" ) && Avalonia.Automation.AutomationProperties.GetName( preview )!.Contains( "display only" ) );
            Execute( studio, "three-way" );
            var full = studio.EditorHost.GetVisualDescendants().OfType<PdfReferenceImage>().Single();
            Check( expander.IsExpanded && ReferenceEquals( full.Source, preview.Source ) );
            studio.DialogAnswers.PdfRegion = region => Task.FromResult<PdfReferenceRegion?>( region );
            Execute( studio, "pdf-reference-region" );
            Check( preview.Region is not null && preview.Region == full.Region && studio.Session.Project.PdfVerifications.Count == 0 );
            Execute( studio, "pdf-previous" );
            Check( ReferenceEquals( preview.Source, full.Source ) && preview.Region is null );
            Execute( studio, "pdf-next" );
            Check( preview.Region is not null && preview.Region == full.Region );
            expander.IsExpanded = false;
            studio.ActivateBookSource( BookSide.Revision, "book.xhtml" );
            Execute( studio, "view-split" );
            Check( studio.State.Editor == EditorView.Split && !expander.IsExpanded && preview.Source is null && buffer.Draft == draft && studio.Session.Project.PdfContent.SequenceEqual( bytes ) );
            studio.CloseTestSession();
            Check( preview.Source is null );
        } );
        Test( "Inspector PDF preview hides stale pages offers retry and clears when opening a project without a scan",
            () =>
        {
            var studio = OpenStudio( "edit" );
            Pump( studio.LoadBookAsync( BookSide.Revision, NavigationBook() ) );
            var expander = Find<Expander>( studio, "StudioInspectorPdf" );
            expander.IsExpanded = true;
            var preview = Find<PdfReferenceImage>( studio, "StudioInspectorPdfImage" );
            var status = Find<TextBlock>( studio, "StudioInspectorPdfStatus" );
            var release = new ManualResetEventSlim();
            var started = new ManualResetEventSlim();
            var block = true;
            studio.PdfRenderer = new PdfPageCache( studio.Options.Pdf,
                ( _, page ) =>
                    {
                        if ( page == 2 && block )
                        {
                            started.Set();
                            if ( !release.Wait( TimeSpan.FromSeconds( 10 ) ) )
                            {
                                throw new TimeoutException( "Preview worker was not released" );
                            }
                            throw new IOException( "Preview render failure" );
                        }
                        return PdfPng( 70 + page );
                    } );
            Pump( studio.LoadLivePdfAsync( SampleBytes( "source.pdf" ), "preview-errors.pdf" ) );
            Check( preview.Source is not null );
            var pending = studio.ExecuteAsync( "pdf-next" );
            WaitForUi( () => started.IsSet );
            Check( preview.Source is null && !preview.IsVisible && status.Text!.Contains( "Rendering PDF page 2" ) );
            release.Set();
            Pump( pending );
            Check( preview.Source is null && status.Text!.Contains( "Preview render failure" ) && Find<Button>( studio, "StudioInspectorPdfRetry" ).IsVisible );
            block = false;
            Find<Button>( studio, "StudioInspectorPdfRetry" ).RaiseEvent( new RoutedEventArgs( Button.ClickEvent ) );
            Pump( studio.PdfRenderTask );
            Check( preview.Source is not null && !Find<Button>( studio, "StudioInspectorPdfRetry" ).IsVisible && status.Text!.Contains( "PDF page 2" ) );
            var withoutPdf = new ReviewProject
            {
                After = NavigationBook()
            };
            var path = Path.Combine( temp, "inspector-without-pdf.bookproof" );
            Pump( withoutPdf.SaveAsync( path ) );
            Pump( studio.LoadProjectLiveAsync( path ) );
            Check( preview.Source is null && !preview.IsVisible && status.Text!.Contains( "No PDF" ) && expander.IsExpanded && !Find<Button>( studio, "StudioInspectorPdfNext" ).IsEnabled );
            studio.CloseTestSession();
        } );
        Test( "PDF zoom fits width or the whole page inside its inset and manual steps stay within view bounds",
            () =>
        {
            var raster = new Size( 1000, 2000 );
            Check( PdfZoom.Fit( false, new Size( 520, 400 ), raster, 120, 20 ) == .5 );
            Check( PdfZoom.Fit( true, new Size( 520, 420 ), raster, 120, 20 ) == .2 );
            Check( PdfZoom.Fit( false, new Size( 50, 400 ), raster, 120, 20 ) == .12 );
            Check( PdfZoom.Stepped( 1, true ) == 1.25 && PdfZoom.Stepped( 1, false ) == .75 );
            Check( PdfZoom.Stepped( PdfViewState.MaximumZoom, true ) == PdfViewState.MaximumZoom && PdfZoom.Stepped( PdfViewState.MinimumZoom, false ) == PdfViewState.MinimumZoom );
        } );
        Test( "PDF night display transforms a copy while original raster colors dimensions and cache input remain intact",
            () =>
        {
            var png = PdfColorPng();
            var copy = png.ToArray();
            using var original = PdfDisplayBitmap.Create( png, false );
            using var night = PdfDisplayBitmap.Create( png, true );
            Check( original.PixelSize == night.PixelSize && night.PixelSize == new PixelSize( 4, 1 ) && png.SequenceEqual( copy ) );
            Check( PdfPixel( original, 0 ) == SkiaSharp.SKColors.Black && PdfPixel( original, 1 ) == SkiaSharp.SKColors.White );
            var paper = PdfPixel( night, 1 );
            var ink = PdfPixel( night, 0 );
            Check( Math.Abs( paper.Red - 27 ) <= 1 && Math.Abs( paper.Green - 36 ) <= 1 && Math.Abs( paper.Blue - 43 ) <= 1,
                $"Night paper was {paper}" );
            Check( Math.Abs( ink.Red - 217 ) <= 1 && Math.Abs( ink.Green - 227 ) <= 1 && Math.Abs( ink.Blue - 234 ) <= 1,
                $"Night ink was {ink}" );
            using var restored = PdfDisplayBitmap.Create( png, false );
            for ( var x = 0; x < 4; x ++ )
            {
                Check( PdfPixel( restored, x ) == PdfPixel( original, x ) );
            }
        } );
        Test( "PDF night colors stay independent of app and EPUB paper themes retain drafts and reopen with the project",
            () =>
        {
            var studio = StartupDemo();
            Execute( studio, "three-way", "sync-manual" );
            studio.ActivateBookSource( BookSide.Revision, "book.xhtml" );
            Execute( studio, "view-code" );
            var bytes = studio.Session.Project.PdfContent;
            var book = studio.Session.Project.After!;
            var baseline = Snapshot( book );
            var calls = 0;
            var png = PdfColorPng();
            studio.PdfRenderer.Dispose();
            studio.PdfRenderer = new( studio.Options.Pdf, ( _, _ ) =>
                    {
                        Interlocked.Increment( ref calls );
                        return png;
                    } );
            studio.PdfRenderer.Bind( studio.Session.Project.PdfContent );
            Execute( studio, "pdf-retry" );
            var image = studio.EditorHost.GetVisualDescendants().OfType<PdfReferenceImage>().Single();
            var original = image.Source;
            Execute( studio, "theme-dark" );
            Check( !studio.State.PdfView.NightColors && ReferenceEquals( original, image.Source ) );
            Execute( studio, "paper-theme" );
            image = studio.EditorHost.GetVisualDescendants().OfType<PdfReferenceImage>().Single();
            Check( !studio.State.PdfView.NightColors && ReferenceEquals( original, image.Source ) );
            var source = studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ];
            var buffer = studio.Session.Open( BookSide.Revision, "book.xhtml" );
            source.Text += "<!-- retained during PDF appearance -->";
            var draft = buffer.Draft;
            source.TextArea.Focus();
            var page = studio.Session.Project.PdfPage;
            var cached = studio.PdfRenderer.CachedBytes;
            var zoom = studio.State.PdfView.Zoom;
            var command = studio.ExecuteAsync( "pdf-night-colors" );
            Pump( command );
            Check( studio.State.PdfView.NightColors && calls == 1 && studio.PdfRenderer.CachedBytes == cached && studio.Session.Project.PdfPage == page && studio.State.PdfView.Zoom == zoom );
            Check( ReferenceEquals( source, studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ] ) && source.IsKeyboardFocusWithin && buffer.Draft == draft && Preserved( book, baseline ) && studio.Session.Project.PdfContent.SequenceEqual( bytes ) );
            Check( PdfPixel( ( Avalonia.Media.Imaging.Bitmap ) image.Source!, 1 ).Red <= 28 && Avalonia.Automation.AutomationProperties.GetName( image )!.Contains( "display only" ) && studio.Commands[ "pdf-night-colors" ].OfType<MenuItem>().Single().IsChecked == true );
            var item = studio.Commands[ "pdf-night-colors" ].OfType<MenuItem>().Single();
            item.RaiseEvent( new RoutedEventArgs( MenuItem.ClickEvent ) );
            Pump( studio.PdfRenderTask );
            Check( !studio.State.PdfView.NightColors, $"Menu did not disable night (enabled {item.IsEnabled}, effective {item.IsEffectivelyEnabled}): {studio.GlobalStatus.Text}" );
            Check( PdfPixel( ( Avalonia.Media.Imaging.Bitmap ) image.Source!, 1 ) == SkiaSharp.SKColors.White,
                $"Menu left night pixel: {PdfPixel( ( Avalonia.Media.Imaging.Bitmap ) image.Source!, 1 )}; {studio.GlobalStatus.Text}" );
            Check( calls == 1, $"Appearance requested {calls} native page renders" );
            Check( buffer.Draft == draft, "Menu changed the source draft" );
            Execute( studio, "pdf-night-colors" );
            var path = Path.Combine( temp, "pdf-night.bookproof" );
            Pump( studio.SaveProjectToAsync( path ) );
            Pump( studio.LoadProjectLiveAsync( path ) );
            Check( studio.State.PdfView.NightColors && studio.Session.Project.PdfContent.SequenceEqual( bytes ) && studio.Session.Project.After!.GetDocumentSource( "book.xhtml" ) == draft && studio.Commands[ "pdf-night-colors" ].OfType<MenuItem>().Single().IsChecked == true );
            var regionDialogs = 0;
            studio.DialogAnswers.PdfRegion = region =>
                    {
                        regionDialogs ++;
                        return Task.FromResult<PdfReferenceRegion?>( region );
                    };
            studio.Commands[ "pdf-reference-region" ].OfType<MenuItem>().Single().RaiseEvent( new RoutedEventArgs( MenuItem.ClickEvent ) );
            Dispatcher.UIThread.RunJobs();
            Check( regionDialogs == 1 && studio.Session.Project.PdfRegions.Count == 1 && studio.State.PdfView.NightColors );
            image = studio.EditorHost.GetVisualDescendants().OfType<PdfReferenceImage>().Single();
            Check( Avalonia.Automation.AutomationProperties.GetHelpText( image )!.Contains( "Night colors" ) && Avalonia.Automation.AutomationProperties.GetHelpText( image )!.Contains( "Manual reference rectangle" ) );
            Pump( studio.LoadLivePdfAsync( bytes.ToArray(), "replacement-scan.pdf" ) );
            Check( !studio.State.PdfView.NightColors && studio.Session.Project.PdfContent.SequenceEqual( bytes ) );
            studio.CloseTestSession();
        } );
        Test( "PDF night display cannot be replaced by a late original-color page request",
            () =>
        {
            var studio = StartupDemo();
            Execute( studio, "three-way", "sync-manual" );
            studio.Session.ShowPdfPage( 1 );
            using var gate = new ManualResetEventSlim();
            var entered = new TaskCompletionSource( TaskCreationOptions.RunContinuationsAsynchronously );
            studio.PdfRenderer.Dispose();
            studio.PdfRenderer = new( studio.Options.Pdf, ( _, page ) =>
                    {
                        if ( page == 2 )
                        {
                            entered.TrySetResult();
                            gate.Wait();
                        }
                        return PdfColorPng();
                    } );
            studio.PdfRenderer.Bind( studio.Session.Project.PdfContent );
            Execute( studio, "pdf-retry" );
            var input = studio.EditorHost.GetVisualDescendants().OfType<NumericUpDown>().Single();
            input.Value = 2;
            Dispatcher.UIThread.RunJobs();
            var old = studio.PdfRenderTask;
            Pump( entered.Task );
            var night = studio.ExecuteAsync( "pdf-night-colors" );
            input.Value = 1;
            Dispatcher.UIThread.RunJobs();
            Pump( studio.PdfRenderTask );
            var image = studio.EditorHost.GetVisualDescendants().OfType<PdfReferenceImage>().Single();
            Check( studio.State.PdfView.NightColors && PdfPixel( ( Avalonia.Media.Imaging.Bitmap ) image.Source!, 1 ).Red <= 28 );
            gate.Set();
            Pump( old );
            Pump( night );
            Check( studio.Session.Project.PdfPage == 1 && studio.State.PdfView.NightColors && PdfPixel( ( Avalonia.Media.Imaging.Bitmap ) image.Source!, 1 ).Red <= 28 );
            studio.CloseTestSession();
        } );

        Test( "Brand logo uses an independent vector asset with live themed contrast at compact sizes",
            () =>
        {
            var studio = OpenStudio( "edit" );
            var logo = Find<Border>( studio, "StudioBrandMark" );
            var mark = logo.GetVisualDescendants().OfType<Avalonia.Controls.Shapes.Path>().Single();
            var geometry = mark.Data;
            var light = default( Avalonia.Media.Color );
            var dark = default( Avalonia.Media.Color );
            double Luminance( Avalonia.Media.Color color )
            {
                double Linear( byte value )
                {
                    var x = value / 255d;
                    return x <= .04045 ? x / 12.92 : Math.Pow( ( x + .055 ) / 1.055, 2.4 );
                }
                return .2126 * Linear( color.R ) + .7152 * Linear( color.G ) + .0722 * Linear( color.B );
            }
            double Contrast( Avalonia.Media.Color a, Avalonia.Media.Color b )
            {
                var x = Luminance( a );
                var y = Luminance( b );
                return ( Math.Max( x, y ) + .05 ) / ( Math.Min( x, y ) + .05 );
            }
            foreach ( var theme in new[] { "light", "dark", "light" } )
            {
                Pump( studio.ExecuteAsync( "theme-" + theme ) );
                Dispatcher.UIThread.RunJobs();
                studio.UpdateLayout();
                var ink = ( Avalonia.Media.ISolidColorBrush ) mark.Fill!;
                var background = ( Avalonia.Media.ISolidColorBrush ) logo.Background!;
                var canvas = ( Avalonia.Media.ISolidColorBrush ) studio.Background!;
                Check( ink.Opacity == 1 && background.Opacity == 1 && ink.Color.A == 255 && background.Color.A == 255 && Contrast( ink.Color, background.Color ) >= 4.5 && Contrast( background.Color, canvas.Color ) >= 3,
                    $"Brand contrast failed in {theme}" );
                Check( ReferenceEquals( geometry, mark.Data ) && !mark.Classes.Contains( "studio-icon" ) && mark.Stroke is null && Avalonia.Automation.AutomationProperties.GetAccessibilityView( logo ) == Avalonia.Automation.AccessibilityView.Raw && !logo.GetVisualDescendants().OfType<TextBlock>().Any() );
                if ( theme == "light" )
                {
                    light = ink.Color;
                }
                else
                {
                    dark = ink.Color;
                }

                foreach ( var size in new[] { 16, 20, 24, 26 } )
                {
                    logo.Width = logo.Height = size;
                    studio.UpdateLayout();
                    Check( logo.Bounds.Width == size && logo.Bounds.Height == size && mark.Bounds.Width > 0 && mark.Bounds.Height > 0 );
                }
                if ( Environment.GetEnvironmentVariable( "BOOKPROOF_CAPTURE_DIR" ) is { Length: > 0 } captures )
                {
                    Directory.CreateDirectory( captures );
                    studio.CaptureRenderedFrame()?.Save( Path.Combine( captures, "brand-" + theme + ".png" ), Avalonia.Media.Imaging.PngBitmapEncoderOptions.Default );
                }
            }
            Check( light != dark );
            studio.CloseTestSession();
        } );

        Test( "Appearance persists and native System restores OS tracking",
            () =>
        {
            var studio = OpenStudio();
            Execute( studio, "theme-dark" );
            Check( studio.ActualThemeVariant == Avalonia.Styling.ThemeVariant.Dark );
            StudioAppearance.Show( AppearancePreference.Light );
            studio.Appearance.Load();
            Check( StudioAppearance.Current == AppearancePreference.Dark && studio.Appearance.SettingsPath == Path.Combine( temp, "appearance.json" ) );
            Execute( studio, "theme-system" );
            Check( Application.Current!.RequestedThemeVariant == Avalonia.Styling.ThemeVariant.Default );
            studio.CloseTestSession();
            StudioAppearance.Show( AppearancePreference.Light );
        } );
    }
}
