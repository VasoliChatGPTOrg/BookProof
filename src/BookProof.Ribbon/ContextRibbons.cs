using System.Collections.Immutable;
using Vipl.BookProof.Core;

namespace Vipl.BookProof.Ribbon;

/// <summary>Shared contextual tools resolve their captions when the selected object changes.</summary>
public static class ContextRibbons
{
    public static ImmutableArray<ContextRibbonTab> Tabs( Func<string, string> text ) =>
    [
        new( StudioRibbonTab.Table, 10, () => text( "Table" ) ),
        new( StudioRibbonTab.Image, 20, () => text( "Image" ) ),
        new( StudioRibbonTab.Footnote, 30, () => text( "Footnote" ) ),
        new( StudioRibbonTab.Link, 40, () => text( "Link" ) ),
        new( StudioRibbonTab.Source, 50, () => text( "Source" ) )
    ];

    public static ImmutableArray<RibbonSection> Sections( Func<string, string> text )
    {
        var tools = new RibbonTools( text );
        return
        [
            new( StudioRibbonTab.Table, "rows-columns", 10, RowsColumns ),
            new( StudioRibbonTab.Table, "cells", 20, Cells ),
            new( StudioRibbonTab.Table, "table", 30, Table ),
            new( StudioRibbonTab.Image, "image", 10, Image ),
            new( StudioRibbonTab.Image, "layout", 20, Layout ),
            new( StudioRibbonTab.Footnote, "footnote", 10, Footnote ),
            new( StudioRibbonTab.Link, "hyperlink", 10, Hyperlink ),
            new( StudioRibbonTab.Source, "editing", 10, Editing ),
            new( StudioRibbonTab.Source, "navigation", 20, Navigation ),
            new( StudioRibbonTab.Source, "view", 30, View )
        ];

        RibbonGroupContent RowsColumns() => tools.Group( "RibbonRowsColumns",
            1,
            tools.Pair( ( "table-row-below", "RibbonInsertRow", "plus" ), ( "table-delete-row", "RibbonDeleteRow", "trash" ) ),
            tools.Pair( ( "table-column-after", "RibbonInsertColumn", "plus" ), ( "table-delete-column", "RibbonDeleteColumn", "trash" ) ) );

        RibbonGroupContent Cells() => tools.Group( "RibbonCells", 1,
            tools.Large( "table-merge-cells", "RibbonMergeCells", "merge" ),
            tools.Pair( ( "table-split-cell", "RibbonSplitCell", "table" ), ( "element-attributes", "RibbonCellProperties", "settings" ) ) );

        RibbonGroupContent Table() => tools.Group( "Table", 1,
            tools.Pair( ( "table-header-row", "RibbonHeaderRow", "table" ), ( "insert-table", "RibbonTableProperties", "settings" ) ),
            tools.Large( "table-delete", "RibbonDeleteTable", "trash" ) );

        RibbonGroupContent Image() => tools.Group( "Image", 1,
            tools.Large( "insert-image", "RibbonReplaceImage", "image" ),
            tools.Pair( ( "insert-image", "RibbonAltText", "edit" ), ( "insert-caption", "TableCaption", "comment" ) ) );

        RibbonGroupContent Layout() => tools.Group( "RibbonLayout", 1,
            tools.Pair( ( "insert-image", "Size", "settings" ), ( "image-align", "Alignment", "align-center" ) ),
            tools.Large( "image-remove", "RibbonRemoveImage", "trash" ) );

        RibbonGroupContent Footnote() => tools.Group( "Footnote",
            1,
            tools.Large( "footnote-go-reference", "RibbonGoToReference", "link" ),
            tools.Pair( ( "footnote-renumber", "RibbonRenumber", "ordered-list" ), ( "insert-footnote", "RibbonEditReference", "edit" ) ),
            tools.Large( "footnote-remove", "RibbonRemoveFootnote", "trash" ) );

        RibbonGroupContent Hyperlink() => tools.Group( "RibbonHyperlink", 1,
            tools.Large( "insert-link", "RibbonEditLink", "link" ),
            tools.Pair( ( "open-link-target", "RibbonOpenTarget", "export-epub" ), ( "insert-link", "RemoveLink", "trash" ) ) );

        RibbonGroupContent Editing() => tools.Group( "RibbonEditing", 1,
            tools.Large( "format-source", "FormatSource", "align-left" ),
            tools.Pair( ( "apply-selected-drafts", "RibbonApplyDraft", "accept" ), ( "discard-draft", "DiscardDraft", "undo" ) ) );

        RibbonGroupContent Navigation() => tools.Group( "RibbonNavigation", 1,
            tools.Pair( ( "source-go-line", "GoToLine", "ordered-list" ), ( "source-find", "RibbonFindInSource", "search" ) ),
            tools.Large( "validate-active-source", "RibbonValidateSource", "validation" ) );

        RibbonGroupContent View() => tools.Group( "View",
            2,
            new RibbonColumn( new RibbonButton( SourceViewCommands.SourceWordWrapCommand, text( "SourceWordWrapCommand" ), "align-left", RibbonCommandSize.Small, Checkable: true ),
                new RibbonButton( SourceViewCommands.AutomaticCompletionCommand, text( "CompleteWhileTypingCommand" ), "code", RibbonCommandSize.Small, Checkable: true ),
                tools.Small( "source-format-options", "SourceFormattingOptions", "settings" ) ) );
    }
}
