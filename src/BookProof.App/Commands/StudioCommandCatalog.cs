using System.Globalization;
using System.Runtime.CompilerServices;
using Avalonia.Input;
using Vipl.BookProof.Findings.Localization;
using Vipl.BookProof.Formatting.Localization;
using Vipl.BookProof.Proofing.Localization;
using Vipl.BookProof.Synchronization;
using Vipl.BookProof.Findings.Navigation;
using Vipl.BookProof.Modules;
using Vipl.BookProof.Review;
using Vipl.BookProof.Ribbon;
using Vipl.BookProof.Shell;
using Vipl.BookProof.Workspaces.Compare;

namespace Vipl.BookProof.App.Commands;

internal static class StudioCommandCatalog
{
    private static readonly ConditionalWeakTable<CultureInfo, CommandDefinition[]> Catalogs = new();
    private static readonly ImmutableArray<( StudioCommandSurface Surface, string Id )> ModulePlacements =
        [ .. FullStudioModules.Modules.OfType<IStudioCommandModule>().SelectMany( module => module.Placements ) ];

    internal static CommandDefinition[] Definitions => Catalogs.GetValue( CultureInfo.CurrentUICulture, _ => CreateDefinitions() );

    internal static IEnumerable<CommandDefinition> On( StudioCommandSurface surface ) =>
        ModulePlacements.Where( placement => placement.Surface == surface )
            .Select( placement => Definitions.Single( definition => definition.Id == placement.Id ) );

    internal static void VerifyModuleCatalog( IReadOnlyList<CommandDefinition> definitions ) => VerifyModuleCatalog( definitions, ModulePlacements );

    /// <summary>Validates command definitions and contributed placements before any workspace creates controls.</summary>
    internal static void VerifyModuleCatalog( IReadOnlyList<CommandDefinition> definitions, IEnumerable<( StudioCommandSurface Surface, string Id )> placements )
    {
        CommandRouter.VerifyDefinitions( definitions );
        CommandCatalog.VerifyPlacements( definitions, placements );
    }

    private static IEnumerable<CommandDefinition> FeatureEntries( ImmutableArray<( string Id, string TitleKey, string Icon )> entries, string category,
        bool refreshOnContentChange = false ) =>
        entries.Select( entry => new CommandDefinition( entry.Id, UiText.Lookup( entry.TitleKey ), category, Icon: entry.Icon, RefreshOnContentChange: refreshOnContentChange ) );

    private static IEnumerable<CommandDefinition> FeatureEntries( ImmutableArray<( string Id, string TitleKey )> entries, string category ) =>
        entries.Select( entry => new CommandDefinition( entry.Id, UiText.Lookup( entry.TitleKey ), category ) );

    private static IEnumerable<CommandDefinition> FileEntries( ImmutableArray<( string Id, string TitleKey, string Icon )> entries,
        string category, CommandTone tone = CommandTone.Neutral ) =>
        entries
#if !BOOKPROOF_PUBLISHING
            .Where( entry => entry.Id != ProjectFileCommands.Readiness )
#endif
            .Select( entry => new CommandDefinition( entry.Id,
                UiText.Lookup( entry.TitleKey ),
                category,
                ProjectFileCommands.Shortcut( entry.Id ) is { } key ? new( Enum.Parse<Key>( key.ToString() ), ShortcutKeys.Command ) : null,
                tone,
                entry.Icon ) );

    private static IEnumerable<CommandDefinition> FormatEntries( ImmutableArray<( string Id, string TitleKey, string Icon )> entries, string category ) =>
        ShortcutEntries( entries, category, id => InlineFormattingCommands.Shortcut( id ) is { } key ? CommandKey( ( key, false ) ) : null );

    private static IEnumerable<CommandDefinition> ShortcutEntries( ImmutableArray<( string Id, string TitleKey, string Icon )> entries,
        string category,
        Func<string, CommandShortcut?> shortcut ) =>
        entries.Select( entry => new CommandDefinition( entry.Id, UiText.Lookup( entry.TitleKey ), category, shortcut( entry.Id ), Icon: entry.Icon ) );

