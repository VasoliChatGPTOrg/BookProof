using Vipl.BookProof.Ribbon;

namespace Vipl.BookProof.Workspaces.Reading;

/// <summary>Reading and Annotations keep their V17 group order and narrow-window priorities (#441).</summary>
internal static class ReadingRibbon
{
    internal static WorkspaceRibbon Create( Func<string, string> text )
    {
        const StudioRibbonTab tab = StudioRibbonTab.Reading;
        return new( new( tab, 120, () => text( "RibbonReading" ) ),
            new RibbonSection( tab, "navigation", 10, Navigation ),
            new RibbonSection( tab, "chapters", 20, Chapters ),
            new RibbonSection( tab, "typography", 30, Typography ),
            new RibbonSection( tab, "flow", 40, Flow ),
            new RibbonSection( tab, "source-pages", 50, SourcePages ) );

        RibbonGroupContent Navigation() => WithMainAction( text( "RibbonNavigation" ),
            "reading-clean",
            text( "RibbonCleanScreen" ),
            "fit-width",
            new RibbonRow( Icon( "toggle-panel:book", text( "Contents" ), "tree" ),
                Icon( "focus-find", text( "FindInEPUB" ), "search" ),
                Icon( "read-first", text( "ReadFirst" ), "first" ),
                Icon( "read-last", text( "ReadLast" ), "last" ) ),
            new RibbonRow( Icon( "read-previous-screen", text( "ReadPreviousScreen" ), "chevron-up" ),
                Icon( "read-next-screen", text( "ReadNextScreen" ), "chevron-down" ),
                Icon( "read-previous-chapter", text( "ReadPreviousChapter" ), "previous" ),
                Icon( "read-next-chapter", text( "ReadNextChapter" ), "next" ) ) );

        RibbonGroupContent Chapters() => new( text( "RibbonChapters" ),
            2,
            new RibbonColumn( new RibbonRow( Icon( "read-previous-heading", text( "ReadPreviousHeading" ), "chevron-left" ),
                new RibbonField( RibbonFieldKind.ReadingContents ),
                Icon( "read-next-heading", text( "ReadNextHeading" ), "chevron-right" ) ),
                new RibbonRow( [
                    Icon( "contents-back", text( "ContentsBack" ), "undo" ),
                    Icon( "contents-forward", text( "ContentsForward" ), "redo" ),
                    .. Bookmarks( text ).Items
                ] ) ) );

        RibbonGroupContent Typography() => new( text( "Typography" ),
            1,
            new RibbonColumn( new RibbonField( RibbonFieldKind.ReadingGallery ), new RibbonField( RibbonFieldKind.ReadingFont ) ),
            new RibbonColumn( new RibbonField( RibbonFieldKind.ReadingScale ), new RibbonField( RibbonFieldKind.ReadingLeading ) ),
            new RibbonColumn( Toggle( "reading-justify", text( "Justify" ), "justify" ),
                Icon( "reading-settings", text( "ReadingSettings" ), "settings" ) ) );

        RibbonGroupContent Flow() => new( text( "RibbonFlow" ),
            2,
            new RibbonColumn( new RibbonField( RibbonFieldKind.ReadingWidth ),
                new RibbonRow( new RibbonField( RibbonFieldKind.ReadingColumns ),
                    Icon( "reading-fit-width", text( "FitWidth" ), "fit-width" ) ) ) );

        RibbonGroupContent SourcePages() => new( text( "RibbonSourcePages" ),
            3,
            new RibbonColumn( new RibbonCheckBox( "toggle-page-markers", text( "RibbonPageMarkers" ) ),
                new RibbonRow( Icon( "source-page-previous", text( "PreviousSourcePage" ), "previous" ),
                    Icon( "source-page-go", text( "GoToSourcePage" ), "page-anchor" ),
                    Icon( "source-page-next", text( "NextSourcePage" ), "next" ),
                    Toggle( "reading-break-at-pages", text( "ReadingBreakAtPages" ), "page-break" ) ) ) );
    }

