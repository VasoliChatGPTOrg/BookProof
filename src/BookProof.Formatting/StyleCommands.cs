using Vipl.BookProof.Modules;
using StyleEntry = ( string Id, string TitleKey, string Icon );

namespace Vipl.BookProof.Formatting;

/// <summary>Editing receives the command that chose the dialog's mode and the ID of the style it starts from.</summary>
public sealed record StyleLibraryActions( Func<string, string, Task> Edit,
    Func<string, Task> Rename,
    Func<string, Task> Delete,
    Func<Task> Usage,
    Func<Task> RemoveUnused,
    Func<string, Task> FindInstances,
    Func<Task> Inventory,
    Func<Task> Replace,
    Func<Task> Merge,
    Func<Task> Import,
    Func<Task> Export,
    Func<Task> Themes,
    Func<Task> Optimize );

public sealed record StyleSelectionActions( Func<string, Task> Apply, Func<string, Task> Update, Func<Task> Create );

/// <summary>
/// The style library needs a revision. Exporting it also waits for a file write in progress, a reason the shell owns.
/// Applying a style, updating one from the selection and creating one from it need a writable revision paragraph.
/// A command without a style ID acts on the style selected in the gallery. Each style also has its own command IDs.
/// The two groups refresh separately: the library with the session, the selection commands with the caret.
/// </summary>
public sealed class StyleCommands( Func<string?> revisionUnavailable,
    Func<string?> fileWriteUnavailable,
    Func<bool> canApply,
    Func<string> selected )
{
    public const string Modify = "modify-style";
    public const string New = "new-style";
    public const string Duplicate = "duplicate-style";
    public const string Update = "update-style-from-selection";
    public const string FromSelection = "style-from-selection";
    private const string Delete = "delete-style";
    private const string Rename = "rename-style";
    private const string Usage = "style-usage";
    private const string RemoveUnused = "remove-unused-styles";
    private const string FindInstances = "find-style-instances";
    private const string Inventory = "style-inventory";
    private const string Replace = "replace-style";
    private const string Merge = "merge-styles";
    private const string Import = "import-styles";
    private const string Export = "export-styles";
    private const string Themes = "book-themes";
    private const string Optimize = "optimize-styles";

    public const string SelectPrefix = "select-style:";
    public const string UpdatePrefix = "update-style:";
    public const string ModifyPrefix = Modify + ":";
    public const string DuplicatePrefix = Duplicate + ":";
    public const string RenamePrefix = Rename + ":";
    public const string DeletePrefix = Delete + ":";
    public const string InstancesPrefix = FindInstances + ":";

    public static ImmutableArray<StyleEntry> Editing { get; } = [
        ( Modify, nameof( FormattingText.ModifyNamedStyle ), "stylesheet-rule" ),
        ( Update, nameof( FormattingText.UpdateStyleFromSelection ), "stylesheet" )
    ];

    public static ImmutableArray<StyleEntry> Library { get; } = [
        ( New, nameof( FormattingText.CreateNamedStyle ), "plus" ),
        ( Duplicate, "DuplicateStyle", "copy" ),
        ( Delete, nameof( FormattingText.DeleteStyle ), "close" ),
        ( Themes, nameof( FormattingText.BookThemes ), "stylesheet" ),
        ( Optimize, nameof( FormattingText.OptimizeStyles ), "stylesheet" )
    ];

    /// <summary>The exact library bindings, for the host to refresh when the session changes.</summary>
    public ImmutableArray<string> LibraryCommands { get; private set; } = [];

    /// <summary>The exact selection bindings, for the host to refresh when the caret moves.</summary>
    public ImmutableArray<string> SelectionCommands { get; private set; } = [];

    /// <summary>Bind the module's library and paragraph workflows to the shared command router. The host shows the Classes pane.</summary>
    public void Register<T>( CommandRegistry<T> router, StyleLibraryWorkflows workflows, ParagraphInspector inspector,
        ParagraphPropertyWorkflows paragraphs, Func<Task> inventory, Func<Task> optimize ) where T : ICommandDeclaration =>
        Register( router,
            new( workflows.EditAsync,
                workflows.RenameAsync,
                workflows.DeleteAsync,
                workflows.ShowUsageAsync,
                workflows.RemoveUnusedAsync,
                workflows.FindInstancesAsync,
                inventory,
                workflows.ReplaceAsync,
                workflows.MergeAsync,
                workflows.ImportAsync,
                workflows.ExportAsync,
                workflows.ThemesAsync,
                optimize ),
            new( inspector.ApplySelectedStyleAsync, paragraphs.UpdateStyleAsync, paragraphs.CreateStyleAsync ) );

    public void Register<T>( CommandRegistry<T> router, StyleLibraryActions library, StyleSelectionActions selection ) where T : ICommandDeclaration
    {
        LibraryCommands = router.RegisterGroup( () =>
        {
            RegisterStyle( Modify, ModifyPrefix, id => library.Edit( Modify, id ), revisionUnavailable );
            router.Register( New, () => library.Edit( New, selected() ), revisionUnavailable );
            RegisterStyle( Duplicate, DuplicatePrefix, id => library.Edit( Duplicate, id ), revisionUnavailable );
            RegisterStyle( Delete, DeletePrefix, library.Delete, revisionUnavailable );
            router.Register( Usage, library.Usage, revisionUnavailable );
            router.Register( RemoveUnused, library.RemoveUnused, revisionUnavailable );
            RegisterStyle( FindInstances, InstancesPrefix, library.FindInstances, revisionUnavailable );
            router.Register( Inventory, library.Inventory, revisionUnavailable );
            router.Register( Replace, library.Replace, revisionUnavailable );
            router.Register( Merge, library.Merge, revisionUnavailable );
            router.Register( Import, library.Import, revisionUnavailable );
            router.Register( Export, library.Export, ExportUnavailable );
            RegisterStyle( Rename, RenamePrefix, library.Rename, revisionUnavailable );
            router.Register( Themes, library.Themes, revisionUnavailable );
            router.Register( Optimize, library.Optimize, revisionUnavailable );
        } );

        SelectionCommands = router.RegisterGroup( () =>
        {
            RegisterStyle( Update, UpdatePrefix, selection.Update, ParagraphUnavailable );
            router.Register( FromSelection, selection.Create, ParagraphUnavailable );
            router.RegisterPrefix( SelectPrefix, id => selection.Apply( id[ SelectPrefix.Length .. ] ), ParagraphUnavailable );
        } );
        return;

        void RegisterStyle( string command, string prefix, Func<string, Task> run, Func<string?> unavailable )
        {
            router.Register( command, () => run( selected() ), unavailable );
            router.RegisterPrefix( prefix, id => run( id[ prefix.Length .. ] ), unavailable );
        }
    }

    private string? ExportUnavailable() => revisionUnavailable() ?? fileWriteUnavailable();

    private string? ParagraphUnavailable() => canApply() ? null : FormattingText.SelectAWritableRevisionParagraphFirst;
}
