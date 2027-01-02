using System.Globalization;
using System.Runtime.CompilerServices;
using Avalonia.Input;
using Vipl.BookProof.Findings.Navigation;
using Vipl.BookProof.Formatting.Localization;
using Vipl.BookProof.Modules;
using Vipl.BookProof.Proofing.Localization;
using Vipl.BookProof.Ribbon;
using Vipl.BookProof.Ribbon.Workspaces;
using Vipl.BookProof.Shell;
using Vipl.BookProof.Synchronization;
using Vipl.BookProof.Synchronization.Localization;
using Vipl.BookProof.Workspaces.Compare;

namespace Vipl.BookProof.App.Commands;

internal static class StudioCommandCatalog
{
    private static readonly ConditionalWeakTable<CultureInfo, CommandDefinition[]> Catalogs = new();
    private static readonly ImmutableArray<IStudioCommandModule> CommandModules = [ .. FullStudioModules.Modules.OfType<IStudioCommandModule>() ];
    private static readonly ImmutableArray<( StudioCommandSurface Surface, string Id )> ModulePlacements =
        [ .. CommandModules.SelectMany( module => module.Placements ) ];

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
        .. Groups.Entries( LinkCommands.Editing, ShellText.Edit ),
        .. Groups.Entries( ImageCommands.Editing, ShellText.Edit ),
        .. Groups.Entries( TableCommands.Captions, ControlsText.Insert ),
        .. Groups.Entries( TableCommands.Figures, RibbonText.RibbonReferences ),
        .. Groups.Entries( ApparatusCommands.Indexes, RibbonText.RibbonReferences ),
        .. ReferenceCommands.Definitions,
        .. Groups.Entries( FindingNavigator.AuditDefinitions, ControlsText.Validation ),
        .. Groups.DraftSelection,
        .. Groups.Entries( [ .. ImageCommands.Selected.Select( entry => ( entry.Id, entry.TitleKey, entry.Icon ) ) ], RibbonText.Image ),
        .. Groups.Entries( ImageCommands.Layout, RibbonText.Image ),
        new( ImageCommands.Remove, RichContentText.RibbonRemoveImage, RibbonText.Image, Icon: "trash" ),
        .. Groups.Entries( TableCommands.Selected, RibbonText.Table ),
        new( TableCommands.Delete, RichContentText.RibbonDeleteTable, RibbonText.Table, Icon: "trash" ),
        .. Groups.Entries( LinkCommands.Selected, RibbonText.Link ),
        new( LinkCommands.Remove, RichContentText.RemoveLink, RibbonText.Link, Icon: "trash" ),
        new( "open-link-target", RibbonText.RibbonOpenTarget, RibbonText.Link, Icon: "export-epub" ),
        new( "footnote-go-reference", RibbonText.RibbonGoToReference, RibbonText.Footnote, Icon: "link" ),
        .. Groups.Entries( ApparatusCommands.Selected, RibbonText.Footnote ),
        .. Groups.Entries( ApparatusCommands.Footnotes, ShellText.Edit ),
        .. Groups.Entries( MarkerCommands.Pages, ShellText.Edit ),
        .. Groups.Entries( MarkerCommands.Breaks, ControlsText.Insert ),
        .. Groups.Entries( EpubFileCommands.Insert, ControlsText.Insert, true ),
        .. Groups.Entries( ParagraphPropertyWorkflows.Breaks, ControlsText.Insert ),
        .. Groups.Entries( MarkerCommands.Targets, ControlsText.Insert ),
        .. Groups.Entries( SourcePasteCommands.Content, ShellText.Edit, true ),
        .. Groups.Entries( InlineFormattingCommands.Removal, ShellText.Edit ),
        .. Groups.Entries( FontCommands.Definitions, DocumentSurfacesText.Font ),
        .. Groups.Entries( InlineFormattingCommands.Painter, ShellText.Edit ),
        .. Groups.Entries( TypographyCommands.Corrections, ShellText.Edit ),
        .. Groups.Entries( ProofingScanCommands.Cleanup, ControlsText.Review ),
        .. Groups.Entries( InlineFormattingCommands.Scripts, DocumentSurfacesText.Font ),
        .. Groups.Entries( TypographyCommands.Tools, ProofingText.TypographyGroup ),
        .. Groups.Entries( TypographyCommands.Characters, ShellText.Edit ),
        .. TableCommands.Actions.Select( action => new CommandDefinition( action.Id, action.Title, RibbonText.Table, Icon: "table" ) ),
        .. SourceCommands.Definitions.Select( command => new CommandDefinition( command.Id,
            UiText.Lookup( command.TitleKey ), ShellText.Source, EditorShortcut( command.Shortcut ), Icon: command.Icon ) ),
        .. Groups.Entries( SourceLanguageCommands.Selection, ControlsText.Language ),
        .. Groups.Entries( SourceLanguageCommands.Detection, ControlsText.Review, true ),
        .. Groups.Entries( ProofingCorrectionCommands.Exclusions, ControlsText.Review ),
        .. Groups.Entries( ProofingScanCommands.Providers, ControlsText.Review ),
        .. Groups.Entries( ProofingSettingsCommands.Preferences, ControlsText.Review ),
        .. CommandModules.SelectMany( module => module.Definitions ),
        .. Groups.Entries( ProofingSettingsCommands.Files, ProofingText.RibbonDictionaries ),
        .. Groups.Entries( ProofingSettingsCommands.Terms, ControlsText.Review ),
        .. Groups.Entries( ProofingScanCommands.Combined, ControlsText.Review, tone: CommandTone.Success ),
        .. Groups.Entries( ProofingCommands.Panel, ControlsText.Review ),
        .. Groups.Entries( ProofingCorrectionCommands.Actions, ControlsText.Review ),
        .. Groups.Entries( ProofingSettingsCommands.Exceptions, ControlsText.Review ),
        .. Groups.Entries( ProofingCommands.Steps, ControlsText.Review ),
        .. Groups.Entries( SourceLanguageCommands.Root, ControlsText.Language ),
        .. Groups.Presets,
        .. Groups.Entries( DocumentTabCommands.Navigation, UiText.Documents, shortcut: id => ShellCommandCatalog.CommandKey( DocumentTabCommands.Shortcut( id ) ) ),
        .. Groups.Docking,
        .. Groups.Entries( ValidationReportCommands.Definitions, ShellText.EPUB ),
        .. Groups.FileErrors,
        .. Groups.Entries( PdfCommands.Appearance, UiText.PDF ),
        new( "licenses", UiText.LicensesAndThirdPartyNotices, UiText.Help, Icon: "help" ),
        .. Groups.Entries( SourceTransformCommands.Formatting, ShellText.EPUB ),
        .. Groups.Entries( SourceCompletionCommands.Manual, ShellText.EPUB, shortcut: _ => EditorShortcut( SourceCompletionCommands.Shortcut ) ),
        .. Groups.Entries( SourceTransformCommands.Tags, ShellText.EPUB ),
        .. Groups.Entries( PdfCommands.Verification, ShellText.Compare ),
        .. Groups.Entries( PdfCommands.Reference, UiText.PDF ),
        .. Groups.Entries( PdfCommands.Clear, UiText.PDF ),
        .. Groups.Entries( ChangeQueueCommands.Grouping, ShellText.Compare ),
        .. Groups.Entries( ComparisonTools.Analysis, ShellText.Compare ),
        .. Groups.Entries( SourceTransformCommands.Options, ShellText.Source ),
        .. Groups.Entries( DocumentViewCommands.Wrap, ShellText.Source ),
        .. Groups.Entries( SourceCompletionCommands.Typing, ShellText.Source ),
        .. Groups.Entries( DocumentViewCommands.Preferences, ShellText.View ),
        .. Groups.Entries( DocumentViewCommands.Defaults, ShellText.View ),
        .. Groups.Entries( KeptSearchCommands.Definitions, ShellText.View ),
        .. Groups.Entries( BookmarkCommands.Definitions, ShellText.View, true ),
        .. Groups.Entries( AnnotationCommands.Creation, ReadingText.RibbonAnnotations, true ),
        .. Groups.Entries( InkCommands.Definitions, ReadingText.RibbonAnnotations ),
        .. Groups.Entries( InkBrushCommands.Definitions, ReadingText.RibbonAnnotations ),
        .. Groups.Entries( AnnotationCommands.Selection, ReadingText.RibbonAnnotations, true ),
        .. Groups.Entries( AnnotationDisplayCommands.Visibility, ReadingText.RibbonAnnotations ),
        .. Groups.Entries( AnnotationDisplayCommands.Margins, ReadingText.RibbonAnnotations ),
        .. Groups.Entries( SourcePageCommands.Definitions, ShellText.View ),
        .. Groups.Entries( BookNavigationCommands.History, ShellText.View ),
        .. Groups.Entries( BookNavigationCommands.Headings, ReadingText.RibbonReading ),
        .. Groups.Entries( ReadingNavigationCommands.Definitions, ReadingText.RibbonReading ),
        .. Groups.Inspector,
        .. Groups.Columns,
        .. Groups.Entries( LinkedEditors.Definitions, SynchronizationText.Synchronization ),
        .. Groups.Entries( SyncCommands.Alignment, SynchronizationText.Synchronization, shortcut: SyncShortcut ),
        .. Groups.OpenOriginal,
        .. Groups.OpenRevision,
        .. Groups.OpenReference,
        .. Groups.ApplicationMenu,
        .. Groups.Entries( ProjectLifecycleCommands.Definitions, ShellText.File ),
        .. Groups.Project,
        .. Groups.Entries( AutomationCommands.Definitions, UiText.WorkspaceAutomationTitle ),
        .. Groups.Entries( AutomationStageCommands.Definitions, UiText.WorkspaceAutomationTitle ),
        .. Groups.Editing,
        .. Groups.Editor,
        .. Groups.Entries( DocumentPaneCommands.Definitions, ShellText.Workspace ),
        .. Groups.Comparison,
        .. StudioWorkspaces.Definitions,
        .. Groups.TwoSources,
        .. Groups.Entries( ComparisonTools.Panes, ShellText.Compare, true ),
        .. ReferenceSourceCommands.Definitions.Select( command => new CommandDefinition( command.Id, UiText.Lookup( command.TitleKey ), ShellText.Compare, Icon: "layers" ) ),
        .. Groups.ThreeSources,
        .. Groups.Entries( ComparisonTools.Appearance, ShellText.Compare ),
        .. Groups.Entries( DocumentViewCommands.Editors, ShellText.View ),
        .. Groups.Entries( DocumentFlowCommands.Layout, ShellText.View ),
        .. Groups.Entries( SelectionToolbar.Definitions, ShellText.View ),
        .. Groups.Entries( ComparisonCommands.Normalization, ShellText.Compare ),
        .. Groups.Entries( ComparisonCommands.Content, ShellText.Compare ),
        .. Groups.Entries( ChangeQueueCommands.Navigation, ShellText.Compare, shortcut: ChangeShortcut, tone: CommandTone.Accent ),
        .. Groups.Entries( ChangeQueueCommands.Skipping, ShellText.Compare ),
        .. Groups.Entries( PdfCommands.Sources, ShellText.Compare ),
        .. Groups.RemoveSources,
        .. Groups.Entries( ComparisonCommands.Differences, ShellText.Compare ),
        .. Groups.Entries( ReviewCommands.Selection, ShellText.Compare ),
        .. Groups.Entries( ComparisonTools.Reports, ShellText.Compare ),
        .. Groups.Entries( ApparatusCommands.Removal, RibbonText.Footnote ),
        .. Groups.Entries( ApparatusCommands.Numbering, RibbonText.Footnote ),
        .. Groups.Entries( ContentsCommands.Pages, ShellText.EPUB, true ),
        .. Groups.Entries( PackageCommands.Assets, ShellText.EPUB ),
        .. Groups.Entries( BookDesignCommands.Files, DocumentSurfacesText.Design ),
        .. Groups.Entries( SourcePasteCommands.Tables, ControlsText.Insert, true ),
        .. Groups.Entries( ApparatusCommands.Endnotes, ControlsText.Insert ),
        .. Groups.Entries( BookNavigationCommands.References, RibbonText.RibbonReferences, true ),
        .. Groups.Entries( LinkCommands.References, ControlsText.Insert ),
        .. Groups.Entries( ApparatusCommands.Entries, ControlsText.Insert ),
        .. Groups.Entries( BookDesignCommands.Appearance, DocumentSurfacesText.Design ),
        .. Groups.Entries( ChangeQueueCommands.Reset, ShellText.Compare ),
        .. Groups.Entries( ReviewCommands.Acceptance, ShellText.Compare, tone: CommandTone.Success ),
        .. Groups.Entries( ReviewCommands.Corrections, ShellText.Compare ),
        .. Groups.DraftHistory,
        .. Groups.History,
        .. Groups.DraftList,
        .. Groups.DraftCommit,
        .. Groups.DraftReset,
        .. Groups.Entries( ValidationCommands.Checks, ShellText.EPUB, tone: CommandTone.Success ),
        .. Groups.Entries( ValidationCommands.Profiles, ShellText.EPUB ),
        .. Groups.Entries( ProblemNavigationCommands.Definitions, ShellText.EPUB, shortcut: ProblemShortcut ),
        .. ProblemFilterCommands.Severities.Select( command => new CommandDefinition( command.Id, UiText.Lookup( command.TitleKey ), ControlsText.Validation, Icon: command.Icon ) ),
        .. ValidationCategoryMenu.Definitions(),
        .. Groups.Entries( ValidationRunCommands.Definitions, ControlsText.Validation ),
        .. Groups.Entries( PackageCommands.Resources, ShellText.EPUB ),
        .. Groups.Entries( PackageCommands.Description, ShellText.EPUB ),
        .. Groups.Entries( ContentsCommands.Editing, ShellText.EPUB, true ),
        .. Groups.Entries( ContentsCommands.Structure, ShellText.EPUB ),
        .. Groups.Entries( ContentsCommands.Generation, ShellText.EPUB, true ),
        .. Groups.Entries( SourceAttributeEditor.Definitions, ShellText.EPUB ),
        .. Groups.Entries( EpubFileCommands.Files, ShellText.EPUB ),
        .. Groups.Entries( StyleCommands.Editing, FormattingText.Styles ),
        .. Groups.Entries( ParagraphPropertyWorkflows.Properties, ControlsText.Paragraph ),
        .. Groups.Entries( StyleCommands.Library, FormattingText.Styles ),
        .. Groups.Entries( SourceCompletionCommands.Styles, ShellText.EPUB, true ),
        .. Groups.Navigation,
        .. Groups.Entries( BookNavigationCommands.BookPanel, ShellText.Panels ),
        .. Groups.Entries( BookNavigationCommands.NotesPanel, RibbonText.RibbonReferences ),
        .. Groups.Entries( DocumentTabCommands.Pinning, ShellText.Workspace ),
        new( WorkspaceLayoutPicker.ChooseCommand, RibbonText.Workspaces, ShellText.Workspace, Icon: "layout" ),
        .. WorkspaceManagementMenu.Definitions( ShellText.Workspace ),
        .. Groups.Entries( AssistantCommands.Definitions, ShellText.Assistant ),
        .. Groups.PanelActions,
        .. Groups.Entries( PdfCommands.Pages, UiText.PDF ),
        .. Groups.Entries( SyncCommands.Scrolling, ReviewText.Sync ),
        .. Groups.Entries( PdfCommands.Tools, UiText.PDF ),
        .. Groups.Entries( PdfCommands.RemoveAnchors, UiText.PDF )
    ];

    internal static CommandDefinition? Find( string id ) => Definitions.FirstOrDefault( definition => definition.Id == id );
}
