using Vipl.BookProof.App.Files;

namespace Vipl.BookProof.App.Tests;

internal sealed partial class GuiSuite
{
    private void RibbonMigration()
    {
        CaptureRibbonSurfaces();
        Test( "Ribbon groups stay inside the fixed band from 480 to 1440 DIP",
            () =>
        {
            var studio = OpenRevision( Sample( "revision.epub" ) );
            var tab = SelectRibbonPage( studio, StudioRibbonTab.Home );
            var strip = ( Vipl.BookProof.App.Shell.Ribbon.RibbonStrip ) tab.Content!;
            foreach ( var width in new[]
            {
                1440, 1280, 1024, 800, 480
            } )
            {
                ResizeStudio( studio, width );
                Check( Math.Abs( studio.Ribbon.Bounds.Height - 108 ) < 1, $"Header and ribbon height at {width}: {studio.Ribbon.Bounds.Height}" );
                Check( strip.Children.All( group => group.Bounds.X >= 0 && group.Bounds.Right <= strip.Bounds.Width + 1 ), $"A ribbon group exceeds {width} DIP" );
                var clipboard = OpenRibbonGroup( tab, UiText.Clipboard );
                Check( clipboard.GetVisualDescendants().OfType<SplitButton>().Any( button => Equals( button.Tag, "paste" ) ) );
            }
            studio.CloseTestSession();
        } );

        Test( "Real source selections expose only the matching contextual tabs",
            () =>
        {
            const string path = "book.xhtml";
            const string source = "<html xmlns='http://www.w3.org/1999/xhtml'><head><title>Contexts</title></head><body>"
                + "<table><tr><td>Cell</td></tr></table><p><img alt='Picture' src='image.png'/><a href='#note'>Local link</a></p>"
                + "<aside id='note' role='doc-footnote'><p>Note content</p></aside><p>Plain paragraph</p></body></html>";
            var studio = OpenRevisionSource( source );
            var code = PlaceCodeCaret( studio, BookSide.Revision, path, "Cell", 1 );
            var openedSource = code.Text;
            bool Has( StudioRibbonTab kind ) => studio.Ribbon.Items.OfType<TabItem>().Any( tab => Equals( tab.Tag, kind ) );
            Check( Has( StudioRibbonTab.Source ) && Has( StudioRibbonTab.Table ) );
            foreach ( var ( marker, expected ) in new[]
            {
                ( "Picture", StudioRibbonTab.Image ), ( "Local link", StudioRibbonTab.Link ), ( "Note content", StudioRibbonTab.Footnote )
            } )
            {
                code.CaretOffset = code.Text.IndexOf( marker, StringComparison.Ordinal ) + 1;
                Dispatcher.UIThread.RunJobs();
                Check( Has( expected ) && !Has( StudioRibbonTab.Table ), marker );
            }
            code.CaretOffset = code.Text.IndexOf( "Plain paragraph", StringComparison.Ordinal ) + 1;
            Dispatcher.UIThread.RunJobs();
            Check( Has( StudioRibbonTab.Source ) && !Has( StudioRibbonTab.Footnote ) );
            Check( code.Text == openedSource );
            studio.CloseTestSession();
        } );

        Test( "Reading settings survive reopening independently of the document presentation",
            () =>
        {
            var path = Path.Combine( TempDirectory, "reading.json" );
            var settings = new ReadingPreferenceStore( path );
            var preferences = new ReadingPreferences( ReadingScheme.Sepia, ReadingFont.Serif, 1.5, 1.8, 760, 42 );
            settings.Choose( preferences );
            Check( new ReadingPreferenceStore( path ).Current == preferences );
            var original = new DocumentPresentation
            {
                Width = 980,
                Font = ReadingFont.Book
            };
            var display = preferences.ApplyTo( original );
            Check( display.Width == 760 && display.Font == ReadingFont.Serif && display.Left == 42 );
            Check( original.Width == 980 && original.Font == ReadingFont.Book );
            settings.Choose( new() );
            Check( settings.Current == new ReadingPreferences() );
        } );

        Test( "Recent projects and source roles survive reopening and repeated opens move the actual path to the front",
            () =>
        {
            var settings = Path.Combine( TempDirectory, "recent-files.json" );
            var first = new RecentWorkspaceFiles( settings );
            var projectPath = Path.Combine( TempDirectory, "project.bp" );
            var sourcePath = Path.Combine( TempDirectory, "Original", "book.epub" );
            var revisionPath = Path.Combine( TempDirectory, "Revision", "book.epub" );
            first.Remember( RecentFileKind.Project, projectPath );
            first.Remember( RecentFileKind.Revision, revisionPath );
            first.Remember( RecentFileKind.Original, sourcePath );
            first.Remember( RecentFileKind.Revision, revisionPath );

            var reopened = new RecentWorkspaceFiles( settings ).Read();
            Check( reopened.Length == 3 );
            Check( reopened[ 0 ] == new RecentWorkspaceFile( RecentFileKind.Revision, revisionPath ) );
            Check( reopened.Contains( new RecentWorkspaceFile( RecentFileKind.Original, sourcePath ) ) );
            Check( reopened.Contains( new RecentWorkspaceFile( RecentFileKind.Project, projectPath ) ) );
        } );
    }
}
