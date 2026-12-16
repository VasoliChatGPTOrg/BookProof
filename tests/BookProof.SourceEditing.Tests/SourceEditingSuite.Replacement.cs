using Microsoft.Extensions.DependencyInjection;
using Vipl.BookProof.DocumentNavigation;
using Vipl.BookProof.Modules;

namespace Vipl.BookProof.SourceEditing.Tests;

internal sealed partial class SourceEditingSuite
{
    // #684. Keep the original NavigationSuite checks with the per-view owner of replacement history.
    private async Task ReplacementChecks( IServiceScopeFactory factory )
    {
        // #684 and #159. A truncated result cannot replace all. A closed view cannot commit a delayed confirmation.
        await Test( "Replacement checks completeness before confirmation and rechecks the view afterwards",
            async () =>
        {
            var session = await CodeSession();
            var buffer = session.Open( BookSide.Revision, Path );
            var hits = SourceSearch.Find( [ new( buffer.Side, buffer.Path, buffer.Draft, false ) ], "After" ).Matches;
            using var scope = new SessionScope<EditingSession>( factory, session );
            var replacements = scope.Find<ReplacementSession>()!;
            // #684. A single match may still be replaced in an incomplete result, but only from this search.
            ReplacementQuery query = new( hits, false, hits.Single() );
            Check( await RefusalAsync( replacements, query, true ) == SourceEditingText.ReplaceAllRequiresCompleteResultsWithoutTruncationSkippedResources );
            var message = await replacements.PreviewAsync( query, "Before", false, plan =>
            {
                Check( plan.Matches == 1 );
                scope.Dispose();
                return Task.FromResult( true );
            } );
            Check( message is null && !session.HasDrafts && !replacements.CanUndo );
        } );

        // #684/#159. A selection from a previous search must not edit the draft, even with identical
        // offsets and text. A complete batch uses the current results and ignores the stale selection.
        await Test( "Replace rejects an old row while Replace All previews the current complete result",
            async () =>
        {
            var session = await CodeSession();
            var buffer = session.Open( BookSide.Revision, Path );
            SourceSearchInput input = new( buffer.Side, buffer.Path, buffer.Draft, false );
            var hits = SourceSearch.Find( [ input ], "After" ).Matches;
            var old = SourceSearch.Find( [ input ], "After" ).Matches.Single();
            ReplacementQuery query = new( hits, true, old );
            using var scope = new SessionScope<EditingSession>( factory, session );
            var replacements = scope.Find<ReplacementSession>()!;
            Check( await RefusalAsync( replacements, query, false ) == SourceEditingText.RunFindInTheCurrentSessionBeforeReplacing );
            Check( !session.HasDrafts );
            var count = 0;
            var message = await replacements.PreviewAsync( query, "Before", true, plan =>
            {
                count = plan.Matches;
                return Task.FromResult( false );
            } );
            Check( count == hits.Count && message is null && !session.HasDrafts && !replacements.CanUndo );
        } );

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

    private static async Task<string?> RefusalAsync( ReplacementSession replacements, ReplacementQuery query, bool all )
    {
        try
        {
            await replacements.PreviewAsync( query, "Before", all, _ => throw new InvalidOperationException() );
            return null;
        }
        catch ( BookOperationRefusedException error )
        {
            return error.Message;
        }
    }
}