    private static IEnumerable<CommandDefinition> PanelEntries( ImmutableArray<PanelCommand> entries, string category ) =>
        entries.Select( entry => new CommandDefinition( entry.Id, UiText.Lookup( entry.TitleKey ), category, PanelShortcut( entry ), Icon: entry.Icon ) );

    private static CommandShortcut? PanelShortcut( PanelCommand entry )
    {
        if ( entry.Key is not { } key )
            return null;
        var native = Enum.Parse<Key>( key.ToString() );
        return entry.ExplorerOnly ? new( native, Scope: ShortcutScope.Explorer ) : new( native, ShortcutKeys.Command );
    }

    private static CommandShortcut? ChangeShortcut( string id ) => id switch
    {
        ChangeQueueCommands.Previous => new( Key.Up, ShortcutKeys.Alt ),
        ChangeQueueCommands.Next => new( Key.Down, ShortcutKeys.Alt ),
        _ => null
    };

    private static CommandShortcut? SyncShortcut( string id ) =>
        id == SyncCommands.Now ? new( Key.J, ShortcutKeys.Command | ShortcutKeys.Shift ) : null;

    private static IEnumerable<CommandDefinition> DraftEntries( ImmutableArray<( string Id, string TitleKey, string Icon )> entries,
        string category ) => ShortcutEntries( entries, category, id => CommandKey( DraftCommands.Shortcut( id ) ) );

    private static CommandShortcut TabShortcut( string id ) => CommandKey( DocumentTabCommands.Shortcut( id ) );

    private static CommandShortcut CommandKey( ( ConsoleKey Key, bool Shift ) shortcut )
    {
        var ( key, shift ) = shortcut;
        var modifiers = shift ? ShortcutKeys.Command | ShortcutKeys.Shift : ShortcutKeys.Command;
        return new( Enum.Parse<Key>( key.ToString() ), modifiers );
    }

    private static CommandShortcut? EditorShortcut( SourceShortcut? shortcut )
    {
        if ( shortcut is null )
            return null;
        var modifiers = shortcut.Command ? ShortcutKeys.Command : ShortcutKeys.None;
        if ( shortcut.Shift )
        {
            modifiers |= ShortcutKeys.Shift;
        }
        var key = shortcut.Key == ConsoleKey.Spacebar ? Key.Space : Enum.Parse<Key>( shortcut.Key.ToString() );
        return new( key, modifiers, ShortcutScope.Source );
    }

    private static CommandShortcut ProblemShortcut( string id ) => new( Key.F8, id == ProblemNavigationCommands.Previous ? ShortcutKeys.Shift : ShortcutKeys.None );

