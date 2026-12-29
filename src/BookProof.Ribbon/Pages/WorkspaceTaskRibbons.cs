namespace Vipl.BookProof.Ribbon.Pages;

/// <summary>Studio task pages use the same commands and availability rules as the panels and workspace menu.</summary>
internal static class WorkspaceTaskRibbons
{
    internal static WorkspaceRibbon Structure( Func<string, string> text )
    {
        const StudioRibbonTab tab = StudioRibbonTab.Structure;
        var tools = new RibbonTools( text );
        return new( new( tab, 65, () => text( "Structure" ) ),
            new RibbonSection( tab, "navigation", 10, TableOfContents ),
            new RibbonSection( tab, "chapters", 20, OrganizeChapters ),
            new RibbonSection( tab, "semantics", 30, Semantics ) );

        RibbonGroupContent TableOfContents() => tools.Group( "RibbonNavigation",
            0,
            tools.Pair( ( "book-contents", "Contents", "tree" ), ( "focus-book", "RibbonResources", "folder" ) ),
            tools.Pair( ( "toc", "RibbonEditToc", "outline" ), ( "generate-toc", "RibbonGenerateToc", "refresh" ) ) );

        RibbonGroupContent OrganizeChapters() => tools.Group( "RibbonChapters",
            1,
            tools.Large( "file-add-document", "AddDocument", "plus" ),
            new RibbonColumn( tools.Icon( "file-move-up", "MoveTheSelectedDocumentEarlier", "previous" ),
                tools.Icon( "file-move-down", "MoveTheSelectedDocumentLater", "next" ) ),
            new RibbonColumn( tools.Icon( "insert-section-break", "RibbonSectionBreak", "section-break" ),
                tools.Icon( "file-merge-next", "MergeTheSelectedDocumentWithTheNext", "merge" ) ),
            new RibbonColumn( tools.Icon( "file-rename", "RenameTheSelectedFile", "edit" ),
                tools.Icon( "file-remove", "RemoveTheSelectedFile", "reject" ) ) );

        RibbonGroupContent Semantics() => tools.Group( "RibbonSemanticStructure",
            0,
            tools.Large( "structure-overview", "StructureOverviewCommandTitle", "layers" ),
            tools.Pair( ( "page-list", "RibbonPageList", "bookmark" ), ( "refresh-outline", "RefreshBookOutline", "refresh" ) ),
            tools.Icon( "file-references", "FindReferencesToTheSelectedFile", "search" ) );
    }

    internal static WorkspaceRibbon Workspace( Func<string, string> text )
    {
        const StudioRibbonTab tab = StudioRibbonTab.Workspace;
        var tools = new RibbonTools( text );
        return new( new( tab, 105, () => text( "Workspace" ) ),
            new RibbonSection( tab, "workspace", 10, WorkspaceTools ),
            new RibbonSection( tab, "configuration", 20, Configuration ),
            new RibbonSection( tab, "library", 30, Library ) );

        RibbonGroupContent WorkspaceTools() => tools.Group( "Workspace", 0,
            tools.Large( "workspace-customize", "CustomizeRibbonCommand", "panels" ),
            tools.Pair( ( "layout-save-as", "SaveCurrentLayoutCommand", "save" ), ( "layout-reset", "RibbonResetLayout", "reset-layout" ) ) );

        RibbonGroupContent Configuration() => tools.Group( "RibbonConfiguration", 1,
            tools.Pair( ( "tool-docking", "RibbonAllPanels", "dock" ), ( "layout-manage", "RibbonPanelLayouts", "settings" ) ) );

        RibbonGroupContent Library() => tools.Group( "RibbonLibrary", 0,
            tools.Large( "workspace-manage", "ManageWorkspacesCommand", "settings" ),
            tools.Pair( ( "workspace-import", "ImportWorkspaceCommand", "open" ), ( "workspace-export", "ExportWorkspaceCommand", "save" ) ) );
    }
}
