using Vipl.BookProof.Workspaces.TestFixtures;
using Xunit;

namespace Vipl.BookProof.Workspaces.Review.Tests;

// #647 and #470: Review starts on Proofing, exposes shared Validation and remembers the optional Home ribbon. #420 opens it
// with the contents, the comments and the proofing findings, as the approved mock-up shows.
public sealed class ReviewTests() : WorkspaceTests( new ReviewWorkspaceModule(),
    new( WorkspaceKind.Review,
        WorkMode.Edit,
        StudioRibbonTab.Proofing,
        [ StudioRibbonTab.Proofing, StudioRibbonTab.Validation, StudioRibbonTab.Format, StudioRibbonTab.View ],
        [ StudioRibbonTab.Home, StudioRibbonTab.Styles, StudioRibbonTab.References, StudioRibbonTab.Epub ],
        EditingArrangement.Proofreading )
    {
        Panes = [ "book", "annotations", "issues" ]
    } )
{
    // #647. The saved module selection uses the stable ID even when the workspace label changes.
    [ Fact ]
    public void KeepsSelectionId() => AssertModuleId( "workspace.review" );
}
