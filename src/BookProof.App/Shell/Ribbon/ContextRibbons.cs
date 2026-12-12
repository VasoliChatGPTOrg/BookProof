using Microsoft.Extensions.DependencyInjection;
using Vipl.BookProof.Ribbon;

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
            () => new( UiText.RibbonRowsColumns,
                1,
                new RibbonColumn( new RibbonButton( "table-row-below", UiText.RibbonInsertRow, "plus", RibbonCommandSize.Small ), new RibbonButton( "table-delete-row", UiText.RibbonDeleteRow, "trash", RibbonCommandSize.Small ) ),
                new RibbonColumn( new RibbonButton( "table-column-after", UiText.RibbonInsertColumn, "plus", RibbonCommandSize.Small ), new RibbonButton( "table-delete-column", UiText.RibbonDeleteColumn, "trash", RibbonCommandSize.Small ) ) ) );
        services.AddRibbonGroup( StudioRibbonTab.Table,
            "cells",
            20,
            () => new( UiText.RibbonCells,
                1,
                new RibbonButton( "table-merge-cells", UiText.RibbonMergeCells, "merge", RibbonCommandSize.Large ),
                new RibbonColumn( new RibbonButton( "table-split-cell", UiText.RibbonSplitCell, "table", RibbonCommandSize.Small ), new RibbonButton( "element-attributes", UiText.RibbonCellProperties, "settings", RibbonCommandSize.Small ) ) ) );
        services.AddRibbonGroup( StudioRibbonTab.Table,
            "table",
            30,
            () => new( UiText.Table,
                1,
                new RibbonColumn( new RibbonButton( "table-header-row", UiText.RibbonHeaderRow, "table", RibbonCommandSize.Small ), new RibbonButton( "insert-table", UiText.RibbonTableProperties, "settings", RibbonCommandSize.Small ) ),
                new RibbonButton( "table-delete", UiText.RibbonDeleteTable, "trash", RibbonCommandSize.Large ) ) );
    }

    private static void RegisterImage( IServiceCollection services )
    {
        services.AddSingleton( new ContextRibbonTab( StudioRibbonTab.Image, 20, () => UiText.Image ) );
        services.AddRibbonGroup( StudioRibbonTab.Image,
            "image",
            10,
            () => new( UiText.Image,
                1,
                new RibbonButton( "insert-image", UiText.RibbonReplaceImage, "image", RibbonCommandSize.Large ),
                new RibbonColumn( new RibbonButton( "insert-image", UiText.RibbonAltText, "edit", RibbonCommandSize.Small ), new RibbonButton( "insert-caption", UiText.TableCaption, "comment", RibbonCommandSize.Small ) ) ) );
        services.AddRibbonGroup( StudioRibbonTab.Image,
            "layout",
            20,
            () => new( UiText.RibbonLayout,
                1,
                new RibbonColumn( new RibbonButton( "insert-image", UiText.Size, "settings", RibbonCommandSize.Small ), new RibbonButton( "image-align", UiText.Alignment, "align-center", RibbonCommandSize.Small ) ),
                new RibbonButton( "image-remove", UiText.RibbonRemoveImage, "trash", RibbonCommandSize.Large ) ) );
    }

    private static void RegisterFootnote( IServiceCollection services )
    {
        services.AddSingleton( new ContextRibbonTab( StudioRibbonTab.Footnote, 30, () => UiText.Footnote ) );
        services.AddRibbonGroup( StudioRibbonTab.Footnote,
            "footnote",
            10,
            () => new( UiText.Footnote,
                1,
                new RibbonButton( "footnote-go-reference", UiText.RibbonGoToReference, "link", RibbonCommandSize.Large ),
                new RibbonColumn( new RibbonButton( "footnote-renumber", UiText.RibbonRenumber, "ordered-list", RibbonCommandSize.Small ), new RibbonButton( "insert-footnote", UiText.RibbonEditReference, "edit", RibbonCommandSize.Small ) ),
                new RibbonButton( "footnote-remove", UiText.RibbonRemoveFootnote, "trash", RibbonCommandSize.Large ) ) );
    }

    private static void RegisterLink( IServiceCollection services )
    {
        services.AddSingleton( new ContextRibbonTab( StudioRibbonTab.Link, 40, () => UiText.Link ) );
        services.AddRibbonGroup( StudioRibbonTab.Link,
            "hyperlink",
            10,
            () => new( UiText.RibbonHyperlink,
                1,
                new RibbonButton( "insert-link", UiText.RibbonEditLink, "link", RibbonCommandSize.Large ),
                new RibbonColumn( new RibbonButton( "open-link-target", UiText.RibbonOpenTarget, "export-epub", RibbonCommandSize.Small ), new RibbonButton( "insert-link", UiText.RemoveLink, "trash", RibbonCommandSize.Small ) ) ) );
    }

    private static void RegisterSource( IServiceCollection services )
    {
        services.AddSingleton( new ContextRibbonTab( StudioRibbonTab.Source, 50, () => UiText.Source ) );
        services.AddRibbonGroup( StudioRibbonTab.Source,
            "editing",
            10,
            () => new( UiText.RibbonEditing,
                1,
                new RibbonButton( "format-source", UiText.FormatSource, "align-left", RibbonCommandSize.Large ),
                new RibbonColumn( new RibbonButton( "apply-selected-drafts", UiText.RibbonApplyDraft, "accept", RibbonCommandSize.Small ), new RibbonButton( "discard-draft", UiText.DiscardDraft, "undo", RibbonCommandSize.Small ) ) ) );
        services.AddRibbonGroup( StudioRibbonTab.Source,
            "navigation",
            20,
            () => new( UiText.RibbonNavigation,
                1,
                new RibbonColumn( new RibbonButton( "source-go-line", UiText.GoToLine, "ordered-list", RibbonCommandSize.Small ), new RibbonButton( "source-find", UiText.RibbonFindInSource, "search", RibbonCommandSize.Small ) ),
                new RibbonButton( "validate-active-source", UiText.RibbonValidateSource, "validation", RibbonCommandSize.Large ) ) );
        services.AddRibbonGroup( StudioRibbonTab.Source,
            "view",
            30,
            () => new( UiText.View,
                2,
                new RibbonColumn( new RibbonButton( SourceViewCommands.SourceWordWrapCommand, UiText.SourceWordWrapCommand, "align-left", RibbonCommandSize.Small, Checkable: true ),
                    new RibbonButton( SourceViewCommands.AutomaticCompletionCommand, UiText.CompleteWhileTypingCommand, "code", RibbonCommandSize.Small, Checkable: true ),
                    new RibbonButton( "source-format-options", UiText.SourceFormattingOptions, "settings", RibbonCommandSize.Small ) ) ) );
    }
}
