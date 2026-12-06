namespace Vipl.BookProof.Tests;

internal sealed partial class CoreSuite
{
    private async Task ReadingAnnotationChecks()
    {
        await Test( "Reading annotations change as one Undo step each, follow their text after edits and renames, and are restored with the project without touching the book",
            async () =>
            {
                var book = await ChapterBook( ( "a.xhtml", "<p>Kant writes about the beautiful and the sublime.</p>" ) ).ConfigureAwait(false);
                var bytes = book.Resources.ToDictionary( entry => entry.Key, entry => entry.Value.ToArray() );
                var session = new EditingSession( new ReviewProject
                {
                    After = book
                } );
                var source = book.GetDocumentSource( "a.xhtml" );
                var start = source.IndexOf( "beautiful", StringComparison.Ordinal );
                var highlight = ReadingAnnotations.Create( AnnotationKind.Highlight, "yellow", BookSide.Revision, "a.xhtml", source, start, start + 9, null, null );
                var noteStart = source.IndexOf( "sublime", StringComparison.Ordinal );
                var note = ReadingAnnotations.Create( AnnotationKind.Note, "blue", BookSide.Revision, "a.xhtml", source, noteStart + 7, noteStart, "  Compare §23  ", null );
                Check( note is { Offset: var offset, Length: 7, Excerpt: "sublime", Note: "Compare §23" } && offset == noteStart, "The note did not record its range and trimmed text" );

                var history = session.HistoryCount;
                session.ChangeAnnotations( session.Workspace.Annotations, [ highlight ] );
                session.ChangeAnnotations( session.Workspace.Annotations, [ highlight, note ] );
                var edited = ReadingAnnotations.Edit( session.Workspace.Annotations, note.Id, item => item with
                {
                    Note = "§24",
                    Color = "green"
                } );
                session.ChangeAnnotations( session.Workspace.Annotations, edited );
                Check( session.HistoryCount == history + 3 && session.Workspace.Annotations[ 1 ] is { Note: "§24", Color: "green" } && session.Dirty,
                    "Each annotation change was not its own Undo step" );
                await session.UndoAsync().ConfigureAwait(false);
                Check( session.Workspace.Annotations[ 1 ].Note == "Compare §23", "Undo did not restore the previous note" );
                await session.RedoAsync().ConfigureAwait(false);
                Check( session.Workspace.Annotations[ 1 ].Note == "§24", "Redo did not reapply the note" );

                var stale = false;
                try
                {
                    session.ChangeAnnotations( [ highlight ], [] );
                }
                catch ( BookOperationRefusedException )
                {
                    stale = true;
                }

                Check( stale && session.Workspace.Annotations.Length == 2, "A change against an older list was accepted" );
                Check( book.Resources.All( entry => entry.Value.SequenceEqual( bytes[ entry.Key ] ) ), "Annotating changed the book" );

                var moved = source.Replace( "Kant writes", "In 1790 Kant writes", StringComparison.Ordinal );
                Check( ReadingAnnotations.Resolve( highlight, moved ) is { State: BookmarkState.Moved } place && moved.Substring( place.Offset, place.Length ) == "beautiful"
                    && ReadingAnnotations.Resolve( highlight, moved.Replace( "beautiful", "pleasant", StringComparison.Ordinal ) ).State == BookmarkState.Missing,
                    "An annotation did not follow its text or report it gone" );

                session.Workspace.RenameResource( BookSide.Revision, "a.xhtml", "b.xhtml" );
                var restored = WorkspaceState.Restore( session.Workspace, null, book, false );
                Check( restored.Annotations.Select( item => item.Path ).All( path => path == "b.xhtml" ) && restored.Annotations.Length == 2
                    && ReadingAnnotations.Matches( restored.Annotations[ 1 ], "§24" ) && !ReadingAnnotations.Matches( restored.Annotations[ 0 ], "§24" ),
                    "Annotations did not follow the rename or survive restoring the workspace" );
                Check( WorkspaceState.Restore( new WorkspaceState
                    {
                        Annotations = [ highlight with
                        {
                            Color = "violet"
                        }, highlight with
                        {
                            Length = 0
                        } ]
                    }, null, book, false ).Annotations.IsEmpty,
                    "Invalid saved annotations were restored" );
            } ).ConfigureAwait(false);
    }
}
