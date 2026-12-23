namespace Vipl.BookProof.EpubStructure;

public enum EpubFileAction
{
    Add, Rename, Remove, MoveUp, MoveDown, MergeNext
}

/// <summary>
/// File and spine changes share the current revision. They act on the file that is selected in Book, or on the one that is named after the ID of
/// the command. A section break and a move of blocks additionally need an editable text selection.
/// </summary>
public sealed class EpubFileCommands( Func<EpubStructureSession?> current, Func<string?> selected, Func<string, string> text )
{
    public const string SectionBreak = "insert-section-break";
    public const string BlocksToPrevious = "move-blocks-previous";
    public const string BlocksToNext = "move-blocks-next";
    public const string MergeNext = "file-merge-next";
    internal const string Add = "file-add-document";
    internal const string Rename = "file-rename";
    private const string References = "file-references";
    internal const string Remove = "file-remove";
    internal const string MoveUp = "file-move-up";
    internal const string MoveDown = "file-move-down";

    public static ImmutableArray<( string Id, string TitleKey, string Icon )> Insert { get; } = [
        ( SectionBreak, "RibbonSectionBreak", "section-break" )
    ];

    public static ImmutableArray<( string Id, string TitleKey, string Icon )> Files { get; } = [
        ( Add, "AddADocumentAfterTheSelection", "plus" ),
        ( Rename, "RenameTheSelectedFile", "edit" ),
        ( References, "FindReferencesToTheSelectedFile", "search" ),
        ( Remove, "RemoveTheSelectedFile", "reject" ),
        ( MoveUp, "MoveTheSelectedDocumentEarlier", "previous" ),
        ( MoveDown, "MoveTheSelectedDocumentLater", "next" ),
        ( MergeNext, "MergeTheSelectedDocumentWithTheNext", "merge" ),
        ( BlocksToPrevious, "MoveTheSelectedBlocksToThePreviousDocument", "previous" ),
        ( BlocksToNext, "MoveTheSelectedBlocksToTheNextDocument", "next" )
    ];

    /// <summary>Short captions for actions on the selected file, in the explorer's display order.</summary>
    public static IEnumerable<( string Id, string Title )> ExplorerMenu()
    {
        yield return ( Add, EpubStructureText.AddDocument );
        yield return ( Rename, EpubStructureText.RenameFile );
        yield return ( Remove, EpubStructureText.RemoveFile );
        yield return ( References, EpubStructureText.FindReferences );
        yield return ( MoveUp, EpubStructureText.MoveEarlierInSpine );
        yield return ( MoveDown, EpubStructureText.MoveLaterInSpine );
        yield return ( MergeNext, EpubStructureText.MergeWithNextDocument );
    }

    /// <summary>The ID of a file command for one file, whatever is selected in Book.</summary>
    internal static string For( string command, string path ) => command + ":" + path;

    public void Register<T>( CommandRegistry<T> router,
        Func<EpubFileAction, Func<string?>, Task> change,
        Func<string, Task> references,
        Func<Task> split,
        Func<int, Task> moveBlocks,
        Func<string?> editingUnavailable ) where T : ICommandDeclaration
    {
        router.RegisterGroup( () =>
        {
            RegisterChange( Add, EpubFileAction.Add, RevisionUnavailable );
            RegisterChange( Rename, EpubFileAction.Rename, SelectionUnavailable );
            RegisterChange( Remove, EpubFileAction.Remove, SelectionUnavailable );
            router.Register( References, () => selected() is { } path ? references( path ) : Task.CompletedTask, SelectionUnavailable );
            RegisterChange( MoveUp, EpubFileAction.MoveUp, SelectionUnavailable );
            router.Register( SectionBreak, split, ContentUnavailable );
            RegisterChange( MoveDown, EpubFileAction.MoveDown, SelectionUnavailable );
            RegisterChange( MergeNext, EpubFileAction.MergeNext, SelectionUnavailable );
            router.Register( BlocksToPrevious, () => moveBlocks( - 1 ), ContentUnavailable );
            router.Register( BlocksToNext, () => moveBlocks( 1 ), ContentUnavailable );
        } );
        return;

        void RegisterChange( string id, EpubFileAction action, Func<string?> unavailable )
        {
            router.Register( id, () => change( action, selected ), unavailable );
            var prefix = For( id, "" );
            router.RegisterPrefix( prefix, command => change( action, () => command[ prefix.Length .. ] ), RevisionUnavailable );
        }

        string? ContentUnavailable() => editingUnavailable() ?? RevisionUnavailable();
    }

    private string? RevisionUnavailable() => current()?.Revision is null ? text( "OpenAnEPUBRevisionToChangeItsFiles" ) : null;

    private string? SelectionUnavailable() => RevisionUnavailable() ??
        ( selected() is null ? text( "SelectARevisionFileInBook" ) : null );
}
