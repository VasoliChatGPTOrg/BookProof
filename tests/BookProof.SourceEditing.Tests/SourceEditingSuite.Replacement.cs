using Microsoft.Extensions.DependencyInjection;
using Vipl.BookProof.Modules;

namespace Vipl.BookProof.SourceEditing.Tests;

internal sealed partial class SourceEditingSuite
{
    // #684. Keep the original NavigationSuite checks with the per-view owner of replacement history.
    private async Task ReplacementChecks( IServiceScopeFactory factory )
    {
        // #159 (44c49c41) and #648. A revision replacement invalidates the inverse permanently. Unrelated edits do not.
        await Test( "Undo belongs to one view and one revision and retains subsequent typing",
            async () =>
        {
            const BookSide revision = BookSide.Revision;
            const string chapter = "book.xhtml";
            var session = new EditingSession();
            var book = await LoadSourceSample( "revision.epub" );
            session.SetBook( revision, book );
            using var first = new SessionScope<EditingSession>( factory, session );
            using var second = new SessionScope<EditingSession>( factory, session );
            var find = first.Find<ReplacementSession>()!;
            var peer = second.Find<ReplacementSession>()!;
            var original = book.GetDocumentSource( chapter );
            var hits = SourceSearch.Find( [ new( revision, chapter, original, false ) ], "judgement" ).Matches;
            var plan = session.PreviewReplacement( hits, "verdict" );
            List<bool> enabled = [];
            find.UndoChanged += () => enabled.Add( find.CanUndo );
            Check( find.ApplyReplacement( plan ) );
            Check( find.CanUndo && !peer.CanUndo && !peer.UndoReplacement() );
            var buffer = session.Open( revision, chapter );
            var after = buffer.Draft;
            Check( after != original && book.GetDocumentSource( chapter ) == original );
            var typing = after + "<!-- keep this -->";
            session.UpdateDraft( buffer, typing );
            first.OnChanged();
            Check( Throws<BookOperationRefusedException>( () => find.UndoReplacement() ) );
            Check( buffer.Draft == typing && find.CanUndo );
            session.UpdateDraft( buffer, after );
            Check( find.UndoReplacement() && buffer.Draft == original && !find.CanUndo );

            Check( find.ApplyReplacement( plan ) );
            buffer.Discard();
            session.SetBook( revision, await LoadSourceSample( "revision.epub" ) );
            Check( !find.CanUndo && !find.UndoReplacement() );
            first.OnChanged();
            session.SetBook( revision, book );
            first.OnChanged();
            Check( !find.CanUndo && enabled.SequenceEqual( [ true, false, true, false ] ) );
            second.Dispose();
            Check( !peer.ApplyReplacement( plan ) && !session.HasDrafts );
        } );
    }
}
