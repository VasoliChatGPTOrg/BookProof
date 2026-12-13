using System.Collections.Immutable;
using Vipl.BookProof.Core;
using Vipl.BookProof.Ribbon;

namespace Vipl.BookProof.Workspaces.Edit;

/// <summary>A placement for an editor control whose state belongs to the current window.</summary>
public enum EditRibbonField
{
    FontFamily, FontSize, TextColor, Highlight, LineSpacing, Block, QuickStyles, Styles, Design, BookColors
}

/// <summary>The default editor contributes the authoring pages also used by specialized and custom layouts.</summary>
internal static class EditRibbon
{
    internal static WorkspaceRibbon Home( Func<string, string> text )
    {
        const StudioRibbonTab tab = StudioRibbonTab.Home;
        var tools = new RibbonTools( text );
        return new( new( tab, 10, () => text( "Home" ) ),
            new RibbonSection( tab, "clipboard", 10, Clipboard ),
            new RibbonSection( tab, "font", 20, Font ),
            new RibbonSection( tab, "paragraph", 30, Paragraph ),
            new RibbonSection( tab, "structure", 40, Structure ),
            new RibbonSection( tab, "active-style", 50, ActiveStyle ),
            new RibbonSection( tab, "typography", 60, Typography ) );

        RibbonGroupContent Clipboard() => tools.Group( "Clipboard",
            2,
            new RibbonSplitButton( "paste", text( "Paste" ), "paste",
                ( text( "Paste" ), "paste" ), ( text( "RibbonPasteAsPlainText" ), "paste-plain" ), ( text( "RibbonPasteSpecial" ), "paste" ) ),
            new RibbonColumn( new RibbonRow( tools.Icon( "cut", "Cut", "cut" ), tools.Icon( "copy", "Copy", "copy" ) ),
                Menu( text( "RibbonFormatPainter" ), "format-painter",
                    ( text( "CopyInlineFormatting" ), "copy-formatting" ), ( text( "ApplyCopiedInlineFormatting" ), "apply-formatting" ) ) ) );

        RibbonGroupContent Font() => tools.Group( "Font",
            0,
            new RibbonColumn( new RibbonRow( Field( EditRibbonField.FontFamily ),
                Field( EditRibbonField.FontSize ),
                tools.Icon( "font-size-increase", "RibbonIncreaseFontSize", "font-size-increase" ),
                tools.Icon( "font-size-decrease", "RibbonDecreaseFontSize", "font-size-decrease" ) ),
                new RibbonRow( tools.Icon( "bold", "Bold", "bold" ),
                    tools.Icon( "italic", "FontSlantItalic", "italic" ),
                    tools.Icon( "underline", "Underline", "underline" ),
                    tools.Icon( "strikethrough", "Strikethrough", "strikethrough" ),
                    tools.Icon( "script-super", "RibbonSuperscript", "superscript" ),
                    tools.Icon( "script-sub", "RibbonSubscript", "subscript" ),
                    Field( EditRibbonField.TextColor ),
                    Field( EditRibbonField.Highlight ),
                    tools.Icon( "clear-formatting", "RibbonClearFormatting", "clear-formatting" ),
                    tools.Icon( "small-caps", "RibbonSmallCaps", "change-case", checkable: true ) ) ) );

        RibbonGroupContent Paragraph() => tools.Group( "Paragraph",
            0,
            new RibbonColumn( new RibbonRow( tools.Icon( "align-left", "AlignLeft", "align-left" ),
                tools.Icon( "align-center", "Center", "align-center" ),
                tools.Icon( "align-right", "AlignRight", "align-right" ),
                tools.Icon( "justify", "Justify", "justify" ),
                Field( EditRibbonField.LineSpacing ) ),
                new RibbonRow( tools.Icon( "list", "BulletedList", "list", checkable: true ),
                    tools.Icon( "ordered-list", "NumberedList", "ordered-list", checkable: true ),
                    tools.Icon( "outdent-list", "RibbonDecreaseIndent", "outdent" ),
                    tools.Icon( "indent-list", "RibbonIncreaseIndent", "indent" ),
                    Menu( text( "RibbonParagraphSpacing" ), "paragraph",
                        ( text( "RibbonBefore" ), "paragraph-properties" ), ( text( "RibbonAfter" ), "paragraph-properties" ) ) ) ) );

        RibbonGroupContent Structure() => tools.Group( "Structure", 2,
            new RibbonColumn( Field( EditRibbonField.Block ), tools.Small( "element-attributes", "RibbonBlockProperties", "paragraph" ) ) );

        // The gallery footer owns style actions. Only the Styles panel shortcut sits beside the gallery.
        RibbonGroupContent ActiveStyle() => tools.Group( "RibbonActiveStyle", 0,
            Field( EditRibbonField.QuickStyles ), new RibbonColumn( tools.Icon( "toggle-panel:styles", "Styles", "layers" ) ) );

        RibbonGroupContent Typography() => tools.Group( "TypographyGroup",
            4,
            new RibbonColumn( new RibbonRow( Menu( text( "RibbonChangeCase" ), "change-case",
                ( text( "RibbonSentenceCase" ), "case-sentence" ), ( text( "RibbonLowercase" ), "case-lower" ), ( text( "RibbonUppercase" ), "case-upper" ) ),
                Menu( text( "RibbonQuotes" ), "quote", ( text( "TypographyCorrections" ), "typography" ), ( text( "RibbonQuotePairs" ), "quote-pairs" ) ),
                Menu( text( "RibbonDash" ), "dash", ( text( "RibbonDash" ), "insert-dash" ), ( text( "RibbonDashVariants" ), "dash-variants" ) ) ),
                new RibbonRow( tools.Icon( "insert-symbol", "RibbonSpecialCharacter", "symbol" ), tools.Icon( "expand-ligatures", "RibbonLigatures", "unicode" ) ) ) );
    }

