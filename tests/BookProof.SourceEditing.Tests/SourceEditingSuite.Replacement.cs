using Vipl.BookProof.DocumentNavigation;
using Xunit;

namespace Vipl.BookProof.SourceEditing.Tests;

public sealed partial class SourceEditingSuite
{
    // #654. Two live views can share one book. A dialog opened for the first must never edit the second.
    [ Theory ]
    [ InlineData( true ) ]
    [ InlineData( false ) ]
    public async Task RetainsReplacementOwner( bool switchDuringConfirmation )
    {
        var session = await CodeSession();
        using var first = OpenView( session );
        using var second = OpenView( session );
        var owner = first.Find<ReplacementSession>()!;
        var peer = second.Find<ReplacementSession>()!;
        var active = owner;
        var buffer = session.Open( BookSide.Revision, Path );
        var original = buffer.Draft;
        var matches = SourceSearch.Find( [ new( buffer.Side, buffer.Path, original, false ) ], "After", ct: TestContext.Current.CancellationToken ).Matches;
        ReplacementQuery query = new( matches, true, matches.Single() );
        var messages = new List<string>();
        var refreshes = 0;
        ReplacementWorkflow workflow = new( () => active,
            () => Task.FromResult<ReplacementQuery?>( query ),
            () => "Before",
            _ =>
            {
                if ( switchDuringConfirmation )
                {
                    active = peer;
                }
                return Task.FromResult( true );
            },
            () =>
            {
                refreshes ++;
                active = peer;
                return Task.CompletedTask;
            },
            messages.Add );

        await workflow.PreviewAsync( false );
        Assert.False( workflow.CanUndo );
        await workflow.UndoAsync();
        Assert.Equal( switchDuringConfirmation ? 0 : 1, refreshes );
        Assert.Empty( messages );
        active = owner;
        Assert.Equal( !switchDuringConfirmation, workflow.CanUndo );
        await workflow.UndoAsync();
        Assert.Equal( original, buffer.Draft );
        Assert.Equal( switchDuringConfirmation ? 0 : 2, refreshes );
        Assert.Empty( messages );
    }

    // #684. Keep the original NavigationSuite checks with the per-view owner of replacement history.
    // #684 and #159. A truncated result cannot replace all. A closed view cannot commit a delayed confirmation.
    [ Fact( DisplayName = "Replacement checks completeness before confirmation and rechecks the view afterwards" ) ]
    public async Task RequiresCompletePreview()
    {
        var session = await CodeSession();
        var buffer = session.Open( BookSide.Revision, Path );
        var hits = SourceSearch.Find( [ new( buffer.Side, buffer.Path, buffer.Draft, false ) ], "After", ct: TestContext.Current.CancellationToken ).Matches;
        using var scope = OpenView( session );
        var replacements = scope.Find<ReplacementSession>()!;
        // #684. A single match may still be replaced in an incomplete result, but only from this search.
        ReplacementQuery query = new( hits, false, hits.Single() );
        Assert.True( await RefusalAsync( replacements, query, true ) == SourceEditingText.ReplaceAllRequiresCompleteResultsWithoutTruncationSkippedResources );
        List<int> previews = [];
        var message = await replacements.PreviewAsync( query, "Before", false, plan =>
        {
            previews.Add( plan.Matches );
            scope.Dispose();
            return Task.FromResult( true );
        } );
        Assert.Equal( 1, Assert.Single( previews ) );
        Assert.True( message is null && !session.HasDrafts && !replacements.CanUndo );
    }

    // #684/#159. A selection from a previous search must not edit the draft, even with identical
    // offsets and text. A complete batch uses the current results and ignores the stale selection.
    [ Fact( DisplayName = "Replace rejects an old row while Replace All previews the current complete result" ) ]
    public async Task RejectsStaleRows()
    {
        var session = await CodeSession();
        var buffer = session.Open( BookSide.Revision, Path );
        SourceSearchInput input = new( buffer.Side, buffer.Path, buffer.Draft, false );
        var hits = SourceSearch.Find( [ input ], "After", ct: TestContext.Current.CancellationToken ).Matches;
        var old = SourceSearch.Find( [ input ], "After", ct: TestContext.Current.CancellationToken ).Matches.Single();
        ReplacementQuery query = new( hits, true, old );
        using var scope = OpenView( session );
        var replacements = scope.Find<ReplacementSession>()!;
        Assert.True( await RefusalAsync( replacements, query, false ) == SourceEditingText.RunFindInTheCurrentSessionBeforeReplacing );
        Assert.False( session.HasDrafts );
        var count = 0;
        var message = await replacements.PreviewAsync( query, "Before", true, plan =>
        {
            count = plan.Matches;
            return Task.FromResult( false );
        } );
        Assert.True( count == hits.Count && message is null && !session.HasDrafts && !replacements.CanUndo );
    }

    // #159 (44c49c41) and #648. A revision replacement invalidates the inverse permanently. Unrelated edits do not.
    [ Fact( DisplayName = "Undo belongs to one view and one revision and retains subsequent typing" ) ]
    public async Task OwnsReplacementUndo()
    {
        const BookSide revision = BookSide.Revision;
        const string chapter = "book.xhtml";
        var session = new EditingSession();
        var book = await LoadSourceSample( "revision.epub", TestContext.Current.CancellationToken );
        session.SetBook( revision, book );
        using var first = OpenView( session );
        using var second = OpenView( session );
        var find = first.Find<ReplacementSession>()!;
        var peer = second.Find<ReplacementSession>()!;
        var original = book.GetDocumentSource( chapter );
        var hits = SourceSearch.Find( [ new( revision, chapter, original, false ) ], "judgement", ct: TestContext.Current.CancellationToken ).Matches;
        var plan = session.PreviewReplacement( hits, "verdict" );
        List<bool> enabled = [];
        find.UndoChanged += () => enabled.Add( find.CanUndo );
        Assert.True( find.ApplyReplacement( plan ) );
        Assert.True( find.CanUndo && !peer.CanUndo && !peer.UndoReplacement() );
        var buffer = session.Open( revision, chapter );
        var after = buffer.Draft;
        Assert.True( after != original && book.GetDocumentSource( chapter ) == original );
        var typing = after + "<!-- keep this -->";
        session.UpdateDraft( buffer, typing );
        first.OnChanged();
        Assert.True( Throws<BookOperationRefusedException>( () => find.UndoReplacement() ) );
        Assert.True( buffer.Draft == typing && find.CanUndo );
        session.UpdateDraft( buffer, after );
        Assert.True( find.UndoReplacement() && buffer.Draft == original && !find.CanUndo );
        Assert.True( find.ApplyReplacement( plan ) );
        buffer.Discard();
        session.SetBook( revision, await LoadSourceSample( "revision.epub", TestContext.Current.CancellationToken ) );
        Assert.True( !find.CanUndo && !find.UndoReplacement() );
        first.OnChanged();
        session.SetBook( revision, book );
        first.OnChanged();
        Assert.True( !find.CanUndo && enabled.SequenceEqual( [ true, false, true, false ] ) );
        second.Dispose();
        Assert.True( !peer.ApplyReplacement( plan ) && !session.HasDrafts );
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
