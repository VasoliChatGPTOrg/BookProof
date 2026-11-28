using BookProof.App.Files;

internal sealed partial class GuiSuite
{
    private void RibbonMigration()
    {
        Test( "Recent projects and source roles survive reopening and repeated opens move the actual path to the front", () =>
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
