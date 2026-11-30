using Avalonia.Controls.Primitives;
using Avalonia.Media;
using Avalonia.Media.Imaging;

internal sealed partial class GuiSuite
{
    private const string UniformToggle = "uniform-typography";

    private void UniformComparisonViews()
    {
        Test( "Compare uniform typography matches native text layout and preserves book and view state", CheckUniformComparisonLayout );
        Test( "Three-way uniform typography leaves the PDF zoom independent",
            () =>
        {
            var studio = StartupDemo();
            Execute( studio, "three-way" );
            studio.ActivatePdfSource();
            studio.ZoomSlider.Value = 130;
            Settle( studio );
            var zoom = studio.State.PdfView.Zoom;
            Execute( studio, UniformToggle );
            Check( studio.State.ThreeWay && studio.State.PdfFocused && studio.LivePdfCount > 0 );
            Check( studio.State.PdfView.Zoom == zoom && zoom == 1.3 && studio.State.UniformComparison.Zoom == DocumentViewState.DefaultZoom );
            studio.CloseTestSession();
        } );
    }

    private void CheckUniformComparisonLayout()
    {
        const string path = "book.xhtml";
        const string prefix = "<html xmlns='http://www.w3.org/1999/xhtml'><body>";
        const string suffix = "</body></html>";
        const string words = "Čitanje sa knjigom i slovima. Српска ћирилица и грчки Ελληνικά.";
        var paragraph = string.Join( " ", Enumerable.Repeat( words, 4 ) );
        const string matchingStructure = "<ul><li id='item'>Списак</li></ul><figure><figcaption id='caption'>Opis</figcaption></figure>" +
            "<aside role='doc-footnote'><p id='note'>Σημείωση</p></aside>";
        var first = prefix + "<h2 id='heading' style='font-size:34px; font-family:monospace'>Naslov</h2>" +
            "<p id='reading' style='font-size:24px; margin-left:3em; line-height:2'><strong>" + paragraph + "</strong></p>" +
            matchingStructure + "<p>Only in the original.</p>" + suffix;
        var second = prefix + "<h2 id='heading' style='font-size:18px; font-family:serif'>Naslov</h2>" +
            "<p id='reading' style='font-size:14px; text-indent:2em; line-height:1.1'><em><span style='font-size:90%'>" +
            paragraph + "</span></em></p>" + matchingStructure + "<p>Different in the revision.</p>" + suffix;
        var original = Sample( "revision.epub" );
        var revision = Sample( "revision.epub" );
        Pump( original.ReplaceDocumentSourceAsync( path, first ) );
        Pump( revision.ReplaceDocumentSourceAsync( path, second ) );
        var studio = OpenBooks( original, revision );
        studio.State.TwoWayPaneWeights = [ 2, 3 ];
        studio.State.SyncMode = SynchronizationMode.Manual;
        studio.State.ViewFor( BookSide.Original, path ).Zoom = 1.15;
        studio.State.ViewFor( BookSide.Revision, path ).Zoom = 1.3;
        Execute( studio, "two-way" );
        ResizeStudio( studio, 1640 );
        var ribbon = SelectRibbonPage( studio, StudioRibbonTab.Compare );
        var group = OpenRibbonGroup( ribbon, UiText.UniformTypographyGroup );
        var toggle = group.GetVisualDescendants().OfType<ToggleButton>().Single( item => Equals( item.Tag, UniformToggle ) );
        var dirty = studio.Session.Dirty;
        var undo = studio.Session.CanUndo;
        var reviewed = studio.Session.Project.Reviewed.ToArray();
        var originalBuffer = studio.Session.Open( BookSide.Original, path );
        var revisionBuffer = studio.Session.Open( BookSide.Revision, path );
        Check( originalBuffer.ReadOnly && !revisionBuffer.ReadOnly );
        Check( Block( BookSide.Original, "reading" ).FontSize != Block( BookSide.Revision, "reading" ).FontSize );
        Check( studio.SearchCommandsFor( UiText.UniformTypography ).Single( match => match.Id == UniformToggle ).Checked == false );
        Capture( "off" );

        ClickCommandButton( studio, UniformToggle );
        Settle( studio );
        Check( toggle.IsChecked == true && studio.State.UniformComparison.Enabled );
        Check( studio.SearchCommandsFor( UiText.UniformTypography ).Single( match => match.Id == UniformToggle ).Checked == true );
        WaitForUi( MatchingLayout );
        Capture( "on" );

        var edit = studio.ExecuteAsync( "uniform-typography-settings" );
        WaitForUi( () => studio.OwnedWindows.OfType<UniformComparisonDialog>().Any() );
        var dialog = studio.OwnedWindows.OfType<UniformComparisonDialog>().Single();
        Find<NumericUpDown>( dialog, "UniformComparisonSize" ).Value = 17;
        Find<NumericUpDown>( dialog, "UniformComparisonWidth" ).Value = 280;
        Find<Button>( dialog, "UniformComparisonApply" ).RaiseEvent( new RoutedEventArgs( Button.ClickEvent ) );
        Pump( edit );
        studio.ZoomSlider.Value = 125;
        Settle( studio );
        ResizeStudio( studio, 1040 );
        WaitForUi( MatchingLayout );
        Check( Math.Abs( Block( BookSide.Revision, "heading" ).FontSize - 17 * 96d / 72 * 1.25 ) < .01 );
        Check( studio.State.ViewFor( BookSide.Original, path ).Zoom == 1.15 && studio.State.ViewFor( BookSide.Revision, path ).Zoom == 1.3 );
        Check( original.GetDocumentSource( path ) == first && revision.GetDocumentSource( path ) == second );
        Check( originalBuffer.Draft == first && revisionBuffer.Draft == second && studio.Session.Dirty == dirty && studio.Session.CanUndo == undo );
        Check( studio.Session.Project.Reviewed.SequenceEqual( reviewed ) );
        Check( studio.State.EffectiveSyncMode == SynchronizationMode.Manual );

        var projectPath = Path.Combine( temp, "uniform-comparison.bookproof" );
        Pump( studio.Session.Project.SaveAsync( projectPath ) );
        ClickCommandButton( studio, UniformToggle );
        Settle( studio );
        Check( toggle.IsChecked == false && Block( BookSide.Original, "reading" ).FontSize != Block( BookSide.Revision, "reading" ).FontSize );
        var restored = OpenStudio();
        Pump( restored.LoadProjectLiveAsync( projectPath ) );
        Check( restored.State.UniformComparison.Enabled && restored.State.UniformComparison.PointSize == 17 && restored.State.UniformComparison.ColumnWidth == 280 );
        Check( restored.State.UniformComparison.Zoom == 1.25 && restored.Session.Project.After!.GetDocumentSource( path ) == second );
        var reading = DesignParagraphWithId( restored, "reading" );
        reading.OpenEditor( 1, 1 );
        var editor = ( DesignParagraphTextBox ) reading.Editor;
        Check( editor.IsKeyboardFocusWithin && editor.CaretIndex == 1 && editor.InlineStyles.All( span => span.Weight is null && span.Slant is null ) );
        restored.KeyTextInput( "x" );
        var edited = restored.Session.Open( BookSide.Revision, path );
        WaitForUi( () => edited.Draft.Contains( "Čxitanje", StringComparison.Ordinal ) );
        Check( edited.Draft.Contains( "font-size:90%", StringComparison.Ordinal ) && restored.Session.Open( BookSide.Original, path ).Draft == first );
        studio.CloseTestSession();
        restored.CloseTestSession();

        SelectableTextBlock Block( BookSide side, string id ) => studio.Views[ side ].DesignScroll!.GetVisualDescendants().OfType<SelectableTextBlock>()
            .Single( block => block.Tag is DocumentLocation location && location.ElementId == id );

        bool MatchingLayout()
        {
            studio.UpdateLayout();
            var left = Block( BookSide.Original, "reading" );
            var right = Block( BookSide.Revision, "reading" );
            var lines = left.TextLayout.TextLines;
            var other = right.TextLayout.TextLines;
            return lines.Count > 1 && lines.Count == other.Count && Math.Abs( left.Bounds.Width - right.Bounds.Width ) < 1 &&
                lines.Zip( other ).All( pair => pair.First.Length == pair.Second.Length && Math.Abs( pair.First.Height - pair.Second.Height ) < .1 ) &&
                new[]
                {
                    "heading", "reading", "item", "caption", "note"
                }.All( id =>
                {
                    var a = Block( BookSide.Original, id );
                    var b = Block( BookSide.Revision, id );
                    return a.FontSize == b.FontSize && a.FontSize == left.FontSize && a.FontFamily == b.FontFamily &&
                        a.LineHeight == b.LineHeight && a.FontWeight == FontWeight.Normal;
                } );
        }

        void Capture( string mode )
        {
            if ( Environment.GetEnvironmentVariable( "BOOKPROOF_COMPARE_CAPTURE_DIR" ) is not { Length: > 0 } folder )
                return;
            Directory.CreateDirectory( folder );
            using var frame = studio.CaptureRenderedFrame() ?? throw new InvalidOperationException( "Compare did not produce a rendered frame." );
            frame.Save( Path.Combine( folder, "compare-uniform-typography-" + mode + ".png" ), PngBitmapEncoderOptions.Default );
        }
    }
}
