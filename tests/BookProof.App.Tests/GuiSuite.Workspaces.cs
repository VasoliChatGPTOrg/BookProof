using Avalonia.LogicalTree;
using Avalonia.Controls.Primitives;

namespace Vipl.BookProof.App.Tests;

internal sealed partial class GuiSuite
{
    private void WorkspaceSwitching()
    {
        Test( "Workspaces keep their own ribbon tab and arrangement over one session and never touch a draft",
            () =>
        {
            const string path = "book.xhtml";
            var studio = OpenRevisionSource( "<html xmlns='http://www.w3.org/1999/xhtml'><head><title>Workspaces</title></head><body><p>Plain paragraph</p></body></html>" );
            ResizeStudio( studio, 1440 );
            var revision = Snapshot( studio.Session.Project.After! );
            var code = PlaceCodeCaret( studio, BookSide.Revision, path, "Plain", 2 );
            code.Document.Insert( code.CaretOffset, "DRAFT" );
            Dispatcher.UIThread.RunJobs();
            var buffer = studio.Session.Buffers.Single( candidate => candidate.Modified );
            var draft = buffer.Draft;
            TabItem Tab( StudioRibbonTab kind ) => studio.Ribbon.Items.OfType<TabItem>().Single( tab => Equals( tab.Tag, kind ) );
            bool Kept() => buffer.Draft == draft && buffer.Modified && buffer.CanUndo && Preserved( studio.Session.Project.After!, revision );
            Check( studio.State.ActiveWorkspace == WorkspaceKind.Edit && Tab( StudioRibbonTab.Home ).IsVisible && !Tab( StudioRibbonTab.Compare ).IsVisible,
                "A project with one book did not start in the Edit workspace" );

            Execute( studio, "workspace-review" );
            Check( studio.State is { ActiveWorkspace: WorkspaceKind.Review, Mode: WorkMode.Edit, EditingArrangement: EditingArrangement.Proofreading }
                && Equals( ( studio.Ribbon.SelectedItem as TabItem )?.Tag, StudioRibbonTab.Proofing ),
                "Review did not open with its own arrangement and ribbon: " + studio.GlobalStatus.Text );
            Check( studio.GlobalStatus.Text == UiText.Format( UiText.WorkspaceOpened, UiText.WorkspaceReviewTitle ), "Review did not announce itself: " + studio.GlobalStatus.Text );
            Check( Tab( StudioRibbonTab.View ).IsVisible && !Tab( StudioRibbonTab.Home ).IsVisible && !Tab( StudioRibbonTab.Design ).IsVisible && !Tab( StudioRibbonTab.Compare ).IsVisible,
                "Review shows ribbons that are not its own" );
            Check( Kept(), "Opening Review changed the draft or the book" );

            // Home is one of Review's optional ribbons: it opens on request and Review remembers it.
            studio.Ribbon.SelectedItem = Tab( StudioRibbonTab.Home );
            Dispatcher.UIThread.RunJobs();
            Check( Tab( StudioRibbonTab.Home ).IsVisible, "An optional ribbon did not open on request" );
            Execute( studio, "workspace-styles" );
            Check( studio.State is { ActiveWorkspace: WorkspaceKind.Styles, EditingArrangement: EditingArrangement.Editing }
                && Equals( ( studio.Ribbon.SelectedItem as TabItem )?.Tag, StudioRibbonTab.Styles ) && !Tab( StudioRibbonTab.Proofing ).IsVisible,
                "Styles did not open with its own ribbon" );
            Execute( studio, "workspace-review" );
            Check( studio.State.EditingArrangement == EditingArrangement.Proofreading && Equals( ( studio.Ribbon.SelectedItem as TabItem )?.Tag, StudioRibbonTab.Home ),
                "Review did not get its own ribbon tab and arrangement back" );
            Check( Kept(), "Switching between workspaces changed the draft or the book" );

            Execute( studio, "workspace-review" );
            Check( studio.GlobalStatus.Text == UiText.Format( UiText.WorkspaceAlreadyOpen, UiText.WorkspaceReviewTitle ) && Kept() );

            // The picker names the workspace, lists every built-in one and marks the open one.
            var picker = studio.GetVisualDescendants().OfType<Button>().Single( button => button.Classes.Contains( "studio-layout-picker" ) );
            Check( picker.GetVisualDescendants().OfType<TextBlock>().Single().Text == UiText.WorkspaceReviewTitle, "The picker does not name the open workspace" );
            var panel = ( Flyout ) picker.Flyout!;
            panel.ShowAt( picker );
            Dispatcher.UIThread.RunJobs();
            var choices = ( ( Control ) panel.Content! ).GetLogicalDescendants().OfType<Button>().Where( row => row.Classes.Contains( "studio-workspace-choice" ) ).ToArray();
            Check( choices.Length == WorkspaceCatalog.BuiltIn.Length && choices.Single( row => row.Classes.Contains( "selected" ) ).Name == "StudioWorkspaceReview",
                "The picker does not list the built-in workspaces with the open one marked" );
            panel.Hide();

            ReopenProject( studio, "workspace-review.bookproof" );
            Check( studio.State.ActiveWorkspace == WorkspaceKind.Review && studio.State.Surfaces.ContainsKey( WorkspaceKind.Styles ),
                "The open workspace or another workspace's state did not survive reopening the project" );
            studio.CloseTestSession();
        } );

        Test( "Work mode commands and workspaces stay consistent and a workspace without its sources explains why",
            () =>
        {
            var studio = OpenBooks( NavigationBook(), NavigationBook() );
            ResizeStudio( studio, 1440 );
            var ( original, revision ) = SnapshotBooks( studio );
            TabItem Tab( StudioRibbonTab kind ) => studio.Ribbon.Items.OfType<TabItem>().Single( tab => Equals( tab.Tag, kind ) );
            Execute( studio, "workspace-compare" );
            Check( studio.State is { ActiveWorkspace: WorkspaceKind.Compare, Mode: WorkMode.Compare } && Tab( StudioRibbonTab.Compare ).IsVisible && !Tab( StudioRibbonTab.Insert ).IsVisible,
                "Compare did not open with its ribbons" );
            Execute( studio, "workspace-structure" );
            Check( studio.State is { ActiveWorkspace: WorkspaceKind.Structure, Mode: WorkMode.Edit } && !Tab( StudioRibbonTab.Compare ).IsVisible
                && Equals( ( studio.Ribbon.SelectedItem as TabItem )?.Tag, StudioRibbonTab.Epub ),
                "Structure did not open in the editing mode with the EPUB ribbon" );

            // The older mode commands leave a workspace of the other mode for that mode's own workspace and return to it.
            Execute( studio, "mode-compare" );
            Check( studio.State.ActiveWorkspace == WorkspaceKind.Compare && Tab( StudioRibbonTab.Compare ).IsVisible, "Start comparison did not open the Compare workspace" );
            Execute( studio, "mode-edit" );
            Check( studio.State is { ActiveWorkspace: WorkspaceKind.Edit, Mode: WorkMode.Edit }, "Return to editor did not open an editing workspace" );
            Check( BooksPreserved( studio, original, revision ), "Switching workspaces changed a book" );
            studio.CloseTestSession();

            var empty = OpenStudio();
            Check( empty.CommandUnavailable( "workspace-review" ) == UiText.OpenARevisionEPUBFirst && empty.CommandUnavailable( "workspace-compare" ) is not null,
                "A workspace without a book does not explain why it is unavailable" );
            Execute( empty, "workspace-review" );
            Check( empty.State.ActiveWorkspace != WorkspaceKind.Review, "A workspace opened without its sources" );
            empty.CloseTestSession();
        } );
    }
}