    internal static WorkspaceRibbon Annotations( Func<string, string> text )
    {
        const StudioRibbonTab tab = StudioRibbonTab.Annotations;
        return new( new( tab, 130, () => text( "RibbonAnnotations" ) ),
            new RibbonSection( tab, "text-marks", 10, Marks ),
            new RibbonSection( tab, "draw", 20, Draw ),
            new RibbonSection( tab, "ink", 25, Ink ),
            new RibbonSection( tab, "colors", 30, Colors ),
            new RibbonSection( tab, "margins", 40, Margins ),
            new RibbonSection( tab, "review-marks", 50, Review ) );

        RibbonGroupContent Marks() => WithMainAction( text( "RibbonTextMarks" ),
            "annotate-note",
            text( "RibbonAnnotationNote" ),
            "comment",
            new RibbonRow( Icon( "annotate-highlight", text( "RibbonHighlightText" ), "highlight" ),
                Icon( "annotate-underline", text( "RibbonUnderlineText" ), "underline" ) ),
            new RibbonRow( Icon( "panel-annotations", text( "RibbonAnnotations" ), "list" ),
                Icon( "annotation-edit", text( "RibbonEditAnnotation" ), "edit" ),
                Icon( "annotation-remove", text( "RibbonRemoveAnnotation" ), "trash" ) ) );

        RibbonGroupContent Draw() => ToolGrid( text( "RibbonDraw" ),
            1,
            new RibbonRow( Toggle( "ink-pen", text( "InkPenCommandTitle" ), "edit" ),
                Toggle( "ink-pencil", text( "InkPencilCommandTitle" ), "pencil" ) ),
            new RibbonRow( Toggle( "ink-marker", text( "InkMarkerCommandTitle" ), "marker" ),
                Toggle( "ink-eraser", text( "InkEraserCommandTitle" ), "eraser" ) ) );

        RibbonGroupContent Ink() => new( text( "RibbonInk" ),
            2,
            new RibbonColumn( new RibbonField( RibbonFieldKind.InkColors ),
                new RibbonRow( new RibbonField( RibbonFieldKind.InkWidth ), Icon( "ink-settings", text( "InkSettings" ), "palette" ) ) ) );

        RibbonGroupContent Colors() => new( text( "AnnotationColor" ), 2, new RibbonField( RibbonFieldKind.AnnotationColors ) );

        RibbonGroupContent Margins() => new( text( "RibbonMargins" ),
            1,
            new RibbonColumn( new RibbonField( RibbonFieldKind.AnnotationMarginSide ), new RibbonField( RibbonFieldKind.AnnotationMarginWidth ) ) );

        RibbonGroupContent Review() => ToolGrid( text( "RibbonReviewMarks" ),
            2,
            new RibbonRow( Toggle( "annotations-show", text( "RibbonShowAnnotations" ), "eye" ),
                Icon( "undo", text( "Undo" ), "undo" ) ),
            Bookmarks( text ) );
    }

    private static RibbonGroupContent WithMainAction( string caption, string id, string label, string icon, RibbonRow first, RibbonRow second ) =>
        new( caption, 0, new RibbonButton( id, label, icon, RibbonCommandSize.Large ), new RibbonColumn( first, second ) );

    private static RibbonGroupContent ToolGrid( string caption, int priority, RibbonRow first, RibbonRow second ) =>
        new( caption, priority, new RibbonColumn( first, second ) );

    private static RibbonButton Icon( string id, string label, string icon ) =>
        new( id, label, icon, RibbonCommandSize.Icon );

    private static RibbonButton Toggle( string id, string label, string icon ) =>
        new( id, label, icon, RibbonCommandSize.Icon, Checkable: true );

    private static RibbonRow Bookmarks( Func<string, string> text ) => new(
        Icon( "bookmark-add", text( "RibbonAddBookmark" ), "bookmark" ),
        Icon( "toggle-panel:bookmarks", text( "RibbonBookmarks" ), "list" ) );
}
