namespace Vipl.BookProof.App.Tests;

public sealed partial class ShellChecks
{
    // #762. Maximization only hides panels temporarily. It must not survive applying a different layout.
    [ Trait( "Category", "WindowsAcceptance" ) ]
    [ AvaloniaFact( DisplayName = "Reset leaves maximization and restores the active workspace's arrangement and panels without changing books" ) ]
    public void ResetMaximizedLayout()
    {
        var ( studio, booksPreserved ) = OpenTwoNavigationBooks();
        ResizeStudio( studio, 1440 );
        Execute( studio, "workspace-edit", "layout-source", "maximize-editor" );
        Assert.True( studio.EditorMaximized );
        Assert.Equal( EditingArrangement.SourceEditing, studio.State.EditingArrangement );
        SaveCapture( studio, "win19-762-maximized-source.png" );

        Execute( studio, "layout-reset" );
        Assert.False( studio.EditorMaximized );
        Assert.Equal( EditingArrangement.Editing, studio.State.EditingArrangement );
        Assert.False( studio.State.InspectorHidden );
        Assert.True( studio.Body.ColumnDefinitions[ 4 ].Width.Value > 0 );
        SaveCapture( studio, "win19-762-restored-edit-panels.png" );

        Execute( studio, "workspace-reading", "layout-reset" );
        Assert.Equal( WorkspaceKind.Reading, studio.State.ActiveWorkspace );
        Assert.Equal( EditingArrangement.Reading, studio.State.EditingArrangement );
        SaveCapture( studio, "win19-762-restored-reading.png" );
        Assert.True( booksPreserved() );
        studio.CloseTestSession();
    }
}
