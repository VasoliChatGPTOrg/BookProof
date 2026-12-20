namespace Vipl.BookProof.EpubStructure;

public enum EpubFileAction
{
    Add, Rename, Remove, MoveUp, MoveDown
}

/// <summary>File and spine changes share the current revision. A section break additionally needs an editable text selection.</summary>
public sealed class EpubFileCommands( Func<EpubStructureSession?> current, Func<string?> selected, Func<string, string> text )
{
    public const string SectionBreak = "insert-section-break";
    private const string Add = "file-add-document";
    private const string Rename = "file-rename";
    private const string References = "file-references";
    private const string Remove = "file-remove";
    private const string MoveUp = "file-move-up";
    private const string MoveDown = "file-move-down";

    public static ImmutableArray<( string Id, string TitleKey, string Icon )> Insert { get; } = [
        ( SectionBreak, "RibbonSectionBreak", "section-break" )
    ];

    public static ImmutableArray<( string Id, string TitleKey, string Icon )> Files { get; } = [
        ( Add, "AddADocumentAfterTheSelection", "plus" ),
        ( Rename, "RenameTheSelectedFile", "edit" ),
        ( References, "FindReferencesToTheSelectedFile", "search" ),
        ( Remove, "RemoveTheSelectedFile", "reject" ),
        ( MoveUp, "MoveTheSelectedDocumentEarlier", "previous" ),
        ( MoveDown, "MoveTheSelectedDocumentLater", "next" )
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
    }

    public void Register<T>( CommandRegistry<T> router, Func<EpubFileAction, Task> change,
        Func<string, Task> references, Func<Task> split, Func<string?> editingUnavailable ) where T : ICommandDeclaration
    {
        router.RegisterGroup( () =>
        {
            router.Register( Add, () => change( EpubFileAction.Add ), RevisionUnavailable );
            router.Register( Rename, () => change( EpubFileAction.Rename ), SelectionUnavailable );
            router.Register( Remove, () => change( EpubFileAction.Remove ), SelectionUnavailable );
            router.Register( References, () => selected() is { } path ? references( path ) : Task.CompletedTask, SelectionUnavailable );
            router.Register( MoveUp, () => change( EpubFileAction.MoveUp ), SelectionUnavailable );
            router.Register( SectionBreak, split, () => editingUnavailable() ?? RevisionUnavailable() );
            router.Register( MoveDown, () => change( EpubFileAction.MoveDown ), SelectionUnavailable );
        } );
    }

    private string? RevisionUnavailable() => current()?.Revision is null ? text( "OpenAnEPUBRevisionToChangeItsFiles" ) : null;

    private string? SelectionUnavailable() => RevisionUnavailable() ??
        ( selected() is null ? text( "SelectARevisionFileInBook" ) : null );
}
