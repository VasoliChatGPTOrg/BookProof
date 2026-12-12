using Microsoft.Extensions.DependencyInjection;

namespace Vipl.BookProof.App.Shell.Ribbon;

internal static class ContextRibbons
{
    internal static void Register( IServiceCollection services )
    {
        RegisterTable( services );
        RegisterImage( services );
        RegisterFootnote( services );
        RegisterLink( services );
        RegisterSource( services );
    }

    private static void RegisterTable( IServiceCollection services )
    {
        services.AddSingleton( new ContextRibbonTab( StudioRibbonTab.Table, 10, () => UiText.Table ) );
        services.AddRibbonGroup( StudioRibbonTab.Table,
            "rows-columns",
            10,
            buttons =>
            Group( UiText.RibbonRowsColumns,
                1,
                Column( buttons.Small( "table-row-below", UiText.RibbonInsertRow, "plus" ), buttons.Small( "table-delete-row", UiText.RibbonDeleteRow, "trash" ) ),
                Column( buttons.Small( "table-column-after", UiText.RibbonInsertColumn, "plus" ), buttons.Small( "table-delete-column", UiText.RibbonDeleteColumn, "trash" ) ) ) );
        services.AddRibbonGroup( StudioRibbonTab.Table,
            "cells",
            20,
            buttons =>
            Group( UiText.RibbonCells,
                1,
                buttons.Large( "table-merge-cells", UiText.RibbonMergeCells, "merge" ),
                Column( buttons.Small( "table-split-cell", UiText.RibbonSplitCell, "table" ), buttons.Small( "element-attributes", UiText.RibbonCellProperties, "settings" ) ) ) );
        services.AddRibbonGroup( StudioRibbonTab.Table,
            "table",
            30,
            buttons =>
            Group( UiText.Table,
                1,
                Column( buttons.Small( "table-header-row", UiText.RibbonHeaderRow, "table" ), buttons.Small( "insert-table", UiText.RibbonTableProperties, "settings" ) ),
                buttons.Large( "table-delete", UiText.RibbonDeleteTable, "trash" ) ) );
    }

    private static void RegisterImage( IServiceCollection services )
    {
        services.AddSingleton( new ContextRibbonTab( StudioRibbonTab.Image, 20, () => UiText.Image ) );
        services.AddRibbonGroup( StudioRibbonTab.Image,
            "image",
            10,
            buttons =>
            Group( UiText.Image,
                1,
                buttons.Large( "insert-image", UiText.RibbonReplaceImage, "image" ),
                Column( buttons.Small( "insert-image", UiText.RibbonAltText, "edit" ), buttons.Small( "insert-caption", UiText.TableCaption, "comment" ) ) ) );
        services.AddRibbonGroup( StudioRibbonTab.Image,
            "layout",
            20,
            buttons =>
            Group( UiText.RibbonLayout,
                1,
                Column( buttons.Small( "insert-image", UiText.Size, "settings" ), buttons.Small( "image-align", UiText.Alignment, "align-center" ) ),
                buttons.Large( "image-remove", UiText.RibbonRemoveImage, "trash" ) ) );
    }

    private static void RegisterFootnote( IServiceCollection services )
    {
        services.AddSingleton( new ContextRibbonTab( StudioRibbonTab.Footnote, 30, () => UiText.Footnote ) );
        services.AddRibbonGroup( StudioRibbonTab.Footnote,
            "footnote",
            10,
            buttons =>
            Group( UiText.Footnote,
                1,
                buttons.Large( "footnote-go-reference", UiText.RibbonGoToReference, "link" ),
                Column( buttons.Small( "footnote-renumber", UiText.RibbonRenumber, "ordered-list" ), buttons.Small( "insert-footnote", UiText.RibbonEditReference, "edit" ) ),
                buttons.Large( "footnote-remove", UiText.RibbonRemoveFootnote, "trash" ) ) );
    }

    private static void RegisterLink( IServiceCollection services )
    {
        services.AddSingleton( new ContextRibbonTab( StudioRibbonTab.Link, 40, () => UiText.Link ) );
        services.AddRibbonGroup( StudioRibbonTab.Link,
            "hyperlink",
            10,
            buttons =>
            Group( UiText.RibbonHyperlink,
                1,
                buttons.Large( "insert-link", UiText.RibbonEditLink, "link" ),
                Column( buttons.Small( "open-link-target", UiText.RibbonOpenTarget, "export-epub" ), buttons.Small( "insert-link", UiText.RemoveLink, "trash" ) ) ) );
    }

    private static void RegisterSource( IServiceCollection services )
    {
        services.AddSingleton( new ContextRibbonTab( StudioRibbonTab.Source, 50, () => UiText.Source ) );
        services.AddRibbonGroup( StudioRibbonTab.Source,
            "editing",
            10,
            buttons =>
            Group( UiText.RibbonEditing,
                1,
                buttons.Large( "format-source", UiText.FormatSource, "align-left" ),
                Column( buttons.Small( "apply-selected-drafts", UiText.RibbonApplyDraft, "accept" ), buttons.Small( "discard-draft", UiText.DiscardDraft, "undo" ) ) ) );
        services.AddRibbonGroup( StudioRibbonTab.Source,
            "navigation",
            20,
            buttons =>
            Group( UiText.RibbonNavigation,
                1,
                Column( buttons.Small( "source-go-line", UiText.GoToLine, "ordered-list" ), buttons.Small( "source-find", UiText.RibbonFindInSource, "search" ) ),
                buttons.Large( "validate-active-source", UiText.RibbonValidateSource, "validation" ) ) );
        services.AddRibbonGroup( StudioRibbonTab.Source,
            "view",
            30,
            buttons =>
            Group( UiText.View,
                2,
                Column( buttons.Small( SourceViewCommands.SourceWordWrapCommand, UiText.SourceWordWrapCommand, "align-left", checkable: true ),
                    buttons.Small( SourceViewCommands.AutomaticCompletionCommand, UiText.CompleteWhileTypingCommand, "code", checkable: true ),
                    buttons.Small( "source-format-options", UiText.SourceFormattingOptions, "settings" ) ) ) );
    }
}
