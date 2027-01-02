using Vipl.BookProof.Formatting.Localization;
using Vipl.BookProof.Ribbon;

namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private bool AnyAvailable( params string[] commands ) => commands.Any( id => CommandUnavailable( id ) is null );

    private ContextCommandGroup[] DesignContextGroups() =>
    [
        new( null, null, "bold", "italic", "underline", "clear-formatting" ),
        new( ControlsText.Paragraph, null, "paragraph-properties", "list", "ordered-list", "indent-list", "outdent-list" ),
        new( FormattingText.Styles, null, "update-style-from-selection", "new-style", "modify-style" ),
        new( null, null, [ "element-language", .. StudioCommandCatalog.On( StudioCommandSurface.DesignText ).Select( command => command.Id ),
            "insert-link", "insert-footnote", "element-attributes" ] ),
        new( RibbonText.Table, () => ContextUnavailable( StudioRibbonTab.Table ) is null,
            "table-row-above", "table-row-below", "table-column-before", "table-column-after", "table-delete-row", "table-delete-column", "table-merge-cells", "table-split-cell",
            "table-caption", "table-header-row", "table-properties", "table-delete" ),
        new( RibbonText.Image, () => ContextUnavailable( StudioRibbonTab.Image ) is null,
            "image-replace", "image-alt", "image-size", "image-align", "insert-caption", "replace-resource", "image-remove" ),
        new( RibbonText.Footnote, () => ContextUnavailable( StudioRibbonTab.Footnote ) is null,
            "footnote-edit", "footnote-go-reference", "footnote-renumber", "footnote-remove" ),
        new( null, () => ContextUnavailable( StudioRibbonTab.Link ) is null, "edit-link", "open-link-target", "remove-link" ),
        // Adding a word is always possible, so the finding itself decides whether the proofing actions belong here.
        new( RibbonText.Proofing, () => AnyAvailable( "ignore-once" ), "replace-proof-issue", "ignore-once", "ignore-all", "add-project-word" ),
        new( ControlsText.Review, () => AnyAvailable( "accept", "restore", "skip-change", "mark-unresolved" ), "accept", "restore", "skip-change", "mark-unresolved" ),
        new( null, null, "view-code" )
    ];

    private Action AddDesignContextCommands( ContextMenu menu, Action activate ) =>
        ContextMenuCommands.Attach( menu, DesignContextGroups(), StudioCommandCatalog.Definitions, CommandUnavailable,
            id => Events.Start( async () =>
        {
            activate();
            await ExecuteAsync( id );
        } ) );
}
