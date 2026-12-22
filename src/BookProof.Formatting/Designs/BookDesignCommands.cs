using Vipl.BookProof.Modules;
using DesignEntry = ( string Id, string TitleKey, string Icon );

namespace Vipl.BookProof.Formatting;

/// <summary>
/// The commands of the book's designs and colors. All of them need a revision. A built-in design can be copied, but neither renamed
/// nor deleted.
/// </summary>
public sealed class BookDesignCommands( BookDesignWorkflows workflows, IBookDesignHost host )
{
    public const string ApplyPrefix = "apply-design:";
    public const string New = "new-book-design";
    public const string Edit = "edit-book-design";
    public const string Duplicate = "duplicate-book-design";
    public const string Rename = "rename-book-design";
    public const string Delete = "delete-book-design";
    public const string Import = "import-book-design";
    public const string Export = "export-book-design";
    public const string Palette = "edit-book-palette";
    public const string DesignColors = "use-design-colors";
    internal const string ColorsPrefix = Colors + ":";
    private const string Apply = "apply-book-design";
    private const string Preview = "preview-book-design";
    private const string Restore = "restore-book-design";
    private const string Colors = "book-colors";
    private const string CustomColors = "custom-book-colors";

    public static ImmutableArray<DesignEntry> Files { get; } = [
        ( Rename, nameof( FormattingText.RibbonRenameBookDesign ), "edit" ),
        ( Export, nameof( FormattingText.RibbonExportBookDesign ), "upload" ),
        ( Import, nameof( FormattingText.RibbonImportBookDesign ), "download" )
    ];

    public static ImmutableArray<DesignEntry> Appearance { get; } = [
        ( Colors, nameof( FormattingText.RibbonApplyBookColors ), "text-color" ),
        ( DesignColors, nameof( FormattingText.RibbonUseDesignColors ), "restore" ),
        ( CustomColors, nameof( FormattingText.RibbonCustomizeBookColors ), "edit" ),
        ( Restore, nameof( FormattingText.RibbonRestoreOriginalBookDesign ), "restore" )
    ];

    /// <summary>The registered commands. Their availability follows the design selected in the gallery.</summary>
    public ImmutableArray<string> Ids { get; private set; } = [];

    public void Register<T>( CommandRegistry<T> router ) where T : ICommandDeclaration => Ids = router.RegisterGroup( () =>
    {
        router.Register( [ Palette, CustomColors ], _ => workflows.SaveCustomColorsAsync(), _ => RevisionUnavailable() );
        router.RegisterPrefix( ColorsPrefix, id => workflows.ApplyColorsAsync( id[ ColorsPrefix.Length .. ] ), RevisionUnavailable );
        router.Register( Colors, workflows.ChooseColorsAsync, RevisionUnavailable );
        router.Register( DesignColors, workflows.UseDesignColorsAsync, PaletteUnavailable );
        router.RegisterPrefix( ApplyPrefix, id => workflows.ApplyAsync( id[ ApplyPrefix.Length .. ] ), RevisionUnavailable );
        router.Register( Apply, workflows.ApplyCurrentAsync, RevisionUnavailable );
        router.Register( Delete, workflows.DeleteCurrentAsync, SavedDesignUnavailable );
        router.Register( New, () => workflows.EditAsync( BookDesignEdit.New ), RevisionUnavailable );
        router.Register( Edit, () => workflows.EditAsync( BookDesignEdit.Modify ), RevisionUnavailable );
        router.Register( Duplicate, () => workflows.EditAsync( BookDesignEdit.Duplicate ), RevisionUnavailable );
        router.Register( Export, workflows.ExportAsync, RevisionUnavailable );
        router.Register( Restore, workflows.RestoreOriginalAsync, OriginalUnavailable );
        router.Register( Import, workflows.ImportAsync, RevisionUnavailable );
        router.Register( Rename, workflows.RenameAsync, SavedDesignUnavailable );
        router.Register( Preview, workflows.PreviewCurrentAsync, RevisionUnavailable );
    } );

    private string? RevisionUnavailable() => Unavailable( _ => null );

    private string? SavedDesignUnavailable() => Unavailable( _ => BookThemes.IsPreset( workflows.Current() ) ? FormattingText.BuiltinBookThemesAreReadOnly : null );

    private string? PaletteUnavailable() => Unavailable( book => BookPalette.StylesheetPath( book ) is null ? FormattingText.TheBookHasNoOwnPalette : null );

    private string? OriginalUnavailable() => Unavailable( book => BookDesignOrigin.IsAvailable( book ) ? null : FormattingText.TheBookHasNoOriginalDesign );

    private string? Unavailable( Func<Book, string?> refusal ) => host.Session.Project.After is { } book ? refusal( book ) : ControlsText.OpenARevisionEPUBFirst;
}
