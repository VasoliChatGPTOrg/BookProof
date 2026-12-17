using Vipl.BookProof.Core;
using Xunit;

namespace Vipl.BookProof.Shell.Tests;

public sealed partial class ShellSuite
{
    // #654. Draft undo in Code retains the editor. A Design refresh can retire the session before it finishes.
    [ Fact ]
    public async Task HistoryRefreshTargetsOnlyTheOwningDocument()
    {
        var session = new EditingSession();
        session.SetBook( BookSide.Revision, await BookAsync() );
        var draft = session.Open( BookSide.Revision, "first.xhtml" );
        var original = draft.Draft;
        session.UpdateDraft( draft, original + "\n" );
        session.Workspace.Editor = EditorView.Code;
        session.Workspace.ViewFor( draft.Side, draft.Path ).ActiveSubview = EditorView.Code;
        List<string> status = [];
        List<string> refresh = [];
        HistoryControls controls = new( () => session, new( error => throw error ), ( _, _, _ ) => throw new InvalidOperationException(),
            _ => throw new InvalidOperationException(), status.Add );
        await Step( false );
        Assert.Equal( original, draft.Draft );
        Assert.Equal( [ "selection", "commands" ], refresh );
        Assert.Contains( draft.Path, Assert.Single( status ), StringComparison.Ordinal );

        refresh.Clear();
        session.Workspace.Editor = EditorView.Design;
        await Step( true );
        Assert.Equal( original + "\n", draft.Draft );
        Assert.Equal( [ "design" ], refresh );
        Assert.Single( status );
        return;

        Task Step( bool redo ) => controls.StepAsync( draft,
            redo,
            _ => false,
            () => session.Workspace.Editor == EditorView.Design,
            _ => refresh.Add( "selection" ),
            RefreshDesign,
            () => refresh.Add( "commands" ),
            () => throw new InvalidOperationException() );

        Task RefreshDesign( bool focused )
        {
            Assert.True( focused );
            refresh.Add( "design" );
            session = new EditingSession();
            return Task.CompletedTask;
        }
    }
}
