using Avalonia.Input;
using Vipl.BookProof.Shell.Routing;
using Xunit;

namespace Vipl.BookProof.Shell.Tests;

public sealed class ShellCommandCatalogTests
{
    // #646, #683. The small edition must not request captions belonging to the omitted publishing package.
    [ Fact ]
    public void OmitsReadinessBeforeResolvingTitles()
    {
        ShellCommandCatalog small = new( key => key == "PublicationReadinessCommandTitle" ? throw new InvalidOperationException() : key, false );
        ShellCommandCatalog full = new( key => key, true );
        Assert.Equal( full.Project.Where( command => command.Id != ProjectFileCommands.Readiness ), small.Project );
        Assert.Single( full.Project, command => command.Id == ProjectFileCommands.Readiness );
    }

    // #646. The same commands keep their shortcut scopes, emphasis and refresh behavior outside StudioWindow.
    [ Fact ]
    public void PreservesShortcutScopes()
    {
        ShellCommandCatalog catalog = new( key => key, true );
        var revision = Assert.Single( catalog.OpenRevision );
        Assert.Equal( CommandTone.Accent, revision.Tone );
        Assert.Equal( new CommandShortcut( Key.O, ShortcutKeys.Command ), revision.Shortcut );
        Assert.Equal( CommandTone.Danger, Assert.Single( catalog.OpenReference ).Tone );
        Assert.Equal( new CommandShortcut( Key.F5, Scope: ShortcutScope.Explorer ), Assert.Single( catalog.PanelActions, item => item.Id == "refresh-outline" ).Shortcut );
        Assert.Equal( new CommandShortcut( Key.Z, ShortcutKeys.Command | ShortcutKeys.Shift ), Assert.Single( catalog.DraftHistory, item => item.Id == "redo" ).Shortcut );
        Assert.True( Assert.Single( catalog.DraftSelection ).RefreshOnContentChange );
        Assert.True( Assert.Single( catalog.DraftReset ).RefreshOnContentChange );
    }

    // #646. Reset has its own slot in the preset group and appears only once in the picker. #412 adds the management of kept workspaces.
    [ Fact ]
    public void SharesLayoutPickerActions()
    {
        var actions = WorkspaceManagementMenu.Layouts.Concat( WorkspaceManagementMenu.Workspaces ).ToArray();
        Assert.Equal( [ "layout-save-as", "layout-manage", "workspace-customize", "workspace-manage", "workspace-import", "workspace-export" ], actions.Select( item => item.Id ) );
        Assert.Equal( WorkspaceManagementMenu.Definitions( "workspace" ).Select( item => ( item.Id, item.Title, item.Icon ) ),
            actions.Select( item => ( item.Id, item.Title, ( string? ) item.Icon ) ) );
    }
}