    internal static WorkspaceRibbon Styles( Func<string, string> text )
    {
        const StudioRibbonTab tab = StudioRibbonTab.Styles;
        var tools = new RibbonTools( text );
        return new( new( tab, 20, () => text( "Styles" ) ),
            Gallery( tab, "gallery", EditRibbonField.Styles, () => text( "RibbonStyleGallery" ) ),
            new RibbonSection( tab, "definitions", 20, Definitions ),
            new RibbonSection( tab, "optimization", 30, Optimization ),
            new RibbonSection( tab, "library", 40, StylesLibrary ) );

        RibbonGroupContent Definitions() => tools.Group( "RibbonDefinitions",
            1,
            new RibbonColumn( new RibbonRow( tools.Small( "new-style", "NewStyle", "plus" ),
                tools.Icon( "duplicate-style", "DuplicateStyle", "copy" ), tools.Icon( "rename-style", "RibbonRename", "change-case" ) ),
                new RibbonRow( tools.Small( "modify-style", "RibbonModify", "edit" ),
                    tools.Icon( "find-style-instances", "RibbonFindInstances", "search" ), tools.Icon( "delete-style", "RibbonDelete", "trash" ) ) ),
            Menu( text( "RibbonStyleActions" ), "stylesheet",
                ( text( "RibbonUpdateFromSelection" ), "update-style-from-selection" ),
                ( text( "CreateStyle" ), "style-from-selection" ),
                ( text( "StyleInventoryCommandTitle" ), "style-inventory" ) ) );

        RibbonGroupContent Optimization() => tools.Group( "RibbonOptimization",
            0,
            tools.Large( "optimize-styles", "OptimizeStyles", "sparkle" ),
            tools.Pair( ( "merge-styles", "RibbonMergeSimilar", "merge" ), ( "replace-style", "RibbonReplace", "replace" ) ),
            tools.Pair( ( "remove-unused-styles", "RibbonRemoveUnused", "trash" ), ( "style-usage", "RibbonStyleUsage", "statistics" ) ) );

        RibbonGroupContent StylesLibrary() => Library( text( "RibbonLibrary" ), 4,
            ( "import-styles", text( "RibbonImport" ) ), ( "export-styles", text( "RibbonExport" ) ) );
    }

