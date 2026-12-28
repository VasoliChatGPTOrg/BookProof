using Avalonia.LogicalTree;

namespace Vipl.BookProof.App.Tests;

public sealed partial class ShellChecks
{
    // Issue #604 (behavioral coverage for commands that no test named): shell commands of the shared registry. Licenses shows
    // every bundled notice read-only, tool docking offers the dock actions of every tool pane, refresh outline rebuilds the book
    // outline from the drafts and says so, and the Workspace Designer is a workspace like the others; none changes the book.
    [ AvaloniaFact( DisplayName = "Licenses, tool docking, refresh outline and the Workspace Designer run from the command registry without changing the book" ) ]
    public void ShellCommandCoverage()
    {
        var studio = OpenRevision( NavigationBook() );
        var revision = Snapshot( studio.Session.Project.After! );

        var showing = studio.ExecuteAsync( "licenses" );
        WaitForUi( () => studio.OwnedWindows.Any( window => window.Classes.Contains( "studio-licenses-dialog" ) ) || showing.IsCompleted );
        var licenses = studio.OwnedWindows.Single( window => window.Classes.Contains( "studio-licenses-dialog" ) );
        var notices = licenses.GetLogicalDescendants().OfType<TabItem>().Select( tab => tab.Content ).OfType<TextBox>().ToArray();
        Assert.True( notices.Length == BundledAssets.LicenseNames.Length && notices.All( notice => notice.IsReadOnly && !string.IsNullOrWhiteSpace( notice.Text ) ),
            "Licenses did not show every bundled notice read-only" );
        // Issues #522 and #667: the verified Print package supplies the fork's license and third-party text to the desktop dialog.
        Assert.True( notices.Any( notice => notice.Text!.Contains( "Justin Haygood", StringComparison.Ordinal ) ) &&
            notices.Any( notice => notice.Text!.Contains( "Hyphenation patterns", StringComparison.Ordinal ) ) );
        // Issue #673 ("licenses"): a Windows download is one file, so the notices of Skia, HarfBuzz and .NET must be in the program itself.
        Assert.Contains( notices,
            notice => notice.Text!.Contains( "Skia", StringComparison.Ordinal ) && notice.Text.Contains( "HarfBuzz", StringComparison.Ordinal ) &&
            notice.Text.Contains( ".NET", StringComparison.Ordinal ) );
        licenses.Close();
        Pump( showing );

        Execute( studio, "tool-docking" );
        // The menu opens at a shown Tool docking button, or at the status bar: the ribbon only places the command in a menu, and
        // before this test the command threw when it found no button.
        var panes = studio.ToolDock!.PaneIds.Count();
        var menus = studio.Commands[ "tool-docking" ].Append( studio.GlobalStatus ).Select( control => control.ContextMenu ).OfType<ContextMenu>().ToArray();
        var docking = menus.FirstOrDefault( menu => menu.Items.Count == panes );
        Assert.True( docking is not null && docking.Items.OfType<MenuItem>().All( pane => pane.Items.Count > 0 ),
            "Tool docking did not offer the dock actions of every tool pane" );
        docking.Close();

        Execute( studio, "refresh-outline" );
        Assert.True( studio.GlobalStatus.Text == ShellText.BookOutlineRefreshedFromCurrentDrafts, "Refresh outline did not report the refresh" );

        Execute( studio, "workspace-designer" );
        Assert.True( studio.State.ActiveWorkspace == WorkspaceKind.Designer, "The Workspace Designer did not open" );
        Assert.Same( RibbonTab( studio, StudioRibbonTab.Workspace ), studio.Ribbon.SelectedItem );
        Execute( studio, "workspace-edit" );
        Assert.True( studio.State.ActiveWorkspace == WorkspaceKind.Edit && BookUntouched( studio, revision ), "Leaving the designer did not return to editing, or the book changed" );
    }
}
