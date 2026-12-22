using System.Diagnostics;
using System.Text;
using System.Xml.Linq;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Styling;
using AvaloniaEdit.Highlighting;
using Microsoft.Extensions.DependencyInjection;
using SkiaSharp;
using TextEditor = AvaloniaEdit.TextEditor;

namespace Vipl.BookProof.App.Tests;

public sealed partial class SynchronizationChecks
{
    [ AvaloniaFact( DisplayName = "Source syntax selection caret and search colors switch live without changing drafts editor identity or shared grammars" ) ]
    public void SourceColorsSwitchLive()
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
        var studio = OpenBooks( NavigationBook(), book );
        studio.State.ViewFor( BookSide.Original, "book.xhtml" ).Editor = EditorView.Code;
        Execute( studio, "view-split" );
        Assert.True( studio.Views[ BookSide.Revision ].Editors.TryGetValue( "book.xhtml", out var xml ), studio.GlobalStatus.Text! );
        var original = studio.Views[ BookSide.Original ].Editors[ "book.xhtml" ];
        var buffer = studio.Session.Open( BookSide.Revision, "book.xhtml" );
        xml!.Text += "<!-- pending invalid source";
        xml.Select( 20, 5 );
        xml.CaretOffset = 25;
        xml.TextArea.Focus();
        var draft = buffer.Draft;
        var revision = buffer.Revision;
        var bytes = Snapshot( book );
        var global = HighlightingManager.Instance.GetDefinition( "XML" );
        var globalColor = global.GetNamedColor( "AttributeValue" ).Foreground!.GetColor( null );
        IHighlightingDefinition? light = null;
        foreach ( var theme in new[] { "theme-light", "theme-dark", "theme-light" } )
        {
            Pump( studio.ExecuteAsync( theme ) );
            studio.UpdateLayout();
            Assert.True( ReferenceEquals( xml, studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ] ) && buffer.Draft == draft && buffer.Revision == revision && xml is { SelectionStart: 20, SelectionLength: 5, CaretOffset: 25 } && original.IsReadOnly && buffer.CanUndo );
            CheckPalette( xml );
            CheckPalette( original );
            Assert.True( global.GetNamedColor( "AttributeValue" ).Foreground!.GetColor( null ) == globalColor, "Theme changed the shared library grammar" );
            if ( theme == "theme-light" )
            {
                if ( light is not null )
                {
                    Assert.True( ReferenceEquals( light, xml.SyntaxHighlighting ) );
                }

                light = xml.SyntaxHighlighting;
            }
            else
            {
                Assert.False( ReferenceEquals( light, xml.SyntaxHighlighting ) );
            }
        }
        var retired = xml.SyntaxHighlighting;
        studio.ActivateBookSource( BookSide.Revision, cssPath );
        Execute( studio, "view-code" );
        var css = studio.Views[ BookSide.Revision ].Editors[ cssPath ];
        Assert.True( !css.IsReadOnly && css.SyntaxHighlighting.Name == "CSS" );
        foreach ( var theme in new[] { "theme-dark", "theme-light" } )
        {
            Pump( studio.ExecuteAsync( theme ) );
            CheckPalette( css );
            Assert.True( ReferenceEquals( retired, xml.SyntaxHighlighting ), "Retired editor retained its theme handler" );
        }
        Assert.True( buffer.Draft == draft && Preserved( book, bytes ) );
        studio.CloseTestSession();
        return;

        void CheckPalette( TextEditor editor )
        {
            var background = Color( editor.Background );
            Assert.True( Color( editor.Foreground ).A == 255 && Contrast( Color( editor.Foreground ), background ) >= 4.5 );
            foreach ( var color in editor.SyntaxHighlighting.NamedHighlightingColors )
            {
                Assert.True( color.Foreground?.GetColor( null ) is { A: 255 } foreground && Contrast( foreground, background ) >= 4.5,
                    $"Low source contrast: {editor.SyntaxHighlighting.Name}/{color.Name} in {studio.ActualThemeVariant}" );
            }

            Assert.True( Contrast( Color( editor.TextArea.SelectionForeground ), Color( editor.TextArea.SelectionBrush ) ) >= 4.5 && Contrast( Color( editor.TextArea.CaretBrush ), background ) >= 3 && Contrast( Color( editor.LineNumbersForeground ), background ) >= 4.5 );
            Assert.True( Contrast( Color( editor.Foreground ), Color( editor.SearchResultsBrush ) ) >= 4.5 && Color( editor.TextArea.Caret.CaretBrush ) == Color( editor.TextArea.CaretBrush ) );
            Assert.True( Contrast( Color( editor.TextArea.TextView.LinkTextForegroundBrush ), background ) >= 4.5, "Native hyperlink overlay bypassed the source palette" );
            return;
            Color Color( IBrush? brush ) => ( ( ISolidColorBrush ) brush! ).Color;
        }
    }

    // Introduced by 0517f6db "Theme live source editors and add a bounded accessible source overview" (no issue
    // cited): the optional source overview samples large files, navigates lines and persists without changing the
    // source. Issue #503 (TD-56): the project round trip calls the shared ReopenProject, so renaming the temp
    // folder member to TempDirectory leaves no copied block.
    [ AvaloniaFact( DisplayName = "Optional themed source overview samples large files navigates lines and persists without source mutation" ) ]
    public void SourceOverviewNavigatesLargeFiles()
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
        Assert.False( studio.EditorHost.GetVisualDescendants().OfType<SourceOverview>().Any() );
        studio.DialogAnswers.SourceView = current => Task.FromResult<SourceViewChoice?>( current with
        {
            Overview = true
        } );
        Execute( studio, "source-view-preferences" );
        studio.UpdateLayout();
        var map = studio.EditorHost.GetVisualDescendants().OfType<SourceOverview>().Single();
        var editor = studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ];
        Assert.True( map is { Tag: DocumentLocation { Side: BookSide.Revision, Path: "book.xhtml" }, Bounds: { Width: 16, Height: <= 320 and > 0 } } );
        var peer = ControlAutomationPeer.CreatePeerForElement( map );
        Assert.True( peer.GetName().Contains( "book.xhtml" ) && peer.GetHelpText().Contains( "source line" ), "Source overview must expose its descriptions through an automation peer" );
        foreach ( var theme in new[] { "theme-dark", "theme-light" } )
        {
            Pump( studio.ExecuteAsync( theme ) );
            studio.UpdateLayout();
            using var frame = studio.CaptureRenderedFrame();
            Assert.True( frame is not null && map.SamplesDrawn is > 0 and <= 512 );
            Assert.True( map is { Surface: ISolidColorBrush, Density: ISolidColorBrush, Accent: ISolidColorBrush, Error: ISolidColorBrush } );
            map.RaiseEvent( new KeyEventArgs
            {
                RoutedEvent = InputElement.KeyDownEvent,
                Key = Key.End
            } );
            Assert.True( editor.TextArea.Caret.Line == editor.Document.LineCount && editor.IsKeyboardFocusWithin );
            map.RaiseEvent( new KeyEventArgs
            {
                RoutedEvent = InputElement.KeyDownEvent,
                Key = Key.Home
            } );
            Assert.Equal( 0, editor.CaretOffset );
            var point = map.TranslatePoint( new Point( 8, map.Bounds.Height / 2 ), studio )!.Value;
            ClickAt( studio, point );
            Assert.True( Math.Abs( editor.TextArea.Caret.Line - editor.Document.LineCount / 2 ) <= 2 );
            var color = ( ( ISolidColorBrush ) map.Density! ).Color;
            studio.DocumentHost.IsEnabled = false;
            studio.UpdateLayout();
            Assert.True( ( ( ISolidColorBrush ) map.Density! ).Color != color && editor.Opacity < 1 );
            var caret = editor.CaretOffset;
            map.RaiseEvent( new KeyEventArgs
            {
                RoutedEvent = InputElement.KeyDownEvent,
                Key = Key.End
            } );
            Assert.True( editor.CaretOffset == caret );
            studio.DocumentHost.IsEnabled = true;
        }
        editor.Text += "<broken>";
        Assert.True( AutomationProperties.GetName( map )!.Contains( "syntax error at line" ) && buffer.Error is not null );
        editor.Text = source;
        Assert.True( buffer.Error is null && !buffer.Modified );
        ReopenProject( studio, "source-overview.bookproof" );
        Assert.True( studio.State.ViewFor( BookSide.Revision, "book.xhtml" ).ShowSourceOverview && studio.EditorHost.GetVisualDescendants().OfType<SourceOverview>().Count() == 1 && bytes.All( item => studio.Session.Project.After!.Resources[ item.Key ].SequenceEqual( item.Value ) ) );
        var current = studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ];
        var offset = current.CaretOffset;
        map.RaiseEvent( new KeyEventArgs
        {
            RoutedEvent = InputElement.KeyDownEvent,
            Key = Key.End
        } );
        Assert.True( current.CaretOffset == offset, "Retired overview navigated the reopened editor" );
        studio.DialogAnswers.SourceView = choice => Task.FromResult<SourceViewChoice?>( choice with
        {
            Overview = false
        } );
        Execute( studio, "source-view-preferences" );
        Assert.True( !studio.EditorHost.GetVisualDescendants().OfType<SourceOverview>().Any() && !studio.Session.HasDrafts );
    }

    [ AvaloniaFact( DisplayName = "Themed diff text validation icons and read-only source overview retain semantic roles across theme changes" ) ]
    public void DiffTextAndIconsKeepTheirRoles()
    {
        var studio = StartupDemo();
        Execute( studio, "mode-compare", "sync-manual" );
        Color? previousBackground = null;
        foreach ( var theme in new[] { "theme-light", "theme-dark" } )
        {
            Pump( studio.ExecuteAsync( theme ) );
            studio.UpdateLayout();
            var runs = studio.EditorHost.GetVisualDescendants().OfType<SelectableTextBlock>()
                .SelectMany( text => text.Inlines?.OfType<Run>() ?? [] )
                .Where( run => run.Background is ISolidColorBrush )
                .ToArray();
            Assert.True( runs.Length > 0 && runs.Any( run => run.TextDecorations == TextDecorations.Strikethrough ) && runs.Any( run => run.TextDecorations == TextDecorations.Underline ) );
            foreach ( var run in runs )
            {
                Assert.True( run is { Foreground: ISolidColorBrush, Background: ISolidColorBrush } );
                var ink = ( ( ISolidColorBrush ) run.Foreground! ).Color;
                var paper = ( ( ISolidColorBrush ) run.Background! ).Color;

                var a = Light( ink );
                var b = Light( paper );
                Assert.True( ( Math.Max( a, b ) + .05 ) / ( Math.Min( a, b ) + .05 ) >= 4.5, "Low rendered diff contrast" );
                continue;

                double Linear( byte value )
                {
                    var channel = value / 255d;
                    return channel <= .04045 ? channel / 12.92 : Math.Pow( ( channel + .055 ) / 1.055, 2.4 );
                }

                double Light( Color color ) => .2126 * Linear( color.R ) + .7152 * Linear( color.G ) + .0722 * Linear( color.B );
            }
            var background = ( ( ISolidColorBrush ) runs[ 0 ].Background! ).Color;
            if ( previousBackground is { } old )
            {
                Assert.True( old != background, "Diff did not recolor live" );
            }

            previousBackground = background;
            Assert.True( Find<ListBox>( studio, "StudioProblems" ).Items.OfType<InspectionRow>().Any( row => row.Severity == "Warning" ) && studio.GlobalStatus.Foreground is ISolidColorBrush );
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
        Assert.True( studio.Views[ BookSide.Original ].Editors[ "original.html" ].IsReadOnly && AutomationProperties.GetName( map )!.Contains( "read-only" ) && Preserved( original, bytes ) && !studio.Session.HasDrafts );
    }

    [ AvaloniaFact( DisplayName = "Inspector PDF preview shares the current raster retains collapsed state and leaves Edit source drafts intact" ) ]
    public void InspectorPdfPreviewSharesRaster()
    {
        var studio = OpenRevision( NavigationBook() );
        Execute( studio, "view-code" );
        var expander = Find<Expander>( studio, "StudioInspectorPdf" );
        var preview = Find<PdfReferenceImage>( studio, "StudioInspectorPdfImage" );
        var status = Find<TextBlock>( studio, "StudioInspectorPdfStatus" );
        Assert.True( !expander.IsExpanded && preview.Source is null );
        expander.IsExpanded = true;
        studio.UpdateLayout();
        Assert.True( preview.Source is null && status.Text!.Contains( "No PDF" ) && !Find<Button>( studio, "StudioInspectorPdfNext" ).IsEnabled );
        var buffer = AppendToDraft( studio, "book.xhtml", "<!-- preview draft -->" );
        var draft = buffer.Draft;
        var bytes = SampleBytes( "source.pdf" );
        var calls = 0;
        studio.PdfPages.Renderer = new PdfPageCache( studio.Options.Pdf, ( _, page ) =>
                {
                    Interlocked.Increment( ref calls );
                    return PdfPng( 80 + page );
                } );
        Pump( studio.LoadLivePdfAsync( bytes, "inspector.pdf" ) );
        var editor = studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ];
        editor.Select( 15, 5 );
        editor.CaretOffset = 20;
        var raster = preview.Source;
        Assert.True( raster is not null && status.Text!.Contains( "PDF page 1 of " + studio.PdfPages.Scan.PageCount ) && calls == 1 );
        var version = studio.Session.ChangeVersion;
        expander.IsExpanded = false;
        Assert.True( preview.Source is null );
        expander.IsExpanded = true;
        Assert.True( ReferenceEquals( raster, preview.Source ) && calls == 1 && studio.Session.ChangeVersion == version && editor.SelectionLength == 5 );
        Find<Button>( studio, "StudioInspectorPdfNext" ).RaiseEvent( new RoutedEventArgs( Button.ClickEvent ) );
        Pump( studio.WhenIdleAsync() );
        Assert.True( studio.Session.Project.PdfPage == 2 && studio.State is { PdfFocused: false, Mode: WorkMode.Edit, ActivePath: "book.xhtml" } && ReferenceEquals( editor, studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ] ) && buffer.Draft == draft );
        Execute( studio, "pdf-night-colors" );
        Assert.True( status.Text!.Contains( "Night colors" ) && AutomationProperties.GetName( preview )!.Contains( "display only" ) );
        Execute( studio, "three-way" );
        var full = studio.EditorHost.GetVisualDescendants().OfType<PdfReferenceImage>().Single();
        Assert.True( expander.IsExpanded && ReferenceEquals( full.Source, preview.Source ) );
        studio.DialogAnswers.PdfRegion = ScriptedDialogs.Unchanged;
        Execute( studio, "pdf-reference-region" );
        Assert.True( preview.Region is not null && preview.Region == full.Region && studio.Session.Project.PdfVerifications.Count == 0 );
        Execute( studio, "pdf-previous" );
        Assert.True( ReferenceEquals( preview.Source, full.Source ) && preview.Region is null );
        Execute( studio, "pdf-next" );
        Assert.True( preview.Region is not null && preview.Region == full.Region );
        expander.IsExpanded = false;
        studio.ActivateBookSource( BookSide.Revision, "book.xhtml" );
        Execute( studio, "view-split" );
        Assert.True( studio.State.Editor == EditorView.Split && !expander.IsExpanded && preview.Source is null && buffer.Draft == draft && studio.Session.Project.PdfContent.SequenceEqual( bytes ) );
        studio.CloseTestSession();
        Assert.True( preview.Source is null );
    }

    [ AvaloniaFact( DisplayName = "Inspector PDF preview hides stale pages offers retry and clears when opening a project without a scan" ) ]
    public void InspectorPdfPreviewHidesStalePagesOffersRetry()
    {
        var studio = OpenRevision( NavigationBook() );
        var expander = Find<Expander>( studio, "StudioInspectorPdf" );
        expander.IsExpanded = true;
        var preview = Find<PdfReferenceImage>( studio, "StudioInspectorPdfImage" );
        var status = Find<TextBlock>( studio, "StudioInspectorPdfStatus" );
        var release = new ManualResetEventSlim();
        var started = new ManualResetEventSlim();
        var block = true;
        studio.PdfPages.Renderer = new PdfPageCache( studio.Options.Pdf,
            ( _, page ) =>
                {
                    if ( page != 2 || !block )
                    {
                        return PdfPng( 70 + page );
                    }

                    started.Set();
                    if ( !release.Wait( TimeSpan.FromSeconds( 10 ) ) )
                    {
                        throw new TimeoutException( "Preview worker was not released" );
                    }
                    throw new IOException( "Preview render failure" );
                } );
        Pump( studio.LoadLivePdfAsync( SampleBytes( "source.pdf" ), "preview-errors.pdf" ) );
        Assert.True( preview.Source is not null );
        var pending = studio.ExecuteAsync( "pdf-next" );
        WaitForUi( () => started.IsSet );
        Assert.True( preview.Source is null && !preview.IsVisible && status.Text!.Contains( "Rendering PDF page 2" ) );
        release.Set();
        Pump( pending );
        Assert.True( preview.Source is null && status.Text!.Contains( "Preview render failure" ) && Find<Button>( studio, "StudioInspectorPdfRetry" ).IsVisible );
        block = false;
        Find<Button>( studio, "StudioInspectorPdfRetry" ).RaiseEvent( new RoutedEventArgs( Button.ClickEvent ) );
        Pump( studio.WhenIdleAsync() );
        Assert.True( preview.Source is not null && !Find<Button>( studio, "StudioInspectorPdfRetry" ).IsVisible && status.Text!.Contains( "PDF page 2" ) );
        var withoutPdf = new ReviewProject
        {
            After = NavigationBook()
        };
        var path = Path.Combine( TempDirectory, "inspector-without-pdf.bookproof" );
        Pump( withoutPdf.SaveAsync( path ) );
        Pump( studio.LoadProjectLiveAsync( path ) );
        Assert.True( preview.Source is null && !preview.IsVisible && status.Text!.Contains( "No PDF" ) && expander.IsExpanded && !Find<Button>( studio, "StudioInspectorPdfNext" ).IsEnabled );
    }

    // Introduced by fd684144 "Add independent display-only PDF night colors without altering scans" (no issue
    // cited): PDF night colors stay independent of the app and paper themes, keep drafts and reopen with the
    // project. Issue #503 (TD-56): the project round trip calls the shared ReopenProject, so renaming the temp
    // folder member to TempDirectory leaves no copied block.
    [ AvaloniaFact( DisplayName = "PDF night colors stay independent of app and EPUB paper themes retain drafts and reopen with the project" ) ]
    public void PdfNightColorsStayIndependentOfApp()
    {
        var ( studio, _, _ ) = StartupThreeWayRevision( "view-code" );
        var bytes = studio.Session.Project.PdfContent;
        var book = studio.Session.Project.After!;
        var baseline = Snapshot( book );
        var calls = 0;
        var png = PdfPng( 4 );
        studio.PdfPages.Renderer.Dispose();
        studio.PdfPages.Renderer = new( studio.Options.Pdf, ( _, _ ) =>
                {
                    Interlocked.Increment( ref calls );
                    return png;
                } );
        studio.PdfPages.Renderer.Bind( studio.Session.Project.PdfContent );
        Execute( studio, "pdf-retry" );
        var image = studio.EditorHost.GetVisualDescendants().OfType<PdfReferenceImage>().Single();
        var original = image.Source;
        Execute( studio, "theme-dark" );
        Assert.True( !studio.State.PdfView.NightColors && ReferenceEquals( original, image.Source ) );
        Execute( studio, "paper-theme" );
        image = studio.EditorHost.GetVisualDescendants().OfType<PdfReferenceImage>().Single();
        Assert.True( !studio.State.PdfView.NightColors && ReferenceEquals( original, image.Source ) );
        var source = studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ];
        var buffer = studio.Session.Open( BookSide.Revision, "book.xhtml" );
        source.Text += "<!-- retained during PDF appearance -->";
        var draft = buffer.Draft;
        source.TextArea.Focus();
        var page = studio.Session.Project.PdfPage;
        var cached = studio.PdfPages.Renderer.CachedBytes;
        var zoom = studio.State.PdfView.Zoom;
        var command = studio.ExecuteAsync( "pdf-night-colors" );
        Pump( command );
        Assert.True( studio.State.PdfView.NightColors && calls == 1 && studio.PdfPages.Renderer.CachedBytes == cached && studio.Session.Project.PdfPage == page && studio.State.PdfView.Zoom == zoom );
        Assert.True( ReferenceEquals( source, studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ] ) && source.IsKeyboardFocusWithin && buffer.Draft == draft && Preserved( book, baseline ) && studio.Session.Project.PdfContent.SequenceEqual( bytes ) );
        Assert.True( PdfPixel( ( Bitmap ) image.Source!, 1 ).Red <= 28 && AutomationProperties.GetName( image )!.Contains( "display only" ) && studio.Commands[ "pdf-night-colors" ].OfType<MenuItem>().Single().IsChecked );
        var item = studio.Commands[ "pdf-night-colors" ].OfType<MenuItem>().Single();
        item.RaiseEvent( new RoutedEventArgs( MenuItem.ClickEvent ) );
        Pump( studio.WhenIdleAsync() );
        Assert.False( studio.State.PdfView.NightColors, $"Menu did not disable night (enabled {item.IsEnabled}, effective {item.IsEffectivelyEnabled}): {studio.GlobalStatus.Text}" );
        Assert.True( PdfPixel( ( Bitmap ) image.Source!, 1 ) == SKColors.White,
            $"Menu left night pixel: {PdfPixel( ( Bitmap ) image.Source!, 1 )}; {studio.GlobalStatus.Text}" );
        Assert.True( calls == 1, $"Appearance requested {calls} native page renders" );
        Assert.True( buffer.Draft == draft, "Menu changed the source draft" );
        Execute( studio, "pdf-night-colors" );
        ReopenProject( studio, "pdf-night.bookproof" );
        Assert.True( studio.State.PdfView.NightColors && studio.Session.Project.PdfContent.SequenceEqual( bytes ) && studio.Session.Project.After!.GetDocumentSource( "book.xhtml" ) == draft && studio.Commands[ "pdf-night-colors" ].OfType<MenuItem>().Single().IsChecked );
        var regionDialogs = 0;
        studio.DialogAnswers.PdfRegion = region =>
                {
                    regionDialogs ++;
                    return Task.FromResult<PdfReferenceRegion?>( region );
                };
        studio.Commands[ "pdf-reference-region" ].OfType<MenuItem>().Single().RaiseEvent( new RoutedEventArgs( MenuItem.ClickEvent ) );
        Dispatcher.UIThread.RunJobs();
        Assert.True( regionDialogs == 1 && studio.Session.Project.PdfRegions.Count == 1 && studio.State.PdfView.NightColors );
        image = studio.EditorHost.GetVisualDescendants().OfType<PdfReferenceImage>().Single();
        Assert.True( AutomationProperties.GetHelpText( image )!.Contains( "Night colors" ) && AutomationProperties.GetHelpText( image )!.Contains( "Manual reference rectangle" ) );
        Pump( studio.LoadLivePdfAsync( [ .. bytes ], "replacement-scan.pdf" ) );
        Assert.True( !studio.State.PdfView.NightColors && studio.Session.Project.PdfContent.SequenceEqual( bytes ) );
    }

    // The themed brand mark of 437b68eb. #503 (TD-56: no local function hides a suite member): the contrast checks call
    // the suite's WCAG 2 helper instead of the identical local copy that hid it, so the 4.5 and 3 thresholds are unchanged.
    [ AvaloniaFact( DisplayName = "Brand logo uses an independent vector asset with live themed contrast at compact sizes" ) ]
    public void BrandLogoUsesIndependentVectorAsset()
    {
        var studio = OpenStudio( "edit" );
        var logo = Find<Border>( studio, "StudioBrandMark" );
        var mark = logo.GetVisualDescendants().OfType<Avalonia.Controls.Shapes.Path>().Single();
        var geometry = mark.Data;
        var light = default( Color );
        var dark = default( Color );
        foreach ( var theme in new[] { "light", "dark", "light" } )
        {
            Pump( studio.ExecuteAsync( "theme-" + theme ) );
            Dispatcher.UIThread.RunJobs();
            studio.UpdateLayout();
            var ink = ( ISolidColorBrush ) mark.Fill!;
            var background = ( ISolidColorBrush ) logo.Background!;
            var canvas = ( ISolidColorBrush ) studio.Background!;
            Assert.True( ink.Opacity == 1 && background.Opacity == 1 && ink.Color.A == 255 && background.Color.A == 255 && Contrast( ink.Color, background.Color ) >= 4.5 && Contrast( background.Color, canvas.Color ) >= 3,
                $"Brand contrast failed in {theme}" );
            Assert.True( ReferenceEquals( geometry, mark.Data ) && !mark.Classes.Contains( "studio-icon" ) && mark.Stroke is null && AutomationProperties.GetAccessibilityView( logo ) == AccessibilityView.Raw && !logo.GetVisualDescendants().OfType<TextBlock>().Any() );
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
                Assert.True( logo.Bounds.Width == size && logo.Bounds.Height == size && mark.Bounds is { Width: > 0, Height: > 0 } );
            }
            SaveCapture( studio, "brand-" + theme + ".png" );
        }
        Assert.True( light != dark );
    }

    [ AvaloniaFact( DisplayName = "Appearance persists and native System restores OS tracking" ) ]
    public void AppearancePersistsAndNativeSystemRestoresOSTracking()
    {
        var studio = OpenStudio();
        foreach ( var ( command, preference ) in StudioThemes.Choices )
        {
            Execute( studio, command );
            StudioAppearance.Show( AppearancePreference.Light );
            studio.Appearance.Load();
            Assert.True( StudioAppearance.Current == preference, $"Lost the saved appearance {preference}" );
            Assert.False( studio.Session.Dirty, "Application appearance marked the book as edited" );
        }
        Execute( studio, "theme-dark" );
        Assert.True( studio.ActualThemeVariant == ThemeVariant.Dark );
        StudioAppearance.Show( AppearancePreference.Light );
        studio.Appearance.Load();
        Assert.True( StudioAppearance.Current == AppearancePreference.Dark && studio.Appearance.SettingsPath == Path.Combine( TempDirectory, "appearance.json" ) );
        Execute( studio, "theme-system" );
        Assert.True( Application.Current!.RequestedThemeVariant == ThemeVariant.Default );
        studio.CloseTestSession();
        StudioAppearance.Show( AppearancePreference.Light );
    }

    private static SKColor PdfPixel( Bitmap bitmap, int x )
    {
        using var stream = new MemoryStream();
        bitmap.Save( stream, PngBitmapEncoderOptions.Default );
        using var decoded = SKBitmap.Decode( stream.ToArray() );
        return decoded.GetPixel( x, 0 );
    }
}
