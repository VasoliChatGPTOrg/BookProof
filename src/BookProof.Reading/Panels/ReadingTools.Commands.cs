namespace Vipl.BookProof.Reading;

public sealed partial class ReadingTools
{
    public void RegisterCommands<T>( CommandRegistry<T> router, Func<string, string> text ) where T : ICommandDeclaration
    {
        router.RegisterGroup( () =>
        {
            AnnotationCommands annotations = new( () => ActiveAnnotations, () => SelectedAnnotation, () => SelectedInk, () => ActiveBuffer is not null, text );
            annotations.Register( router, AnnotateAsync, EditSelectedAnnotationAsync, RemoveSelectedMarkAsync, GoToSelectedMarkAsync );

            AnnotationDisplayCommands display = new( () => ActiveAnnotations, text );
            display.Register( router, RefreshAnnotationDisplayAsync );

            BookmarkCommands bookmarks = new( () => ActiveBookmarks, () => SelectedBookmark, () => ActiveBuffer is not null, text );
            bookmarks.Register( router, AddBookmark, RemoveSelectedBookmark, GoToSelectedBookmarkAsync, RenameSelectedBookmarkAsync );
        } );
    }
}
