namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private TabItem TableRibbonTab() => RibbonTab( StudioRibbonTab.Table,
        UiText.Table,
        Group( UiText.RibbonRowsColumns,
            1,
            Column( RibbonSmall( "table-row-below", UiText.RibbonInsertRow, "plus" ), RibbonSmall( "table-delete-row", UiText.RibbonDeleteRow, "trash" ) ),
            Column( RibbonSmall( "table-column-after", UiText.RibbonInsertColumn, "plus" ), RibbonSmall( "table-delete-column", UiText.RibbonDeleteColumn, "trash" ) ) ),
        Group( UiText.RibbonCells,
            1,
            RibbonLarge( "table-merge-cells", UiText.RibbonMergeCells, "merge" ),
            Column( RibbonSmall( "table-split-cell", UiText.RibbonSplitCell, "table" ), RibbonSmall( "element-attributes", UiText.RibbonCellProperties, "settings" ) ) ),
        Group( UiText.Table,
            1,
            Column( RibbonSmall( "table-header-row", UiText.RibbonHeaderRow, "table" ), RibbonSmall( "insert-table", UiText.RibbonTableProperties, "settings" ) ),
            RibbonLarge( "table-delete", UiText.RibbonDeleteTable, "trash" ) ) );

    private TabItem ImageRibbonTab() => RibbonTab( StudioRibbonTab.Image,
        UiText.Image,
        Group( UiText.Image,
            1,
            RibbonLarge( "insert-image", UiText.RibbonReplaceImage, "image" ),
            Column( RibbonSmall( "insert-image", UiText.RibbonAltText, "edit" ), RibbonSmall( "insert-caption", UiText.TableCaption, "comment" ) ) ),
        Group( UiText.RibbonLayout,
            1,
            Column( RibbonSmall( "insert-image", UiText.Size, "settings" ), RibbonSmall( "image-align", UiText.Alignment, "align-center" ) ),
            RibbonLarge( "image-remove", UiText.RibbonRemoveImage, "trash" ) ) );

    private TabItem FootnoteRibbonTab() => RibbonTab( StudioRibbonTab.Footnote,
        UiText.Footnote,
        Group( UiText.Footnote,
            1,
            RibbonLarge( "footnote-go-reference", UiText.RibbonGoToReference, "link" ),
            Column( RibbonSmall( "footnote-renumber", UiText.RibbonRenumber, "ordered-list" ), RibbonSmall( "insert-footnote", UiText.RibbonEditReference, "edit" ) ),
            RibbonLarge( "footnote-remove", UiText.RibbonRemoveFootnote, "trash" ) ) );

    private TabItem LinkRibbonTab() => RibbonTab( StudioRibbonTab.Link,
        UiText.Link,
        Group( UiText.RibbonHyperlink,
            1,
            RibbonLarge( "insert-link", UiText.RibbonEditLink, "link" ),
            Column( RibbonSmall( "open-link-target", UiText.RibbonOpenTarget, "export-epub" ), RibbonSmall( "insert-link", UiText.RemoveLink, "trash" ) ) ) );

    private TabItem SourceRibbonTab() => RibbonTab( StudioRibbonTab.Source,
        UiText.Source,
        Group( UiText.RibbonEditing,
            1,
            RibbonLarge( "format-source", UiText.FormatSource, "align-left" ),
            Column( RibbonSmall( "apply-selected-drafts", UiText.RibbonApplyDraft, "accept" ), RibbonSmall( "discard-draft", UiText.DiscardDraft, "undo" ) ) ),
        Group( UiText.RibbonNavigation,
            1,
            Column( RibbonSmall( "source-go-line", UiText.GoToLine, "ordered-list" ), RibbonSmall( "source-find", UiText.RibbonFindInSource, "search" ) ),
            RibbonLarge( "validate-active-source", UiText.RibbonValidateSource, "validation" ) ),
        Group( UiText.View,
            2,
            Column( RibbonSmall( SourceWordWrapCommand, UiText.SourceWordWrapCommand, "align-left", checkable: true ),
                RibbonSmall( AutomaticCompletionCommand, UiText.CompleteWhileTypingCommand, "code", checkable: true ),
                RibbonSmall( "source-format-options", UiText.SourceFormattingOptions, "settings" ) ) ) );
}
