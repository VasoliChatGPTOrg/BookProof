using Avalonia.Headless.XUnit;
using Vipl.BookProof.Modules;
using Vipl.BookProof.Shell.Docking;
using Xunit;

namespace Vipl.BookProof.Shell.Tests;

public sealed partial class ShellSuite
{
    // #643. A layout command may finish after the document window has switched to another session.
    [ AvaloniaFact ]
    public async Task RetiredWorkspaceCannotRedirectEditorOrToolFocus()
    {
        EditingSession session = new();
        using var scope = new SessionScope<EditingSession>( Factory, session );
        var view = scope.Find<ShellSession>();
        List<string> actions = [];
        var retire = false;
        LayoutController layouts = new( () => session, () =>
        {
        }, () => new(), ( _, _ ) => Task.CompletedTask, kind => kind.ToString(), key => key );
        WorkspaceActivation activation = new( () => view,
            () => Task.FromResult( true ),
            layouts,
            () => StudioRibbonTab.Home,
            Change,
            editor => Record( editor.ToString() ),
            tab => actions.Add( tab.ToString() ),
            Record,
            () => actions.Add( "refresh" ),
            _ => actions.Add( "custom" ) );
        CommandRegistry<ICommandDeclaration> router = new( () => null, () => [] );
        activation.Register( router, () => null, _ => "hidden" );
        Assert.Equal( "hidden", await router.ExecuteAsync( "layout-proofreading" ) );
        Assert.Empty( actions );
        await router.ExecuteAsync( "layout-validation" );
        Assert.Equal( [ "layout-edit", "Design", "Epub", WorkspaceDockingState.ValidationPane, "refresh" ], actions );
        Assert.Equal( EditingArrangement.Validation, session.Workspace.EditingArrangement );

        actions.Clear();
        retire = true;
        await router.ExecuteAsync( "layout-source" );
        Assert.Equal( [ "layout-edit" ], actions );
        Assert.Equal( EditingArrangement.Validation, session.Workspace.EditingArrangement );
        return;

        Task Change( string id )
        {
            if ( retire )
            {
                view = null;
            }
            return Record( id );
        }

        Task Record( string action )
        {
            actions.Add( action );
            return Task.CompletedTask;
        }
    }
}
