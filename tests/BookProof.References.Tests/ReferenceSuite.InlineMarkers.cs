using System.Text.Json;
using Xunit;

namespace Vipl.BookProof.References.Tests;

/// <summary>
/// Issue #686 ("inline Design/Code markers", transferred from #608 "display optional inline/status reference markers", whose record says
/// "no inline marker drawing in Code or Design"): the canonical labels standing in a revision document, which the Code and Design views
/// draw beside the text, and the saved choice to show them. The fixture is #608's locator book and systems.
/// </summary>
public sealed partial class ReferenceSuite
{
    /// <summary>A session with the locator book as its revision and the locator systems with their coordinates.</summary>
    private static async Task<EditingSession> LocatorSession()
    {
        var session = new EditingSession( new()
        {
            After = await LocatorBook()
        } );
        session.ChangeReferences( session.Project.References, LocatorSystems() );
        return session;
    }

    /// <summary>The markers handed to drawing, which must be ready: the maps are built or there is nothing to wait for.</summary>
    private static ImmutableArray<ReferenceInlineMarker> Prepared( ReferencePositionStatus status, EditingSession session, string path )
    {
        Assert.True( status.TryPreparedMarkers( session, path, out var markers ), "Drawing was told to wait for maps that are built" );
        return markers;
    }

    /// <summary>A scheme's label as it is drawn where a text begins in a document's source.</summary>
    private static ( string Label, int Offset, bool Ambiguous ) DrawnAt( ReferenceScheme scheme, string label, string source, string text, bool ambiguous = false ) =>
        ( scheme.Format( Label( label ) ), OffsetOf( source, text ), ambiguous );

    private static ( string Label, int Offset, bool Ambiguous )[] Drawn( ImmutableArray<ReferenceInlineMarker> markers ) =>
        [ .. markers.Select( marker => ( marker.Label, marker.Offset, marker.Ambiguous ) ) ];

    // #686 "inline Design/Code markers" with "preserve explicit unresolved/ambiguous cases": every placed coordinate of a document gives
    // one label at the source offset where its text begins, labels of parallel schemes at one place keep the library's scheme order, an
    // uncertain or repeated label stays marked as such, and an unplaced coordinate (B275, the second A53) gives no label at all.
    [ Fact( DisplayName = "The labels of a revision document stand where their text begins, keep uncertain labels marked and leave unplaced ones out" ) ]
    public async Task InlineMarkerPlaces()
    {
        var session = await LocatorSession();
        var ct = TestContext.Current.CancellationToken;
        ReferencePositionStatus status = new();
        Assert.False( status.TryPreparedMarkers( session, LocatorChapterTwo, out var early ), "Labels were offered before the maps were built" );
        Assert.True( early.IsEmpty );

        var one = session.Project.After!.GetDocumentSource( LocatorChapterOne );
        var first = await status.MarkersAsync( session, LocatorChapterOne, ct );
        Assert.Equal( [ DrawnAt( KantA, "19", one, "Erster Absatz" ),
            DrawnAt( KantB, "33", one, "Erster Absatz" ),
            DrawnAt( MeinerPages, "93", one, "Erster Absatz" ),
            DrawnAt( KantA, "20", one, "Zweiter Absatz" ),
            DrawnAt( KantB, "34", one, "Zweiter Absatz" ),
            DrawnAt( KantA, "21", one, "Dritter Absatz" ) ],
            Drawn( first ) );
        Assert.Equal( [ KantA.Id, KantB.Id, MeinerPages.Id ], first.Take( 3 ).Select( marker => marker.Scheme ) );

        var two = session.Project.After!.GetDocumentSource( LocatorChapterTwo );
        var second = await status.MarkersAsync( session, LocatorChapterTwo, ct );
        Assert.Equal( [ DrawnAt( KantA, "51", two, "Vierter Absatz" ),
            DrawnAt( KantB, "75", two, "Vierter Absatz" ),
            DrawnAt( KantA, "52", two, "Fünfter Absatz" ),
            DrawnAt( KantB, "76", two, "Fünfter Absatz", true ),
            DrawnAt( KantA, "53", two, "Zeichen", true ) ],
            Drawn( second ) );
        Assert.Equal( second, Prepared( status, session, LocatorChapterTwo ) );
        Assert.Equal( first, Prepared( status, session, LocatorChapterOne ) );

        var greek = Assert.Single( await status.MarkersAsync( session, LocatorGreek, ct ) );
        Assert.Equal( ( Stephanus.Id, Stephanus.Format( Label( "514", "a" ) ), false ), ( greek.Scheme, greek.Label, greek.Ambiguous ) );
        Assert.True( ( await status.MarkersAsync( session, LocatorNavigation, ct ) ).IsEmpty, "A document without coordinates got labels" );
    }

