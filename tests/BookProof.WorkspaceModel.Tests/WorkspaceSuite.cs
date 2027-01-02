using Vipl.BookProof.Core;
using Xunit;

namespace Vipl.BookProof.WorkspaceModel.Tests;

public sealed class WorkspaceSuite
{
    // #726 and #675. The picker, imported layout and applied layout must agree on which mode a preset requires.
    [ Theory ]
    [ InlineData( WorkspaceLayoutKind.Edit, WorkMode.Edit ) ]
    [ InlineData( WorkspaceLayoutKind.Compare, WorkMode.Compare ) ]
    [ InlineData( WorkspaceLayoutKind.PdfCompare, WorkMode.Compare ) ]
    public void LayoutModeMatchesItsDefaultRibbon( WorkspaceLayoutKind layout, WorkMode expected )
    {
        Assert.Equal( expected, WorkspaceLayouts.Mode( layout ) );
        Assert.Equal( WorkspaceTabs.DefaultRibbon( expected ), WorkspaceLayouts.Default( layout ).RibbonTab );
        var saved = new WorkspaceSurfaceState
        {
            Layout = layout,
            Preset = new()
        };
        Assert.Equal( expected == WorkMode.Edit, WorkspaceCatalog.Restorable( WorkspaceCatalog.LegacyLayout( WorkMode.Edit ), saved ) );
        Assert.Equal( expected == WorkMode.Compare, WorkspaceCatalog.Restorable( WorkspaceCatalog.LegacyLayout( WorkMode.Compare ), saved ) );
    }

    // #709. Existing layouts persist numeric page identities independently of visible ribbon order.
    [ Fact ]
    public void TaskPagesFollowThePersistedAutomationTab()
    {
        Assert.Equal( 25, ( int ) StudioRibbonTab.Automation );
        Assert.Equal( [ StudioRibbonTab.Format, StudioRibbonTab.Structure, StudioRibbonTab.Workspace ],
            new[] { 26, 27, 28 }.Select( value => WorkspaceTabs.NormalizeRibbon( ( StudioRibbonTab ) value ) ) );
    }

    // #675, #421 and #467. Identical workspace registrations agree across hosts, including which pane opens in front.
    [ Fact ]
    public void ComparesWorkspaceRegistrationsByContent()
    {
        var layout = Register();
        var another = Register();
        Assert.Equal( layout, another );
        Assert.Equal( layout.GetHashCode(), another.GetHashCode() );
        Assert.NotEqual( layout, another with
        {
            Panes = [ "notes", "outline" ]
        } );
        Assert.NotEqual( layout, another with
        {
            Tabs = [ StudioRibbonTab.Home ]
        } );
        Assert.NotEqual( layout, another with
        {
            Optional = []
        } );
        return;

        static WorkspaceDescriptor Register() =>
            new( WorkspaceKind.Edit, WorkMode.Edit, StudioRibbonTab.Home, [ StudioRibbonTab.Home, StudioRibbonTab.View ], [ StudioRibbonTab.Design ] )
            {
                Panes = [ "outline", "notes" ]
            };
    }

    // #647 and #675. An absent module keeps its saved slot. Invalid IDs cannot claim the next region.
    [ Fact ]
    public void RestoresOnlyPortableModulePanes()
    {
        var pane = "module-".PadRight( PortableIdentifier.MaximumLength, 'x' );
        var invalid = pane + "x";
        var saved = new WorkspaceDockingState
        {
            Panes = new( StringComparer.Ordinal )
            {
                [ pane ] = new()
                {
                    Region = ToolDockRegion.Left,
                    Pinned = true
                },
                [ invalid ] = new()
                {
                    Region = ToolDockRegion.Right
                }
            },
            Selected = new()
            {
                [ ToolDockRegion.Left ] = pane,
                [ ToolDockRegion.Right ] = invalid
            }
        };

        var restored = WorkspaceDockingState.Normalize( saved );
        Assert.True( restored.Panes[ pane ].Pinned );
        Assert.Equal( pane, restored.Selected[ ToolDockRegion.Left ] );
        Assert.DoesNotContain( invalid, restored.Panes.Keys );
        Assert.DoesNotContain( ToolDockRegion.Right, restored.Selected.Keys );
        Assert.Equal( invalid, saved.Selected[ ToolDockRegion.Right ] );
    }

    // #432 and #647: pre-workspace layout files keep their original defaults without loading a Studio package.
    [ Fact( DisplayName = "Legacy layouts keep their original initial tabs and optional ribbons in either mode" ) ]
    public void LegacyLayouts()
    {
        var editing = WorkspaceCatalog.LegacyLayout( WorkMode.Edit );
        var comparison = WorkspaceCatalog.LegacyLayout( WorkMode.Compare );
        Assert.True( editing is { Kind: WorkspaceKind.Edit, Mode: WorkMode.Edit, First: StudioRibbonTab.Home, Optional.Length: 0 } );
        Assert.True( comparison is { Kind: WorkspaceKind.Compare, Mode: WorkMode.Compare, First: StudioRibbonTab.Compare } );
        Assert.True( WorkspaceCatalog.Ribbon( editing, StudioRibbonTab.Validation ) == StudioRibbonTab.Home
            && WorkspaceCatalog.Ribbon( comparison, StudioRibbonTab.Validation ) == StudioRibbonTab.Validation );
    }

