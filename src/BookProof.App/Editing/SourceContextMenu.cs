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
            Header = SourceEditingText.CopySelectedSource
        };
        var all = new MenuItem
        {
            Header = SourceEditingText.SelectResourceSource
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
            Header = SourceEditingText.Folding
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
        ( SourceEditingText.SourceGoToLineMenu, "source-go-line" ),
        grammar == SourceGrammar.Css ? ( SourceEditingText.SourceMatchCssBracketMenu, "source-match-bracket" ) : ( SourceEditingText.GoToMatchingXMLTag, "source-match-tag" ),
        ( SourceEditingText.SourceOpenReferenceMenu, "source-open-reference" ),
        ( SourceEditingText.SourceFindMenu, "source-find" ),
        ( SourceEditingText.SourceReplaceMenu, "source-replace" )
    ];

    private static ( string Title, string Id )[] FoldingCommands =>
    [
        ( SourceEditingText.SourceToggleFoldMenu, "source-toggle-fold" ),
        ( SourceEditingText.CollapseSourceFolds, "source-collapse-folds" ),
        ( SourceEditingText.ExpandSourceFolds, "source-expand-folds" )
    ];

    /// <summary>Completion, formatting, cleanup, language, wrapping and rename commands that change the source draft.</summary>
    private static ( string Title, string Id )[] TransformCommands =>
    [
        ( ControlsText.PasteWithOptions, "paste" ),
        ( FormattingText.ClearInlineFormatting, "clear-formatting" ),
        ( FormattingText.CopyInlineFormatting, "copy-formatting" ),
        ( FormattingText.ApplyCopiedInlineFormatting, "apply-formatting" ),
        ( FormattingText.TypographyCorrections, "typography" ),
        ( FormattingText.InsertNonbreakingSpace, "insert-nbsp" ),
        ( FormattingText.InsertSoftHyphen, "insert-soft-hyphen" ),
        ( SourceEditingText.SourceCompleteXhtmlMenu, "source-complete" ),
        ( SourceEditingText.SourceFormatAttributesMenu, "format-source" ),
        ( SourceEditingText.SourceCleanHtmlMenu, "clean-html" ),
        ( SourceEditingText.SourceElementLanguageMenu, "element-language" ),
        ( SourceEditingText.SourceDocumentLanguageMenu, "document-language" ),
        ( SourceEditingText.SourceWrapMenu, "source-wrap" ),
        ( SourceEditingText.SourceUnwrapMenu, "source-unwrap" ),
        ( SourceEditingText.SourceRenameMenu, "source-rename" ),
        ( SourceEditingText.SourceAttributesMenu, "element-attributes" )
    ];
}