    private static CommandDefinition[] CreateDefinitions() => [
        .. FormatEntries( InlineFormattingCommands.Toggles, DocumentSurfacesText.Font ),
        .. FeatureEntries( ListCommands.Definitions, ControlsText.Paragraph ),
        .. FeatureEntries( LinkCommands.Editing, UiText.Edit ),
        .. FeatureEntries( ImageCommands.Editing, UiText.Edit ),
        new( "insert-caption", UiText.RibbonInsertCaption, ControlsText.Insert, Icon: "comment" ),
        new( "list-of-figures", UiText.RibbonListOfFigures, UiText.RibbonReferences, Icon: "list" ),
        .. FeatureEntries( ApparatusCommands.Indexes, UiText.RibbonReferences, true ),
        .. ReferenceCommands.Definitions,
        new( "accessibility-audit", FindingsText.RibbonAccessibilityAudit, ControlsText.Validation, Icon: "eye" ),
        .. FeatureEntries( DraftCommands.Selection, UiText.EPUB, true ),
        .. FeatureEntries( ImageCommands.Layout, UiText.Image ),
        .. FeatureEntries( ApparatusCommands.Footnotes, UiText.Edit, true ),
        .. FeatureEntries( MarkerCommands.Pages, UiText.Edit, true ),
        .. FeatureEntries( MarkerCommands.Breaks, ControlsText.Insert, true ),
        .. FeatureEntries( EpubFileCommands.Insert, ControlsText.Insert, true ),
        new( "insert-page-break", UiText.RibbonPageBreak, ControlsText.Insert, Icon: "page-break" ),
        .. FeatureEntries( MarkerCommands.Targets, ControlsText.Insert, true ),
        new( "paste", ControlsText.PasteWithOptions, UiText.Edit, Icon: "paste", RefreshOnContentChange: true ),
        .. FeatureEntries( InlineFormattingCommands.Removal, UiText.Edit ),
        new( "font-size-increase", UiText.RibbonIncreaseFontSize, DocumentSurfacesText.Font, Icon: "font-size-increase" ),
        new( "font-size-decrease", UiText.RibbonDecreaseFontSize, DocumentSurfacesText.Font, Icon: "font-size-decrease" ),
        new( "small-caps", UiText.RibbonSmallCaps, DocumentSurfacesText.Font, Icon: "change-case" ),
        .. FeatureEntries( InlineFormattingCommands.Painter, UiText.Edit ),
        .. FeatureEntries( TypographyCommands.Corrections, UiText.Edit ),
        .. FeatureEntries( ProofingScanCommands.Cleanup, ControlsText.Review ),
        .. FeatureEntries( InlineFormattingCommands.Scripts, DocumentSurfacesText.Font ),
        .. FeatureEntries( TypographyCommands.Tools, ProofingText.TypographyGroup ),
        .. FeatureEntries( TypographyCommands.Characters, UiText.Edit ),
        .. TableEditingCommands.Definitions,
        .. SourceCommands.Definitions.Select( command => new CommandDefinition( command.Id,
            UiText.Lookup( command.TitleKey ), UiText.Source, EditorShortcut( command.Shortcut ), Icon: command.Icon ) ),
        .. FeatureEntries( SourceLanguageCommands.Selection, ControlsText.Language ),
        .. FeatureEntries( SourceLanguageCommands.Detection, ControlsText.Review, true ),
        .. FeatureEntries( ProofingCorrectionCommands.Exclusions, ControlsText.Review ),
        .. FeatureEntries( ProofingScanCommands.Providers, ControlsText.Review ),
        .. FeatureEntries( ProofingSettingsCommands.Preferences, ControlsText.Review ),
        .. FullStudioModules.Modules.OfType<IStudioCommandModule>().SelectMany( module => module.Definitions ),
        .. FeatureEntries( ProofingSettingsCommands.Files, ProofingText.RibbonDictionaries ),
        .. FeatureEntries( ProofingSettingsCommands.Terms, ControlsText.Review ),
        .. ProofingScanCommands.Combined.Select( command => new CommandDefinition( command.Id,
            UiText.Lookup( command.TitleKey ), ControlsText.Review, Tone: CommandTone.Success, Icon: command.Icon ) ),
        .. FeatureEntries( ProofingCommands.Panel, ControlsText.Review ),
        .. FeatureEntries( ProofingCorrectionCommands.Actions, ControlsText.Review ),
        .. FeatureEntries( ProofingSettingsCommands.Exceptions, ControlsText.Review ),
        .. FeatureEntries( ProofingCommands.Steps, ControlsText.Review ),
        .. FeatureEntries( SourceLanguageCommands.Root, ControlsText.Language ),
        .. FeatureEntries( LayoutCommands.Presets, UiText.Workspace ),
        .. DocumentTabCommands.Navigation.Select( command => new CommandDefinition( command.Id,
            UiText.Lookup( command.TitleKey ), UiText.Documents, TabShortcut( command.Id ), Icon: command.Icon ) ),
        .. PanelEntries( PanelLayoutCommands.Docking, ShellText.Panels ),
        .. FeatureEntries( ValidationReportCommands.Definitions, UiText.EPUB ),
        .. FileEntries( ProjectFileCommands.Errors, ControlsText.Validation ),
        .. FeatureEntries( PdfCommands.Appearance, UiText.PDF ),
        new( "licenses", UiText.LicensesAndThirdPartyNotices, UiText.Help, Icon: "help" ),
        .. FeatureEntries( SourceTransformCommands.Formatting, UiText.EPUB ),
        .. SourceCompletionCommands.Manual.Select( command => new CommandDefinition( command.Id,
            UiText.Lookup( command.TitleKey ), UiText.EPUB, EditorShortcut( SourceCompletionCommands.Shortcut ), Icon: command.Icon ) ),
        .. FeatureEntries( SourceTransformCommands.Tags, UiText.EPUB ),
        .. FeatureEntries( PdfCommands.Verification, UiText.Compare ),
        .. FeatureEntries( PdfCommands.Reference, UiText.PDF ),
        .. FeatureEntries( PdfCommands.Clear, UiText.PDF ),
        .. FeatureEntries( ChangeQueueCommands.Grouping, UiText.Compare ),
        .. FeatureEntries( ComparisonTools.Analysis, UiText.Compare ),
        .. FeatureEntries( SourceTransformCommands.Options, UiText.Source ),
        .. FeatureEntries( DocumentViewCommands.Wrap, UiText.Source ),
        .. FeatureEntries( SourceCompletionCommands.Typing, UiText.Source ),
        .. FeatureEntries( DocumentViewCommands.Preferences, ShellText.View ),
        .. FeatureEntries( DocumentViewCommands.Defaults, ShellText.View ),
        .. FeatureEntries( BookmarkCommands.Definitions, ShellText.View, true ),
        .. FeatureEntries( AnnotationCommands.Creation, ReadingText.RibbonAnnotations, true ),
        new( "ink-pen", ReadingText.InkPenCommandTitle, ReadingText.RibbonAnnotations, Icon: "edit" ),
        new( "ink-pencil", ReadingText.InkPencilCommandTitle, ReadingText.RibbonAnnotations, Icon: "edit" ),
        new( "ink-marker", ReadingText.InkMarkerCommandTitle, ReadingText.RibbonAnnotations, Icon: "text-color" ),
        new( "ink-eraser", ReadingText.InkEraserCommandTitle, ReadingText.RibbonAnnotations, Icon: "trash" ),
        .. FeatureEntries( AnnotationCommands.Selection, ReadingText.RibbonAnnotations, true ),
        .. FeatureEntries( AnnotationDisplayCommands.Visibility, ReadingText.RibbonAnnotations ),
        .. FeatureEntries( AnnotationDisplayCommands.Margins, ReadingText.RibbonAnnotations ),
        new( "source-page-previous", ReadingText.PreviousSourcePage, ShellText.View, Icon: "previous" ),
        new( "source-page-next", ReadingText.NextSourcePage, ShellText.View, Icon: "next" ),
        new( "source-page-go", ReadingText.GoToSourcePage, ShellText.View, Icon: "page-anchor" ),
        new( "contents-back", ReadingText.ContentsBack, ShellText.View, Icon: "previous" ),
        new( "contents-forward", ReadingText.ContentsForward, ShellText.View, Icon: "next" ),
        new( "reading-clean", ReadingText.RibbonCleanScreen, ReadingText.RibbonReading, Icon: "fit-width" ),
        .. FeatureEntries( ReadingNavigationCommands.Definitions, ReadingText.RibbonReading ),
        .. PanelEntries( PanelLayoutCommands.Inspector, ShellText.Panels ),
        .. PanelEntries( PanelLayoutCommands.Columns, UiText.Workspace ),
        new( "split-scroll-link", UiText.ToggleCodeAndDesignLinkedScrolling, UiText.Synchronization, Icon: "link" ),
        .. SyncCommands.Alignment.Select( command => new CommandDefinition( command.Id,
            UiText.Lookup( command.TitleKey ), UiText.Synchronization, SyncShortcut( command.Id ), Icon: command.Icon ) ),
        .. FileEntries( ProjectFileCommands.Before, UiText.Compare ),
        .. FileEntries( ProjectFileCommands.After, UiText.File, CommandTone.Accent ),
        .. FileEntries( ProjectFileCommands.Reference, UiText.Compare, CommandTone.Danger ),
        new( "application-menu", UiText.ApplicationMenu, UiText.File, new( Key.F, ShortcutKeys.Alt ), Icon: "folder" ),
        new( "new-project", ShellText.NewProject, UiText.File, Icon: "plus" ),
        new( "close-project", ShellText.CloseProject, UiText.File, Icon: "close" ),
        new( "save-project-as", ShellText.SaveProjectAs, UiText.File, Icon: "save" ),
        new( "revert-project", ShellText.RevertProject, UiText.File, Icon: "restore" ),
        new( "project-properties", ShellText.ProjectProperties, UiText.File, Icon: "metadata" ),
        .. FileEntries( ProjectFileCommands.Project, UiText.File ),
        .. AutomationCommands.Definitions.Select( command => new CommandDefinition( command.Id, UiText.Lookup( command.TitleKey ), UiText.WorkspaceAutomationTitle, Icon: command.Icon ) ),
        .. FeatureEntries( LayoutCommands.Editing, UiText.Workspace ),
        new( "maximize-editor", DocumentSurfacesText.MaximizeEditor, UiText.Workspace, Icon: "fit-width" ),
        new( "split-document-right", DocumentSurfacesText.SplitRight, UiText.Workspace, Icon: "split" ),
        new( "split-document-down", DocumentSurfacesText.SplitDown, UiText.Workspace, Icon: "split" ),
        new( "close-document-split", DocumentSurfacesText.CloseSecondView, UiText.Workspace, Icon: "close" ),
        new( "float-document", DocumentSurfacesText.FloatDocument, UiText.Workspace, Icon: "document" ),
        new( "redock-document", UiText.RedockDocument, UiText.Workspace, Icon: "dock" ),
        .. FeatureEntries( LayoutCommands.Comparison, UiText.Workspace ),
        .. StudioWorkspaces.Definitions,
        .. FeatureEntries( LayoutCommands.TwoSources, UiText.Compare ),
        new( "swap-text-panes", UiText.SwapTextPanes, UiText.Compare, Icon: "sync", RefreshOnContentChange: true ),
        .. ReferenceSourceCommands.Definitions.Select( command => new CommandDefinition( command.Id, UiText.Lookup( command.TitleKey ), UiText.Compare, Icon: "layers" ) ),
        .. FeatureEntries( LayoutCommands.ThreeSources, UiText.Compare ),
        .. FeatureEntries( ComparisonTools.Appearance, UiText.Compare ),
        .. FeatureEntries( DocumentViewCommands.Editors, ShellText.View ),
        .. FeatureEntries( DocumentFlowCommands.Layout, ShellText.View ),
        .. FeatureEntries( ComparisonCommands.Normalization, UiText.Compare ),
        .. FeatureEntries( ComparisonCommands.Content, UiText.Compare ),
        .. ChangeQueueCommands.Navigation.Select( command => new CommandDefinition( command.Id,
            UiText.Lookup( command.TitleKey ), UiText.Compare, ChangeShortcut( command.Id ), Tone: CommandTone.Accent, Icon: command.Icon ) ),
        .. FeatureEntries( ChangeQueueCommands.Skipping, UiText.Compare ),
        .. FeatureEntries( PdfCommands.Sources, UiText.Compare ),
        .. FileEntries( ProjectFileCommands.Remove, UiText.Compare ),
        .. FeatureEntries( ComparisonCommands.Differences, UiText.Compare ),
        .. FeatureEntries( ReviewCommands.Selection, UiText.Compare ),
        .. FeatureEntries( ComparisonTools.Reports, UiText.Compare ),
        .. FeatureEntries( ApparatusCommands.Removal, UiText.Footnote, true ),
        .. FeatureEntries( ApparatusCommands.Numbering, UiText.Footnote ),
        .. FeatureEntries( ContentsCommands.Pages, UiText.EPUB, true ),
        .. FeatureEntries( PackageCommands.Assets, UiText.EPUB ),
        new( "rename-book-design", UiText.RibbonRenameBookDesign, UiText.Design, Icon: "edit" ),
        new( "export-book-design", UiText.RibbonExportBookDesign, UiText.Design, Icon: "upload" ),
        new( "import-book-design", FormattingText.RibbonImportBookDesign, UiText.Design, Icon: "download" ),
        new( "table-from-clipboard", RichContentText.RibbonTableFromClipboard, ControlsText.Insert, Icon: "table", RefreshOnContentChange: true ),
        .. FeatureEntries( ApparatusCommands.Endnotes, ControlsText.Insert, true ),
        new( "next-note", UiText.RibbonNextNote, UiText.RibbonReferences, Icon: "next", RefreshOnContentChange: true ),
        new( "previous-note", UiText.RibbonPreviousNote, UiText.RibbonReferences, Icon: "previous", RefreshOnContentChange: true ),
        .. FeatureEntries( LinkCommands.References, ControlsText.Insert ),
        .. FeatureEntries( ApparatusCommands.Entries, ControlsText.Insert, true ),
        new( "book-colors", FormattingText.RibbonApplyBookColors, UiText.Design, Icon: "text-color" ),
        new( "use-design-colors", FormattingText.RibbonUseDesignColors, UiText.Design, Icon: "restore" ),
        new( "custom-book-colors", UiText.RibbonCustomizeBookColors, UiText.Design, Icon: "edit" ),
        new( "restore-book-design", UiText.RibbonRestoreOriginalBookDesign, UiText.Design, Icon: "restore" ),
        .. FeatureEntries( ChangeQueueCommands.Reset, UiText.Compare ),
        .. ReviewCommands.Acceptance.Select( command => new CommandDefinition( command.Id,
            UiText.Lookup( command.TitleKey ), UiText.Compare, Tone: CommandTone.Success, Icon: command.Icon ) ),
        .. FeatureEntries( ReviewCommands.Corrections, UiText.Compare ),
        .. DraftEntries( DraftCommands.History, UiText.Edit ),
        new( "history", ShellText.History, UiText.Edit, Icon: "history" ),
        .. FeatureEntries( DraftCommands.List, UiText.Source ),
        .. DraftEntries( DraftCommands.Commit, UiText.EPUB ),
        .. FeatureEntries( DraftCommands.Reset, UiText.EPUB, true ),
        new( "validation", UiText.ValidateCommittedRevision, UiText.EPUB, Tone: CommandTone.Success, Icon: "validation" ),
        new( "validation-profile", UiText.EditValidationProfile, UiText.EPUB, Icon: "settings" ),
        .. ProblemNavigationCommands.Definitions.Select( command => new CommandDefinition( command.Id,
            UiText.Lookup( command.TitleKey ), UiText.EPUB, ProblemShortcut( command.Id ), Icon: command.Icon ) ),
        .. ProblemFilterCommands.Severities.Select( command => new CommandDefinition( command.Id, UiText.Lookup( command.TitleKey ), ControlsText.Validation, Icon: command.Icon ) ),
        .. ValidationCategoryMenu.Definitions(),
        .. ValidationRunCommands.Definitions.Select( command => new CommandDefinition( command.Id, UiText.Lookup( command.TitleKey ), ControlsText.Validation, Icon: command.Icon ) ),
        new( "replace-resource", UiText.ReplaceTheSelectedImageOrFont, UiText.EPUB, Icon: "replace" ),
        .. FeatureEntries( PackageCommands.Description, UiText.EPUB ),
        .. FeatureEntries( ContentsCommands.Editing, UiText.EPUB, true ),
        .. FeatureEntries( ContentsCommands.Structure, UiText.EPUB ),
        .. FeatureEntries( ContentsCommands.Generation, UiText.EPUB, true ),
        new( "element-attributes", UiText.EditAttributesOfTheSelectedElement, UiText.EPUB, Icon: "code" ),
        .. FeatureEntries( EpubFileCommands.Files, UiText.EPUB ),
        .. FeatureEntries( StyleCommands.Editing, FormattingText.Styles ),
        new( "paragraph-properties", FormattingText.DirectParagraphFormatting, ControlsText.Paragraph, Icon: "settings" ),
        .. FeatureEntries( StyleCommands.Library, FormattingText.Styles ),
        .. FeatureEntries( SourceCompletionCommands.Styles, UiText.EPUB, true ),
        .. PanelEntries( PanelFocusCommands.Navigation, ShellText.Panels ),
        new( "book-contents", UiText.ShowBookContents, ShellText.Panels, Icon: "tree" ),
        new( "show-notes", UiText.RibbonShowNotes, UiText.RibbonReferences, Icon: "list" ),
        .. FeatureEntries( DocumentTabCommands.Pinning, UiText.Workspace ),
        new( "layout-save-as", UiText.SaveCurrentLayoutCommand, UiText.Workspace, Icon: "save" ),
        new( "layout-manage", UiText.ManageLayoutsCommand, UiText.Workspace, Icon: "settings" ),
        new( "workspace-customize", UiText.CustomizeRibbonCommand, UiText.Workspace, Icon: "panels" ),
        new( "workspace-import", UiText.ImportWorkspaceCommand, UiText.Workspace, Icon: "open" ),
        new( "workspace-export", UiText.ExportWorkspaceCommand, UiText.Workspace, Icon: "save" ),
        .. PanelEntries( PanelLayoutCommands.Outline, ShellText.Panels ),
        .. PanelEntries( PanelFocusCommands.Tools, ShellText.Panels ),
        .. PanelEntries( PanelLayoutCommands.Panels, ShellText.Panels ),
        new( "theme-light", UiText.LightTheme, ShellText.Appearance, Icon: "light" ),
        new( "theme-dark", UiText.DarkTheme, ShellText.Appearance, Icon: "dark" ),
        new( "theme-graphite", UiText.Graphite, ShellText.Appearance, Icon: "dark" ),
        new( "theme-warm-light", UiText.WarmLight, ShellText.Appearance, Icon: "light" ),
        new( "theme-system", UiText.SystemTheme, ShellText.Appearance, Icon: "system-theme" ),
        new( "paper-theme", UiText.ToggleDarkDocumentPaper, ShellText.Appearance ),
        new( "interface-language-system", UiText.SystemInterfaceLanguage, ShellText.InterfaceLanguageTitle ),
        new( "interface-language-english", UiText.EnglishInterfaceLanguage, ShellText.InterfaceLanguageTitle ),
        new( "interface-language-serbian", UiText.SerbianInterfaceLanguage, ShellText.InterfaceLanguageTitle ),
        new( "interface-language-serbian-cyrillic", UiText.SerbianCyrillicInterfaceLanguage, ShellText.InterfaceLanguageTitle ),
        .. PanelEntries( PanelLayoutCommands.Ribbon, ShellText.View ),
        .. FeatureEntries( PdfCommands.Pages, UiText.PDF ),
        .. FeatureEntries( SyncCommands.Scrolling, ReviewText.Sync ),
        .. FeatureEntries( PdfCommands.Tools, UiText.PDF ),
        .. FeatureEntries( PdfCommands.RemoveAnchors, UiText.PDF ),
    ];

    /// <summary>The emphasis of every control placed for a command; commands outside the catalog are neutral.</summary>
    internal static CommandTone ToneOf( string id ) => Definitions.FirstOrDefault( definition => definition.Id == id )?.Tone ?? CommandTone.Neutral;

    /// <summary>
    /// Ribbon, header and inspector controls placed for features that are not implemented yet. Startup verification
    /// rejects any other placement without a handler and requires removing an ID here once its feature registers one.
    /// </summary>
    internal static readonly ImmutableHashSet<string> PendingPlacements = [];
}
