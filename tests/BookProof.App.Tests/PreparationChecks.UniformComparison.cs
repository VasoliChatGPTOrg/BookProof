using System.Text;
using Avalonia.Controls.Primitives;
using Avalonia.Media;
using Avalonia.Media.Imaging;

namespace Vipl.BookProof.App.Tests;

public sealed partial class PreparationChecks
{
    private const string UniformToggle = "uniform-typography";

    [ AvaloniaFact( DisplayName = "Three-way uniform typography leaves the PDF zoom independent" ) ]
    public void ThreeWayUniformTypographyLeavesPdfZoomIndependent()
    {
        var studio = StartupDemo();
        Execute( studio, "three-way" );
        studio.PdfPages.ActivatePdfSource();
        studio.ZoomSlider.Value = 130;
        Settle( studio );
        var zoom = studio.State.PdfView.Zoom;
        Execute( studio, UniformToggle );
        Assert.True( studio is { State: { ThreeWay: true, PdfFocused: true }, PdfPages.Scan.PageCount: > 0 } );
        Assert.True( studio.State.PdfView.Zoom == zoom && zoom == 1.3 && studio.State.UniformComparison.Zoom == DocumentViewState.DefaultZoom );
    }

    [ AvaloniaFact( DisplayName = "Uniform Compare realigns unique Design blocks after insertions, deletions, splits and resource boundaries" ) ]
    public void CheckUniformBlockAlignment()
    {
        const string opening = "<h2 id='start'>Reading anchors</h2>";
        const string repeated = "<p class='refrain'>A repeated refrain.</p>";
        const string moved = "<p id='moved'>This complete passage crosses a resource boundary.</p>";
        const string end = "<p id='end'>An independent match after both refrains.</p>";
        const string next = "<p id='next'>The reliable passage after the paragraph split.</p>";
        const string originalOnly = "<p id='removed'>This paragraph is deleted from the revision.</p>";
        const string revisedOnly = "<p id='inserted'>A longer independent addition. Additional prose occupies several lines before any reliable correspondence.</p>";
        const string firstHalf = "The first fragment stays here.";
        const string secondHalf = "The next fragment becomes a different paragraph.";
        var original = Completed( Book.LoadBytesAsync( "anchors.html", Encoding.UTF8.GetBytes( Xhtml( opening + originalOnly +
            repeated + "<p id='whole'>" + firstHalf + " " + secondHalf + "</p>" + next + moved + repeated + end ) ) ) );
        var revision = NavigationBook();
        Pump( revision.ReplaceDocumentSourceAsync( "book.xhtml", Xhtml( opening + revisedOnly + repeated +
            "<p id='first-half'>" + firstHalf + "</p><p id='second-half'>" + secondHalf + "</p>" + next ) ) );
        Pump( revision.ReplaceDocumentSourceAsync( "second.xhtml", Xhtml( "<span role='doc-pagebreak' aria-label='2'></span>" + moved + repeated + end ) ) );
        var originalBytes = Snapshot( original );
        var revisionBytes = Snapshot( revision );
        var studio = OpenComparison( original, revision );
        studio.State.SyncMode = SynchronizationMode.Manual;
        Execute( studio, "continuous", "view-design" );
        var dirty = studio.Session.Dirty;
        var undo = studio.Session.CanUndo;
        var tab = SelectRibbonPage( studio, StudioRibbonTab.Compare );
        OpenRibbonGroup( tab, CompareWorkspaceText.UniformTypographyGroup );
        ClickCommandButton( studio, UniformToggle );
        Settle( studio );
        WaitForUi( Aligned );
        foreach ( var ( side, id ) in new[]
        {
            ( BookSide.Original, "removed" ), ( BookSide.Original, "whole" ), ( BookSide.Revision, "first-half" ), ( BookSide.Revision, "inserted" )
        } )
        {
            Assert.False( Flow( side ).IsComparisonAnchor( Block( side, id ) ), $"Unpaired content became an anchor in {side}: {id}." );
        }
        foreach ( var side in new[] { BookSide.Original, BookSide.Revision } )
        {
            var flow = Flow( side );
            var refrains = flow.Children.Where( child => !flow.IsComparisonAnchor( child ) && EditableDesignParagraph.DisplayOf( child )?.Inlines?.Text == "A repeated refrain." );
            Assert.True( refrains.Count() == 2, $"The repeated refrains became anchors in {side}." );
        }
        var counterpart = ( DocumentLocation ) Block( BookSide.Revision, "moved" ).Tag!;
        Assert.True( counterpart.Path == "second.xhtml" && ( ( DocumentLocation ) Block( BookSide.Original, "moved" ).Tag! ).Path != counterpart.Path );
        ResizeStudio( studio, 1040 );
        WaitForUi( Aligned );
        Execute( studio, "pages" );
        WaitForUi( Aligned );
        Assert.True( Flow( BookSide.Revision ).PageCount == 2 && studio.State.EffectiveSyncMode == SynchronizationMode.Manual );
        Assert.True( Preserved( original, originalBytes ) && Preserved( revision, revisionBytes ) && studio.Session.Dirty == dirty && studio.Session.CanUndo == undo );
        var buffer = studio.Session.Open( BookSide.Revision, counterpart.Path );
        var draft = buffer.Draft.Replace( "complete passage", "edited passage", StringComparison.Ordinal );
        studio.Session.UpdateDraft( buffer, draft );
        WaitForUi( () => !Flow( BookSide.Revision ).IsComparisonAnchor( Block( BookSide.Revision, "moved" ) ) );
        Execute( studio, UniformToggle );
        Assert.True( Flow( BookSide.Revision ).ComparisonAlignment is null && buffer.Draft == draft );
        studio.CloseTestSession();
        return;

        static string Xhtml( string body ) => "<html xmlns='http://www.w3.org/1999/xhtml'><head><title>Alignment</title></head><body>" + body + "</body></html>";

        DocumentFlowPanel Flow( BookSide side ) => studio.Views[ side ].DesignFlow!;

        Control Block( BookSide side, string id ) => Flow( side ).Children.Single( child => child.Tag is DocumentLocation location && location.ElementId == id );

        bool Aligned()
        {
            studio.UpdateLayout();
            var left = Flow( BookSide.Original );
            var right = Flow( BookSide.Revision );
            return new[] { "start", "next", "moved", "end" }.All( id =>
            {
                var a = Block( BookSide.Original, id );
                var b = Block( BookSide.Revision, id );
                return left.IsComparisonAnchor( a ) && right.IsComparisonAnchor( b ) &&
                    Math.Abs( a.TranslatePoint( default, left )!.Value.Y - b.TranslatePoint( default, right )!.Value.Y ) < 1.1;
            } );
        }
    }

