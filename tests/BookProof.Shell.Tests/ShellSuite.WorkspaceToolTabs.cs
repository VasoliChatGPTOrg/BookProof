using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Vipl.BookProof.Shell.Panels;
using Xunit;
using static Vipl.BookProof.WorkspaceModel.WorkspaceDockingState;

namespace Vipl.BookProof.Shell.Tests;

public sealed partial class ShellSuite
{
    // #651. Selection follows persisted identities and the correction panel must retain its original tab.
    [ AvaloniaTheory ]
    [ InlineData( WorkMode.Compare, ChangesPane, CorrectionPane ) ]
    [ InlineData( WorkMode.Edit, BookPane, ValidationPane ) ]
    public void ComposesToolTabs( WorkMode mode, string side, string bottom )
    {
        TabControl navigator = new();
        TabControl tools = new();
        TabItem correction = new()
        {
            Tag = CorrectionPane
        };
        WorkspaceToolTabs.Navigator( navigator, mode, new Grid(), new Grid() );
        WorkspaceToolTabs.Bottom( tools, mode, correction, new Grid(), new Grid(), "PDF", new Grid() );
        Assert.Equal( side, Assert.IsType<TabItem>( navigator.SelectedItem ).Tag );
        Assert.Equal( bottom, Assert.IsType<TabItem>( tools.SelectedItem ).Tag );
        Assert.Same( correction, tools.Items[ 0 ] );
        Assert.Equal( [ CorrectionPane, ValidationPane, FindPane, PdfAlignmentPane ], tools.Items.OfType<TabItem>().Select( tab => ( string ) tab.Tag! ) );
    }
}