    internal static WorkspaceRibbon Design( Func<string, string> text )
    {
        const StudioRibbonTab tab = StudioRibbonTab.Design;
        var tools = new RibbonTools( text );
        return new( new( tab, 30, () => text( "Design" ) ),
            Gallery( tab, "themes", EditRibbonField.Design, () => text( "RibbonBookThemeGallery" ) ),
            new RibbonSection( tab, "colors", 20, Colors ),
            new RibbonSection( tab, "apply", 30, Apply ),
            new RibbonSection( tab, "original", 40, Original ),
            new RibbonSection( tab, "definitions", 50, Definitions ),
            new RibbonSection( tab, "library", 60, DesignLibrary ) );

        RibbonGroupContent Colors() => tools.Group( "RibbonColors", 0,
            Field( EditRibbonField.BookColors ),
            new RibbonColumn( tools.Icon( "edit-book-palette", "RibbonCustomizeColors", "edit" ), tools.Icon( "use-design-colors", "RibbonUseDesignColors", "refresh" ) ) );

        RibbonGroupContent Apply() => tools.Group( "ApplyFileName", 0,
            tools.Large( "apply-book-design", "RibbonApplyTheme", "accept" ),
            new RibbonColumn( tools.Icon( "preview-book-design", "Preview", "eye" ) ) );

        RibbonGroupContent Original() => tools.Group( "Original", 2, tools.Large( "restore-book-design", "RestoreOriginal", "restore" ) );

        RibbonGroupContent Definitions() => tools.Group( "RibbonThemeDefinitions", 1, new RibbonColumn( ThemeActions(), ThemeProperties() ) );

        RibbonRow ThemeActions() => new( tools.Icon( "new-book-design", "RibbonNewTheme", "new-document" ),
            tools.Icon( "duplicate-book-design", "DuplicateStyle", "copy" ), tools.Icon( "delete-book-design", "RibbonDelete", "trash" ) );

        RibbonRow ThemeProperties() => new( tools.Icon( "edit-book-design", "RibbonEditTheme", "edit" ),
            tools.Icon( "rename-book-design", "RibbonRename", "change-case" ), tools.Icon( "book-themes", "RibbonThemeProperties", "info" ) );

        RibbonGroupContent DesignLibrary() => Library( text( "RibbonLibrary" ), 3,
            ( "import-book-design", text( "RibbonImportTheme" ) ), ( "export-book-design", text( "RibbonExportTheme" ) ) );
    }

    internal static WorkspaceRibbon Insert( Func<string, string> text )
    {
        const StudioRibbonTab tab = StudioRibbonTab.Insert;
        var tools = new RibbonTools( text );
        return new( new( tab, 40, () => text( "Insert" ) ),
            new RibbonSection( tab, "content", 10, Content ),
            new RibbonSection( tab, "structure", 20, Structure ),
            new RibbonSection( tab, "links", 30, Links ) );

        RibbonGroupContent Content() => tools.Group( "Content",
            1,
            tools.Large( "insert-image", "Image", "image" ),
            new RibbonSplitButton( "insert-table", text( "Table" ), "table",
                ( text( "RibbonInsertTable" ), "insert-table" ), ( text( "RibbonFromClipboard" ), "table-from-clipboard" ) ),
            new RibbonColumn( Menu( text( "RibbonSymbol" ), "symbol",
                ( text( "RibbonSpecialCharacters" ), "insert-symbol" ), ( text( "RibbonUnicode" ), "insert-symbol" ) ) ) );

        RibbonGroupContent Structure() => tools.Group( "Structure",
            1,
            new RibbonSplitButton( "insert-page", text( "PageMarker" ), "bookmark",
                ( text( "RibbonInsertMarker" ), "insert-page" ), ( text( "RibbonAutoIncrement" ), "page-auto-increment" ), ( text( "RibbonUsePdfPage" ), "page-from-pdf" ) ),
            new RibbonColumn( new RibbonRow( tools.Small( "insert-section-break", "RibbonSectionBreak", "section-break" ),
                tools.Small( "insert-page-break", "RibbonPageBreak", "page-break" ) ), tools.Small( "insert-thematic-break", "RibbonThematicBreak", "thematic-break" ) ) );

        RibbonGroupContent Links() => tools.Group( "RibbonLinks", 2,
            new RibbonColumn( tools.Icon( "insert-link", "RibbonHyperlink", "link" ), tools.Icon( "insert-anchor", "RibbonAnchor", "anchor" ) ) );
    }

    private static RibbonSection Gallery( StudioRibbonTab tab, string id, EditRibbonField field, Func<string> caption ) =>
        new( tab, id, 10, () => new( caption(), 0, Field( field ) ) );

    private static RibbonGroupContent Library( string caption, int priority, ( string Id, string Label ) import, ( string Id, string Label ) export ) =>
        new( caption,
            priority,
            new RibbonColumn( new RibbonButton( import.Id, import.Label, "download", RibbonCommandSize.Icon ),
                new RibbonButton( export.Id, export.Label, "upload", RibbonCommandSize.Icon ) ) );

    private static RibbonControl<EditRibbonField> Field( EditRibbonField field ) => new( field );

    private static RibbonChoiceMenu Menu( string label, string icon, params ImmutableArray<( string Label, string Id )> choices ) =>
        new( label, icon, choices )
        {
            ShowLabel = false
        };
}
