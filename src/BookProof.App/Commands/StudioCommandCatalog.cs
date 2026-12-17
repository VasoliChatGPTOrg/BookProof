using System.Globalization;
using System.Runtime.CompilerServices;
using Avalonia.Input;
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

    internal static ImmutableArray<string> EditorContextCommands { get; } =
        [ .. FullStudioModules.Modules.OfType<IEditorCommandSource>().SelectMany( source => source.EditorContextCommands ) ];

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

    private static readonly ShellCommandCatalog Groups = new( UiText.Lookup,
        FullStudioModules.Modules.Any( module => module.Descriptor.Id.Value == "publishing" ) );

    private static CommandShortcut? FormattingShortcut( string id ) =>
        InlineFormattingCommands.Shortcut( id ) is { } key ? ShellCommandCatalog.CommandKey( ( key, false ) ) : null;

    private static CommandShortcut? ChangeShortcut( string id ) => id switch
    {
        ChangeQueueCommands.Previous => new( Key.Up, ShortcutKeys.Alt ),
        ChangeQueueCommands.Next => new( Key.Down, ShortcutKeys.Alt ),
        _ => null
    };

    private static CommandShortcut? SyncShortcut( string id ) =>
        id == SyncCommands.Now ? new( Key.J, ShortcutKeys.Command | ShortcutKeys.Shift ) : null;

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
        .. Groups.Entries( InlineFormattingCommands.Toggles, DocumentSurfacesText.Font, shortcut: FormattingShortcut ),
        .. Groups.Entries( ListCommands.Definitions, ControlsText.Paragraph ),
        .. Groups.Entries( LinkCommands.Editing, UiText.Edit ),
        .. Groups.Entries( ImageCommands.Editing, UiText.Edit ),
        new( "insert-caption", UiText.RibbonInsertCaption, ControlsText.Insert, Icon: "comment" ),
        new( "list-of-figures", UiText.RibbonListOfFigures, UiText.RibbonReferences, Icon: "list" ),
        .. Groups.Entries( ApparatusCommands.Indexes, UiText.RibbonReferences, true ),
        .. ReferenceCommands.Definitions,
        .. Groups.Entries( FindingNavigator.AuditDefinitions, ControlsText.Validation ),
        .. Groups.DraftSelection,
        .. Groups.Entries( ImageCommands.Layout, UiText.Image ),
        .. Groups.Entries( ApparatusCommands.Footnotes, UiText.Edit, true ),
        .. Groups.Entries( MarkerCommands.Pages, UiText.Edit, true ),
        .. Groups.Entries( MarkerCommands.Breaks, ControlsText.Insert, true ),
        .. Groups.Entries( EpubFileCommands.Insert, ControlsText.Insert, true ),
        new( "insert-page-break", UiText.RibbonPageBreak, ControlsText.Insert, Icon: "page-break" ),
        .. Groups.Entries( MarkerCommands.Targets, ControlsText.Insert, true ),
        new( "paste", ControlsText.PasteWithOptions, UiText.Edit, Icon: "paste", RefreshOnContentChange: true ),
        .. Groups.Entries( InlineFormattingCommands.Removal, UiText.Edit ),
        .. Groups.Entries( FontCommands.Definitions, DocumentSurfacesText.Font ),
        .. Groups.Entries( InlineFormattingCommands.Painter, UiText.Edit ),
        .. Groups.Entries( TypographyCommands.Corrections, UiText.Edit ),
        .. Groups.Entries( ProofingScanCommands.Cleanup, ControlsText.Review ),
        .. Groups.Entries( InlineFormattingCommands.Scripts, DocumentSurfacesText.Font ),
        .. Groups.Entries( TypographyCommands.Tools, ProofingText.TypographyGroup ),
        .. Groups.Entries( TypographyCommands.Characters, UiText.Edit ),
        .. TableCommands.Actions.Select( action => new CommandDefinition( action.Id, action.Title, UiText.Table, Icon: "table" ) ),
        .. SourceCommands.Definitions.Select( command => new CommandDefinition( command.Id,
            UiText.Lookup( command.TitleKey ), UiText.Source, EditorShortcut( command.Shortcut ), Icon: command.Icon ) ),
        .. Groups.Entries( SourceLanguageCommands.Selection, ControlsText.Language ),
        .. Groups.Entries( SourceLanguageCommands.Detection, ControlsText.Review, true ),
        .. Groups.Entries( ProofingCorrectionCommands.Exclusions, ControlsText.Review ),
        .. Groups.Entries( ProofingScanCommands.Providers, ControlsText.Review ),
        .. Groups.Entries( ProofingSettingsCommands.Preferences, ControlsText.Review ),
        .. FullStudioModules.Modules.OfType<IStudioCommandModule>().SelectMany( module => module.Definitions ),
        .. Groups.Entries( ProofingSettingsCommands.Files, ProofingText.RibbonDictionaries ),
        .. Groups.Entries( ProofingSettingsCommands.Terms, ControlsText.Review ),
        .. ProofingScanCommands.Combined.Select( command => new CommandDefinition( command.Id,
            UiText.Lookup( command.TitleKey ), ControlsText.Review, Tone: CommandTone.Success, Icon: command.Icon ) ),
        .. Groups.Entries( ProofingCommands.Panel, ControlsText.Review ),
        .. Groups.Entries( ProofingCorrectionCommands.Actions, ControlsText.Review ),
        .. Groups.Entries( ProofingSettingsCommands.Exceptions, ControlsText.Review ),
        .. Groups.Entries( ProofingCommands.Steps, ControlsText.Review ),
        .. Groups.Entries( SourceLanguageCommands.Root, ControlsText.Language ),
        .. Groups.Presets,
        .. DocumentTabCommands.Navigation.Select( command => new CommandDefinition( command.Id,
            UiText.Lookup( command.TitleKey ), UiText.Documents, ShellCommandCatalog.CommandKey( DocumentTabCommands.Shortcut( command.Id ) ), Icon: command.Icon ) ),
        .. Groups.Docking,
        .. Groups.Entries( ValidationReportCommands.Definitions, UiText.EPUB ),
        .. Groups.FileErrors,
        .. Groups.Entries( PdfCommands.Appearance, UiText.PDF ),
        new( "licenses", UiText.LicensesAndThirdPartyNotices, UiText.Help, Icon: "help" ),
        .. Groups.Entries( SourceTransformCommands.Formatting, UiText.EPUB ),
        .. SourceCompletionCommands.Manual.Select( command => new CommandDefinition( command.Id,
            UiText.Lookup( command.TitleKey ), UiText.EPUB, EditorShortcut( SourceCompletionCommands.Shortcut ), Icon: command.Icon ) ),
        .. Groups.Entries( SourceTransformCommands.Tags, UiText.EPUB ),
        .. Groups.Entries( PdfCommands.Verification, UiText.Compare ),
        .. Groups.Entries( PdfCommands.Reference, UiText.PDF ),
        .. Groups.Entries( PdfCommands.Clear, UiText.PDF ),
        .. Groups.Entries( ChangeQueueCommands.Grouping, UiText.Compare ),
        .. Groups.Entries( ComparisonTools.Analysis, UiText.Compare ),
        .. Groups.Entries( SourceTransformCommands.Options, UiText.Source ),
        .. Groups.Entries( DocumentViewCommands.Wrap, UiText.Source ),
        .. Groups.Entries( SourceCompletionCommands.Typing, UiText.Source ),
        .. Groups.Entries( DocumentViewCommands.Preferences, ShellText.View ),
        .. Groups.Entries( DocumentViewCommands.Defaults, ShellText.View ),
        .. Groups.Entries( BookmarkCommands.Definitions, ShellText.View, true ),
        .. Groups.Entries( AnnotationCommands.Creation, ReadingText.RibbonAnnotations, true ),
        .. Groups.Entries( InkCommands.Definitions, ReadingText.RibbonAnnotations ),
        .. Groups.Entries( AnnotationCommands.Selection, ReadingText.RibbonAnnotations, true ),
        .. Groups.Entries( AnnotationDisplayCommands.Visibility, ReadingText.RibbonAnnotations ),
        .. Groups.Entries( AnnotationDisplayCommands.Margins, ReadingText.RibbonAnnotations ),
        .. Groups.Entries( SourcePageCommands.Definitions, ShellText.View ),
        .. Groups.Entries( BookNavigationCommands.History, ShellText.View ),
        .. Groups.Entries( ReadingNavigationCommands.Definitions, ReadingText.RibbonReading ),
        .. Groups.Inspector,
        .. Groups.Columns,
        new( "split-scroll-link", UiText.ToggleCodeAndDesignLinkedScrolling, UiText.Synchronization, Icon: "link" ),
        .. SyncCommands.Alignment.Select( command => new CommandDefinition( command.Id,
            UiText.Lookup( command.TitleKey ), UiText.Synchronization, SyncShortcut( command.Id ), Icon: command.Icon ) ),
        .. Groups.OpenOriginal,
        .. Groups.OpenRevision,
        .. Groups.OpenReference,
        new( "application-menu", ShellText.ApplicationMenu, UiText.File, new( Key.F, ShortcutKeys.Alt ), Icon: "folder" ),
        .. Groups.Entries( ProjectLifecycleCommands.Definitions, UiText.File ),
        .. Groups.Project,
        .. AutomationCommands.Definitions.Select( command => new CommandDefinition( command.Id, UiText.Lookup( command.TitleKey ), UiText.WorkspaceAutomationTitle, Icon: command.Icon ) ),
        .. Groups.Editing,
        new( "maximize-editor", DocumentSurfacesText.MaximizeEditor, UiText.Workspace, Icon: "fit-width" ),
        .. Groups.Entries( DocumentPaneCommands.Definitions, UiText.Workspace ),
        .. Groups.Comparison,
        .. StudioWorkspaces.Definitions,
        .. Groups.TwoSources,
        new( "swap-text-panes", UiText.SwapTextPanes, UiText.Compare, Icon: "sync", RefreshOnContentChange: true ),
        .. ReferenceSourceCommands.Definitions.Select( command => new CommandDefinition( command.Id, UiText.Lookup( command.TitleKey ), UiText.Compare, Icon: "layers" ) ),
        .. Groups.ThreeSources,
        .. Groups.Entries( ComparisonTools.Appearance, UiText.Compare ),
        .. Groups.Entries( DocumentViewCommands.Editors, ShellText.View ),
        .. Groups.Entries( DocumentFlowCommands.Layout, ShellText.View ),
        .. Groups.Entries( ComparisonCommands.Normalization, UiText.Compare ),
        .. Groups.Entries( ComparisonCommands.Content, UiText.Compare ),
        .. ChangeQueueCommands.Navigation.Select( command => new CommandDefinition( command.Id,
            UiText.Lookup( command.TitleKey ), UiText.Compare, ChangeShortcut( command.Id ), Tone: CommandTone.Accent, Icon: command.Icon ) ),
        .. Groups.Entries( ChangeQueueCommands.Skipping, UiText.Compare ),
        .. Groups.Entries( PdfCommands.Sources, UiText.Compare ),
        .. Groups.RemoveSources,
        .. Groups.Entries( ComparisonCommands.Differences, UiText.Compare ),
        .. Groups.Entries( ReviewCommands.Selection, UiText.Compare ),
        .. Groups.Entries( ComparisonTools.Reports, UiText.Compare ),
        .. Groups.Entries( ApparatusCommands.Removal, UiText.Footnote, true ),
        .. Groups.Entries( ApparatusCommands.Numbering, UiText.Footnote ),
        .. Groups.Entries( ContentsCommands.Pages, UiText.EPUB, true ),
        .. Groups.Entries( PackageCommands.Assets, UiText.EPUB ),
        new( "rename-book-design", UiText.RibbonRenameBookDesign, UiText.Design, Icon: "edit" ),
        new( "export-book-design", UiText.RibbonExportBookDesign, UiText.Design, Icon: "upload" ),
        new( "import-book-design", FormattingText.RibbonImportBookDesign, UiText.Design, Icon: "download" ),
        new( "table-from-clipboard", RichContentText.RibbonTableFromClipboard, ControlsText.Insert, Icon: "table", RefreshOnContentChange: true ),
        .. Groups.Entries( ApparatusCommands.Endnotes, ControlsText.Insert, true ),
        .. Groups.Entries( BookNavigationCommands.References, UiText.RibbonReferences, true ),
        .. Groups.Entries( LinkCommands.References, ControlsText.Insert ),
        .. Groups.Entries( ApparatusCommands.Entries, ControlsText.Insert, true ),
        new( "book-colors", FormattingText.RibbonApplyBookColors, UiText.Design, Icon: "text-color" ),
        new( "use-design-colors", FormattingText.RibbonUseDesignColors, UiText.Design, Icon: "restore" ),
        new( "custom-book-colors", UiText.RibbonCustomizeBookColors, UiText.Design, Icon: "edit" ),
        new( "restore-book-design", UiText.RibbonRestoreOriginalBookDesign, UiText.Design, Icon: "restore" ),
        .. Groups.Entries( ChangeQueueCommands.Reset, UiText.Compare ),
        .. ReviewCommands.Acceptance.Select( command => new CommandDefinition( command.Id,
            UiText.Lookup( command.TitleKey ), UiText.Compare, Tone: CommandTone.Success, Icon: command.Icon ) ),
        .. Groups.Entries( ReviewCommands.Corrections, UiText.Compare ),
        .. Groups.DraftHistory,
        new( "history", ShellText.History, UiText.Edit, Icon: "history" ),
        .. Groups.DraftList,
        .. Groups.DraftCommit,
        .. Groups.DraftReset,
        new( "validation", UiText.ValidateCommittedRevision, UiText.EPUB, Tone: CommandTone.Success, Icon: "validation" ),
        new( "validation-profile", UiText.EditValidationProfile, UiText.EPUB, Icon: "settings" ),
        .. ProblemNavigationCommands.Definitions.Select( command => new CommandDefinition( command.Id,
            UiText.Lookup( command.TitleKey ), UiText.EPUB, ProblemShortcut( command.Id ), Icon: command.Icon ) ),
        .. ProblemFilterCommands.Severities.Select( command => new CommandDefinition( command.Id, UiText.Lookup( command.TitleKey ), ControlsText.Validation, Icon: command.Icon ) ),
        .. ValidationCategoryMenu.Definitions(),
        .. ValidationRunCommands.Definitions.Select( command => new CommandDefinition( command.Id, UiText.Lookup( command.TitleKey ), ControlsText.Validation, Icon: command.Icon ) ),
        new( "replace-resource", UiText.ReplaceTheSelectedImageOrFont, UiText.EPUB, Icon: "replace" ),
        .. Groups.Entries( PackageCommands.Description, UiText.EPUB ),
        .. Groups.Entries( ContentsCommands.Editing, UiText.EPUB, true ),
        .. Groups.Entries( ContentsCommands.Structure, UiText.EPUB ),
        .. Groups.Entries( ContentsCommands.Generation, UiText.EPUB, true ),
        new( "element-attributes", UiText.EditAttributesOfTheSelectedElement, UiText.EPUB, Icon: "code" ),
        .. Groups.Entries( EpubFileCommands.Files, UiText.EPUB ),
        .. Groups.Entries( StyleCommands.Editing, FormattingText.Styles ),
        new( "paragraph-properties", FormattingText.DirectParagraphFormatting, ControlsText.Paragraph, Icon: "settings" ),
        .. Groups.Entries( StyleCommands.Library, FormattingText.Styles ),
        .. Groups.Entries( SourceCompletionCommands.Styles, UiText.EPUB, true ),
        .. Groups.Navigation,
        .. Groups.Entries( BookNavigationCommands.BookPanel, ShellText.Panels ),
        .. Groups.Entries( BookNavigationCommands.NotesPanel, UiText.RibbonReferences ),
        .. Groups.Entries( DocumentTabCommands.Pinning, UiText.Workspace ),
        .. WorkspaceManagementMenu.Definitions( UiText.Workspace ),
        .. Groups.PanelActions,
        .. Groups.Entries( PdfCommands.Pages, UiText.PDF ),
        .. Groups.Entries( SyncCommands.Scrolling, ReviewText.Sync ),
        .. Groups.Entries( PdfCommands.Tools, UiText.PDF ),
        .. Groups.Entries( PdfCommands.RemoveAnchors, UiText.PDF ),
    ];

    internal static CommandDefinition? Find( string id ) => Definitions.FirstOrDefault( definition => definition.Id == id );

    /// <summary>
    /// Ribbon, header and inspector controls placed for features that are not implemented yet. Startup verification
    /// rejects any other placement without a handler and requires removing an ID here once its feature registers one.
    /// </summary>
    internal static readonly ImmutableHashSet<string> PendingPlacements = [];
}