    // #430 and #647: restoration of a known project must be independent of the packages installed by the reader.
    [ Fact( DisplayName = "Every stored workspace is retained only in its own work mode" ) ]
    public void StoredWorkspaces()
    {
        foreach ( var kind in Enum.GetValues<WorkspaceKind>() )
        {
            var comparison = kind == WorkspaceKind.Compare;
            Assert.True( WorkspaceCatalog.ModeFor( kind ) == ( comparison ? WorkMode.Compare : WorkMode.Edit ) );
            Assert.True( WorkspaceCatalog.Active( kind, WorkMode.Edit ) == ( comparison ? WorkspaceKind.Edit : kind ) );
            Assert.Equal( WorkspaceKind.Compare, WorkspaceCatalog.Active( kind, WorkMode.Compare ) );
        }
    }

    // #430 restored states in Core before #647 moved the live layouts to workspace packages.
    [ Fact( DisplayName = "A project saved before workspaces existed opens in its work mode's workspace and unusable workspace states are left out" ) ]
    public void SavedWorkspaceLayout()
    {
        var legacy = new WorkspaceState
        {
            Mode = WorkMode.Compare
        };
        Assert.True( legacy.Workspace is null && legacy.ActiveWorkspace == WorkspaceKind.Compare );
        Assert.True( WorkspaceState.Restore( legacy, null, null, false ) is { Workspace: WorkspaceKind.Compare, Surfaces.Count: 0 }, "A legacy comparison did not become the Compare workspace" );
        Assert.True( WorkspaceCatalog.Legacy( WorkMode.Edit ) == WorkspaceKind.Edit
            && WorkspaceCatalog.Active( WorkspaceKind.Review, WorkMode.Edit ) == WorkspaceKind.Review
            && WorkspaceCatalog.Active( WorkspaceKind.Review, WorkMode.Compare ) == WorkspaceKind.Compare
            && WorkspaceCatalog.Active( ( WorkspaceKind ) 99, WorkMode.Edit ) == WorkspaceKind.Edit,
            "A stored workspace of the other work mode or an unknown one was kept" );
        var saved = new WorkspaceState
        {
            Mode = WorkMode.Compare,
            Workspace = WorkspaceKind.Review,
            Surfaces =
            {
                [ WorkspaceKind.Styles ] = new()
                {
                    RibbonTab = StudioRibbonTab.Review,
                    Layout = WorkspaceLayoutKind.Edit,
                    Preset = new()
                },
                [ ( WorkspaceKind )99 ] = new(),
                [ WorkspaceKind.Print ] = new()
                {
                    Layout = ( WorkspaceLayoutKind )99
                }
            }
        };
        // Without a revision nothing can be edited, so the stored editing workspace yields to Compare.
        var restored = WorkspaceState.Restore( saved, null, null, false );
        Assert.True( restored.Workspace == WorkspaceKind.Compare
            && restored.Surfaces.Keys.SequenceEqual( [ WorkspaceKind.Styles ] ), "Unusable workspace states were restored" );
        var styleLayout = new WorkspaceDescriptor( WorkspaceKind.Styles, WorkMode.Edit, StudioRibbonTab.Styles, [ StudioRibbonTab.Styles, StudioRibbonTab.Design, StudioRibbonTab.View ], [ StudioRibbonTab.Home ] );
        var styles = restored.Surfaces[ WorkspaceKind.Styles ];
        Assert.True( styles is { RibbonTab: StudioRibbonTab.Compare, Preset: not null }
            && WorkspaceCatalog.Restorable( styleLayout, styles )
            && !WorkspaceCatalog.Restorable( WorkspaceCatalog.LegacyLayout( WorkMode.Compare ), styles )
            && !WorkspaceCatalog.Restorable( styleLayout, new() ),
            "A workspace state was restorable in the wrong work mode or without a preset" );
        Assert.True( WorkspaceCatalog.Ribbon( styleLayout, styles.RibbonTab ) == StudioRibbonTab.Styles, "A ribbon the workspace does not offer was selected" );
    }

    // #438 ("selected text", "search") with #440 ("mark or note selection"): a word can have markup inside. The reader sees and searches its text, and its range is
    // found again by its source, which a project saved before holds the same way.
    [ Fact( DisplayName = "An annotation shows and finds its text without the markup between its characters" ) ]
    public void AnnotationText()
    {
        const string source = "<p>It was <em>wo</em>rdless &amp; high.</p>";
        const string marked = "wo</em>rdless &amp; high";
        var start = source.IndexOf( marked, StringComparison.Ordinal );
        var mark = ReadingAnnotations.Create( AnnotationKind.Highlight, "yellow", BookSide.Revision, "a.xhtml", source, start, start + marked.Length, null, null );
        Assert.Equal( ( marked, "wordless & high" ), ( mark.Excerpt, mark.Text ) );
        Assert.True( ReadingAnnotations.Matches( mark, "WORDLESS &" ) && !ReadingAnnotations.Matches( mark, "</em>" ) );
        Assert.Equal( start, ReadingAnnotations.Resolve( mark, source ).Offset );
    }
}
