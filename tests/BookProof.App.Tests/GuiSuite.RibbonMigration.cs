using BookProof.App.Files;

internal sealed partial class GuiSuite
{
    private void RibbonMigration()
    {
        CaptureRibbonSurfaces();
        Test( "An eligible missing ribbon action identifies its issue and leaves the revision and undo state intact",
            () =>
        {
            var studio = OpenStudio();
            var cover = RibbonGaps.Create().Single( gap => gap.Id == "book-cover" );
            Check( studio.SearchCommandsFor( cover.Id ).Single( match => match.Id == cover.Id ).DisabledReason is not null );
            var book = Sample( "revision.epub" );
            Pump( studio.LoadBookAsync( BookSide.Revision, book ) );
            var buffer = studio.Session.Open( BookSide.Revision, "book.xhtml" );
            var original = Snapshot( book );
            var draft = buffer.Draft;
            var undo = buffer.CanUndo;
            var action = studio.ExecuteAsync( cover.Id );
            WaitForUi( () => studio.OwnedWindows.OfType<RibbonNoticeDialog>().Any() || action.IsCompleted );
            var notice = studio.OwnedWindows.OfType<RibbonNoticeDialog>().Single();
            Check( notice.Title == UiText.FeatureNotImplemented );
            var expected = UiText.Format( UiText.FeatureNotImplementedDetail, cover.Title, cover.Issue );
            Check( notice.GetVisualDescendants().OfType<TextBlock>().Any( text => text.Text == expected ) );
            KeyStroke( notice, Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null );
            Pump( action );
            Check( Preserved( book, original ) );
            Check( buffer.Draft == draft && buffer.CanUndo == undo );
            studio.CloseTestSession();
        } );

        Test( "Reading settings survive reopening independently of the document presentation",
            () =>
        {
            var path = Path.Combine( temp, "reading.json" );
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
            var settings = Path.Combine( temp, "recent-files.json" );
            var first = new RecentWorkspaceFiles( settings );
            var projectPath = Path.Combine( temp, "project.bp" );
            var sourcePath = Path.Combine( temp, "Original", "book.epub" );
            var revisionPath = Path.Combine( temp, "Revision", "book.epub" );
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
