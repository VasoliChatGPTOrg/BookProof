using Vipl.BookProof.Formatting.Localization;

using TextEditor = AvaloniaEdit.TextEditor;

namespace Vipl.BookProof.App.Editing;

/// <summary>
/// The Code surface's context menu: shared document history, copy and select-all, then navigation, folding and transform
/// commands. Opening the menu activates the surface and enables only the commands that are available now.
/// </summary>
internal static class SourceContextMenu
{
    internal static ContextMenu Create( TextEditor editor, SourceGrammar grammar, Action<ContextMenu> addHistory, Action activate, Func<string, string?> unavailable, Action<string> execute )
    {
        var menu = new ContextMenu();
        addHistory( menu );
        var copy = new MenuItem
        {
            Header = UiText.CopySelectedSource
        };
        var all = new MenuItem
        {
            Header = UiText.SelectResourceSource
        };
        copy.Click += ( _, _ ) => editor.Copy();
        all.Click += ( _, _ ) => editor.SelectAll();
        menu.Items.Add( copy );
        menu.Items.Add( all );
        menu.Items.Add( new Separator() );
        var commands = new List<( MenuItem Item, string Id )>();
        menu.Opening += ( _, _ ) =>
        {
            copy.IsEnabled = editor.SelectionLength > 0;
            activate();
            foreach ( var ( item, id ) in commands )
            {
                item.IsEnabled = unavailable( id ) is null;
            }
        };
        AddCommands( menu, NavigationCommands( grammar ) );
        var folding = new MenuItem
        {
            Header = UiText.Folding
        };
        menu.Items.Add( folding );
        AddCommands( folding, FoldingCommands );
        menu.Items.Add( new Separator() );
        AddCommands( menu, TransformCommands );
        return menu;

        void AddCommands( ItemsControl parent, ( string Title, string Id )[] entries )
        {
            foreach ( var ( title, id ) in entries )
            {
                var item = new MenuItem
                {
                    Header = title
                };
                item.Click += ( _, _ ) =>
                {
                    activate();
                    execute( id );
                };
                commands.Add( ( item, id ) );
                parent.Items.Add( item );
            }
        }
    }

    /// <summary>Line, matching CSS bracket or XML tag, reference, find and replace navigation for the resource's grammar.</summary>
    private static ( string Title, string Id )[] NavigationCommands( SourceGrammar grammar ) =>
    [
        ( UiText.SourceGoToLineMenu, "source-go-line" ),
        grammar == SourceGrammar.Css ? ( UiText.SourceMatchCssBracketMenu, "source-match-bracket" ) : ( UiText.GoToMatchingXMLTag, "source-match-tag" ),
        ( UiText.SourceOpenReferenceMenu, "source-open-reference" ),
        ( UiText.SourceFindMenu, "source-find" ),
        ( UiText.SourceReplaceMenu, "source-replace" )
    ];

    private static ( string Title, string Id )[] FoldingCommands =>
    [
        ( UiText.SourceToggleFoldMenu, "source-toggle-fold" ),
        ( UiText.CollapseSourceFolds, "source-collapse-folds" ),
        ( UiText.ExpandSourceFolds, "source-expand-folds" )
    ];

    /// <summary>Completion, formatting, cleanup, language, wrapping and rename commands that change the source draft.</summary>
    private static ( string Title, string Id )[] TransformCommands =>
    [
        ( UiText.PasteWithOptions, "paste" ),
        ( FormattingText.ClearInlineFormatting, "clear-formatting" ),
        ( FormattingText.CopyInlineFormatting, "copy-formatting" ),
        ( FormattingText.ApplyCopiedInlineFormatting, "apply-formatting" ),
        ( FormattingText.TypographyCorrections, "typography" ),
        ( FormattingText.InsertNonbreakingSpace, "insert-nbsp" ),
        ( FormattingText.InsertSoftHyphen, "insert-soft-hyphen" ),
        ( UiText.SourceCompleteXhtmlMenu, "source-complete" ),
        ( UiText.SourceFormatAttributesMenu, "format-source" ),
        ( UiText.SourceCleanHtmlMenu, "clean-html" ),
        ( UiText.SourceElementLanguageMenu, "element-language" ),
        ( UiText.SourceDocumentLanguageMenu, "document-language" ),
        ( UiText.SourceWrapMenu, "source-wrap" ),
        ( UiText.SourceUnwrapMenu, "source-unwrap" ),
        ( UiText.SourceRenameMenu, "source-rename" ),
        ( UiText.SourceAttributesMenu, "element-attributes" )
    ];
}