    // #686 with #608 "reflow, font/zoom and print profile must not alter canonical locators" and the status bar's rule (#659): the labels
    // describe the committed revision only. They follow edited references and Undo, are withheld while the document has a draft (whose
    // offsets are not the committed text) and return with the committed text; a stale set is never handed to drawing, and a draft in one
    // document leaves the labels of the others ready, since the maps describe the committed book and references only.
    [ Fact( DisplayName = "Inline labels follow edited references and Undo and are withheld for a draft and for a stale map" ) ]
    public async Task InlineMarkerCurrency()
    {
        var session = await LocatorSession();
        var ct = TestContext.Current.CancellationToken;
        ReferencePositionStatus status = new();
        var library = session.Project.References;
        var all = await status.MarkersAsync( session, LocatorChapterTwo, ct );
        Assert.Equal( 5, all.Length );
        Assert.True( status.MarkersAsync( session, LocatorChapterTwo, new CancellationToken( true ) ).IsCanceled );

        session.ChangeReferences( library, library with
        {
            Coordinates = [ .. library.Coordinates.Where( coordinate => coordinate.Scheme != KantB.Id ) ]
        } );
        Assert.False( status.TryPreparedMarkers( session, LocatorChapterTwo, out var stale ), "Labels of the earlier references were handed to drawing" );
        Assert.True( stale.IsEmpty );
        Assert.True( await status.PrepareAsync( session, ct ) );
        var onlyA = Prepared( status, session, LocatorChapterTwo );
        Assert.Equal( [ KantA.Id, KantA.Id, KantA.Id ], onlyA.Select( marker => marker.Scheme ) );
        Assert.Equal( onlyA, await status.MarkersAsync( session, LocatorChapterTwo, ct ) );

        await session.UndoAsync( ct: ct );
        Assert.False( status.TryPreparedMarkers( session, LocatorChapterTwo, out _ ), "Labels from before the Undo were handed to drawing" );
        Assert.Equal( all, await status.MarkersAsync( session, LocatorChapterTwo, ct ) );

        var buffer = session.Open( BookSide.Revision, LocatorChapterTwo );
        session.UpdateDraft( buffer, buffer.Draft.Replace( "Vierter", "Der vierte", StringComparison.Ordinal ) );
        Assert.True( ( await status.MarkersAsync( session, LocatorChapterTwo, ct ) ).IsEmpty, "A draft got the committed text's labels" );
        Assert.True( Prepared( status, session, LocatorChapterTwo ).IsEmpty, "A draft's drawing got the committed text's labels" );
        Assert.Equal( 6, Prepared( status, session, LocatorChapterOne ).Length );
        Assert.Equal( 6, ( await status.MarkersAsync( session, LocatorChapterOne, ct ) ).Length );

        session.UpdateDraft( buffer, buffer.Baseline );
        Assert.Equal( all, await status.MarkersAsync( session, LocatorChapterTwo, ct ) );

        var bare = new EditingSession( new()
        {
            After = await LocatorBook()
        } );
        Assert.True( Prepared( status, bare, LocatorChapterTwo ).IsEmpty, "A book without schemes made drawing wait" );
        Assert.True( await status.PrepareAsync( bare, ct ) );
    }

    // #686 "inline Design/Code markers" beside "persisted status choice": the choice to draw the labels is saved in the same project
    // section as the status bar choice. Recording one keeps the other, a section written before the inline choice existed reads as off,
    // and neither choice is an Undo step or a change of the session.
    [ Fact( DisplayName = "The inline label choice is saved with the project beside the status bar choice, and recording one keeps the other" ) ]
    public Task InlineChoicePersistence() => WithSavedLocatorProject( "bookproof-reference-inline-",
        async ( session, library, directory ) =>
    {
        Assert.False( ReferenceViewChoices.InlineVisible( session.Project ) );
        ChosenWithoutHistory( session, ReferenceViewChoices.ShowInline, ReferenceViewChoices.InlineVisible );
        Assert.False( ReferenceViewChoices.StatusVisible( session.Project ) );
        ChosenWithoutHistory( session, ReferenceViewChoices.ShowStatus, ReferenceViewChoices.StatusVisible );
        Assert.True( ReferenceViewChoices.InlineVisible( session.Project ), "Recording the status bar choice dropped the inline choice" );

        var ( _, chosen ) = await SavedAndReopened( session.Project, directory, "chosen", library );
        Assert.True( ReferenceViewChoices.InlineVisible( chosen ) && ReferenceViewChoices.StatusVisible( chosen ) );
        Assert.True( ReferenceViewChoices.ShowInline( chosen, false ) );
        Assert.True( ReferenceViewChoices.StatusVisible( chosen ), "Clearing the inline choice dropped the status bar choice" );
        var ( _, cleared ) = await SavedAndReopened( chosen, directory, "cleared", library );
        Assert.False( ReferenceViewChoices.InlineVisible( cleared ) );
        Assert.True( ReferenceViewChoices.StatusVisible( cleared ) );

        // The section as it was written before the inline choice existed (355fa652a).
        Assert.True( cleared.TryWriteModule( ReferenceViewSection, 1, new( 1, JsonElement.Parse( """{"status":true}""" ) ) ) );
        var ( _, earlier ) = await SavedAndReopened( cleared, directory, "earlier", library );
        Assert.True( ReferenceViewChoices.StatusVisible( earlier ) );
        Assert.False( ReferenceViewChoices.InlineVisible( earlier ) );
        Assert.True( ReferenceViewChoices.ShowInline( earlier, true ) );
        Assert.True( ReferenceViewChoices.StatusVisible( earlier ) && ReferenceViewChoices.InlineVisible( earlier ) );
        await NewerViewSectionIsKept( earlier, directory, library, ReferenceViewChoices.ShowInline, ReferenceViewChoices.InlineVisible );
    } );
}