    [ AvaloniaFact( DisplayName = "Compare uniform typography matches native text layout and preserves book and view state" ) ]
    public void CheckUniformComparisonLayout()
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
        var group = OpenRibbonGroup( ribbon, CompareWorkspaceText.UniformTypographyGroup );
        var toggle = group.GetVisualDescendants().OfType<ToggleButton>().Single( item => Equals( item.Tag, UniformToggle ) );
        var dirty = studio.Session.Dirty;
        var undo = studio.Session.CanUndo;
        var reviewed = studio.Session.Project.Reviewed.ToArray();
        var originalBuffer = studio.Session.Open( BookSide.Original, path );
        var revisionBuffer = studio.Session.Open( BookSide.Revision, path );
        Assert.True( originalBuffer.ReadOnly && !revisionBuffer.ReadOnly );
        Assert.True( Block( BookSide.Original, "reading" ).FontSize != Block( BookSide.Revision, "reading" ).FontSize );
        Assert.False( studio.SearchCommandsFor( ReviewText.UniformTypography ).Single( match => match.Id == UniformToggle ).Checked );
        Capture( "off" );

        ClickCommandButton( studio, UniformToggle );
        Settle( studio );
        Assert.True( toggle.IsChecked == true && studio.State.UniformComparison.Enabled );
        Assert.True( studio.SearchCommandsFor( ReviewText.UniformTypography ).Single( match => match.Id == UniformToggle ).Checked );
        WaitForUi( MatchingLayout );
        Capture( "on" );

        var edit = studio.ExecuteAsync( "uniform-typography-settings" );
        WaitForUi( () => studio.OwnedWindows.Any( window => window.Content is UniformComparisonDialog ) );
        var dialog = studio.OwnedWindows.Single( window => window.Content is UniformComparisonDialog );
        Find<NumericUpDown>( dialog, "UniformComparisonSize" ).Value = 17;
        Find<NumericUpDown>( dialog, "UniformComparisonWidth" ).Value = 280;
        Find<Button>( dialog, "UniformComparisonApply" ).RaiseEvent( new RoutedEventArgs( Button.ClickEvent ) );
        Pump( edit );
        studio.ZoomSlider.Value = 125;
        Settle( studio );
        ResizeStudio( studio, 1040 );
        WaitForUi( MatchingLayout );
        Assert.True( Math.Abs( Block( BookSide.Revision, "heading" ).FontSize - 17 * 96d / 72 * 1.25 ) < .01 );
        Assert.True( studio.State.ViewFor( BookSide.Original, path ).Zoom == 1.15 && studio.State.ViewFor( BookSide.Revision, path ).Zoom == 1.3 );
        Assert.True( original.GetDocumentSource( path ) == first && revision.GetDocumentSource( path ) == second );
        Assert.True( originalBuffer.Draft == first && revisionBuffer.Draft == second && studio.Session.Dirty == dirty && studio.Session.CanUndo == undo );
        Assert.True( studio.Session.Project.Reviewed.SequenceEqual( reviewed ) );
        Assert.Equal( SynchronizationMode.Manual, studio.State.EffectiveSyncMode );

        var projectPath = Path.Combine( TempDirectory, "uniform-comparison.bookproof" );
        Pump( studio.Session.Project.SaveAsync( projectPath ) );
        ClickCommandButton( studio, UniformToggle );
        Settle( studio );
        Assert.True( toggle.IsChecked == false && Block( BookSide.Original, "reading" ).FontSize != Block( BookSide.Revision, "reading" ).FontSize );
        var restored = OpenStudio();
        Pump( restored.LoadProjectLiveAsync( projectPath ) );
        Assert.True( restored.State.UniformComparison is { Enabled: true, PointSize: 17, ColumnWidth: 280 } );
        Assert.True( restored.State.UniformComparison.Zoom == 1.25 && restored.Session.Project.After!.GetDocumentSource( path ) == second );
        var reading = DesignParagraphWithId( restored, "reading" );
        reading.OpenEditor( 1, 1 );
        var editor = ( DesignParagraphTextBox ) reading.Editor;
        Assert.True( editor is { IsKeyboardFocusWithin: true, CaretIndex: 1 } && editor.InlineStyles.All( span => span.Weight is null && span.Slant is null ) );
        restored.KeyTextInput( "x" );
        var edited = restored.Session.Open( BookSide.Revision, path );
        WaitForUi( () => edited.Draft.Contains( "Čxitanje", StringComparison.Ordinal ) );
        Assert.True( edited.Draft.Contains( "font-size:90%", StringComparison.Ordinal ) && restored.Session.Open( BookSide.Original, path ).Draft == first );
        studio.CloseTestSession();
        restored.CloseTestSession();
        return;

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
