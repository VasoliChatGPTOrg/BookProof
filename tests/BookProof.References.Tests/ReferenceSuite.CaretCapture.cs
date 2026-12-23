using System.Globalization;
using Xunit;

namespace Vipl.BookProof.References.Tests;

/// <summary>
/// Issue #686 (parent #605), transferred from #607's open points "placing a coordinate at the editor caret" and "capture from page-break
/// markers already in the book", and #609's "placing coordinates on the original from the GUI (capture or the caret)". The fixture is the
/// #608 locator book; capture never adds element IDs (#607 owner decision) and never overwrites an existing coordinate.
/// </summary>
public sealed partial class ReferenceSuite
{
    private const string PageMarker93 = "<span epub:type='pagebreak' role='doc-pagebreak' id='p93' aria-label='93'></span>";

    private static ReferenceSystemLibrary LocatorDefinitions() => LocatorSystems() with
    {
        Coordinates = []
    };

    /// <summary>A session with the locator book as the original and as the revision, and the locator schemes without coordinates.</summary>
    private static async Task<EditingSession> LocatorEditions()
    {
        var session = new EditingSession( new()
        {
            Before = await LocatorBook(),
            After = await LocatorBook()
        } );
        session.ChangeReferences( session.Project.References, LocatorDefinitions() );
        return session;
    }

    /// <summary>A session with the book as its revision and the definitions, after the workbench imported the revision's markers of the scheme.</summary>
    private static async Task<( EditingSession Session, SourceCoordinateWorkbench Workbench, string Status )> RevisionMarkersImported( Book book, ReferenceSystemLibrary definitions, ReferenceScheme scheme )
    {
        var session = new EditingSession( new()
        {
            After = book
        } );
        session.ChangeReferences( session.Project.References, definitions );
        SourceCoordinateWorkbench workbench = new( session, PrivateScan, "edition.pdf", null, 1 );
        return ( session, workbench, await workbench.ImportPageMarkersAsync( scheme.Id, BookSide.Revision, TestContext.Current.CancellationToken ) );
    }

    // Issue #686: "caret ... capture". Protects that the anchor quotes the first words after the caret at their offset in the innermost
    // element with an ID (also when the caret stands between elements), that a caret inside a tag, after the last text, outside named
    // elements or in a repeated ID is reported rather than guessed, and that a pending draft is refused.
    [ Fact( DisplayName = "A caret anchors the words after it in the innermost named element and refuses tags, missing text, unnamed text, repeated IDs and drafts" ) ]
    public async Task CaretAnchors()
    {
        var book = await LocatorBook();
        var source = book.GetDocumentSource( LocatorChapterOne );
        Assert.Equal( new( ReferenceCaretStatus.Placed, new( LocatorChapterOne, "b", "Zweiter Absatz über Zeit" ) ), Caret( "<p id='b'>", - 1 ) );
        Assert.Equal( new( ReferenceCaretStatus.Placed, new( LocatorChapterOne, "b", "über Zeit", 15 ) ), Caret( "über Zeit" ) );
        Assert.Equal( ReferenceCaretStatus.InsideMarkup, Caret( "<p id='b'>", 2 ).Status );
        Assert.Equal( ReferenceCaretStatus.NoText, Caret( "nur in A.", "nur in A.".Length ).Status );
        Assert.Throws<BookOperationRefusedException>( () => ReferenceCaretAnchors.At( book, LocatorChapterOne, source + " ", 0, TestContext.Current.CancellationToken ) );

        var other = await ChapterBook( ( "p.xhtml", "<p>Loose words without an ID.</p><p id='x'>One.</p><p id='x'>Two.</p>" ) );
        var loose = other.GetDocumentSource( "p.xhtml" );
        Assert.Equal( ReferenceCaretStatus.NoElementId, ReferenceCaretAnchors.At( other, "p.xhtml", loose, OffsetOf( loose, "Loose" ), TestContext.Current.CancellationToken ).Status );
        Assert.Equal( ReferenceCaretStatus.Ambiguous, ReferenceCaretAnchors.At( other, "p.xhtml", loose, OffsetOf( loose, "Two" ), TestContext.Current.CancellationToken ).Status );
        return;

        ReferenceCaretPlacement Caret( string text, int shift = 0 ) =>
            ReferenceCaretAnchors.At( book, LocatorChapterOne, source, OffsetOf( source, text ) + shift, TestContext.Current.CancellationToken );
    }

    // Issue #686 / #609: "original-side ... labels" and "caret ... capture". Protects that a label assigned at the caret of the read-only
    // original is a verified coordinate of that side on the scan page shown, that its bytes stay as they are, that it is one Undo step, and
    // that an unreadable label or a caret without a named place changes nothing.
    [ Fact( DisplayName = "A label assigned at the caret of the original is a verified original coordinate in one Undo step and keeps the original's bytes" ) ]
    public async Task OriginalCaretAssignment()
    {
        var session = await LocatorEditions();
        var original = session.Project.Before!;
        var source = original.GetDocumentSource( LocatorChapterTwo );
        SourceCoordinateWorkbench workbench = new( session, PrivateScan, "edition.pdf", null, 4 );
        var history = session.HistoryCount;

        Assert.Equal( string.Format( CultureInfo.CurrentCulture, ReferenceUiText.SourceCoordinatesLabelUnreadable, "B" ), workbench.AssignAtCaret( KantA.Id, "B", BookSide.Original, LocatorChapterTwo, source, OffsetOf( source, "Vierter" ) ) );
        Assert.Equal( ReferenceUiText.SourceCoordinatesCaretInsideMarkup, workbench.AssignAtCaret( KantA.Id, "A51", BookSide.Original, LocatorChapterTwo, source, OffsetOf( source, "<p id='d'>" ) + 1 ) );
        Assert.Equal( history, session.HistoryCount );

        var status = workbench.AssignAtCaret( KantA.Id, "A51", BookSide.Original, LocatorChapterTwo, source, OffsetOf( source, "Vierter" ) );
        var assigned = Assert.Single( session.Project.References.Coordinates );
        Assert.Equal( string.Format( CultureInfo.CurrentCulture, ReferenceUiText.SourceCoordinatesAssignedAtCaret, "A51", "Vierter Absatz der zweiten Auflage", 4 ), status );
        Assert.True( assigned is { Side: BookSide.Original, Anchor: { Path: LocatorChapterTwo, ElementId: "d", Start: 0 }, Provenance: { Certainty: ReferenceCertainty.Verified, Scan: PrivateScan, PdfPage: 4 } },
            "The caret label is not a verified original coordinate on the shown scan page" );
        Assert.Equal( source, original.GetDocumentSource( LocatorChapterTwo ) );
        Assert.Equal( history + 1, session.HistoryCount );
        Assert.Equal( ReferenceCoordinateStatus.Resolved, session.Project.References.Resolve( original, BookSide.Original ).Single().Status );

        await session.UndoAsync( TestContext.Current.CancellationToken );
        Assert.Empty( session.Project.References.Coordinates );
    }

    // Issue #686 ("caret/page-break capture", "original-side ... labels"; docs/design/reference-coordinates.md, "Caret and page markers":
    // the dialog offers both). Protects what the dialog asks of the workbench: the label goes to the caret the host gave when the dialog
    // opened, on that caret's own side; without a caret the workbench says so and changes nothing; and the sides whose page markers can
    // be captured are those whose text is loaded, the revision first.
    [ Fact( DisplayName = "The workbench adds a label at the caret the host gave it and offers the page markers of the loaded sides only" ) ]
    public async Task WorkbenchCaret()
    {
        var session = await LocatorEditions();
        var source = session.Project.Before!.GetDocumentSource( LocatorChapterTwo );
        var history = session.HistoryCount;

        SourceCoordinateWorkbench withoutCaret = new( session, PrivateScan, "edition.pdf", null, 4 );
        Assert.Equal( ReferenceUiText.SourceCoordinatesNoCaret, withoutCaret.AssignAtCaret( KantA.Id, "A51" ) );
        Assert.True( session.HistoryCount == history && session.Project.References.Coordinates.IsEmpty );
        Assert.Equal( [ BookSide.Revision, BookSide.Original ], withoutCaret.TextSides );

        SourceCoordinateWorkbench workbench = new( session, PrivateScan, "edition.pdf", null, 4 )
        {
            Caret = new( BookSide.Original, LocatorChapterTwo, source, OffsetOf( source, "Vierter" ) )
        };
        Assert.Equal( string.Format( CultureInfo.CurrentCulture, ReferenceUiText.SourceCoordinatesAssignedAtCaret, "A51", "Vierter Absatz der zweiten Auflage", 4 ),
            workbench.AssignAtCaret( KantA.Id, "A51" ) );
        Assert.True( Assert.Single( session.Project.References.Coordinates ) is { Side: BookSide.Original, Anchor: { Path: LocatorChapterTwo, ElementId: "d" } } );
        Assert.Equal( history + 1, session.HistoryCount );

        var revisionOnly = new EditingSession( new()
        {
            After = await LocatorBook()
        } );
        Assert.Equal( [ BookSide.Revision ], new SourceCoordinateWorkbench( revisionOnly, PrivateScan, "edition.pdf", null, 1 ).TextSides );
    }

    // Issue #686: "page-break capture". Protects that a page-break marker the book carries becomes an observed coordinate anchored by the
    // text after it with the label as written as evidence, that capturing again adds nothing, that an existing coordinate at the place is
    // confirmed or reported as a conflict instead of overwritten, that labels the scheme cannot read are reported, and that the workbench
    // commits the capture as one Undo step without touching the book.
    [ Fact( DisplayName = "Page-break markers in the book become observed coordinates once, never overwrite a place and are one Undo step" ) ]
    public async Task PageMarkerCapture()
    {
        var book = await LocatorBook( PageMarker93 );
        var definitions = LocatorDefinitions();
        var captured = ReferenceBookMarkers.Capture( definitions, book, BookSide.Revision, MeinerPages.Id, TestContext.Current.CancellationToken );
        var page = Assert.Single( captured.Pages );
        // #675, #686. Keep the source page identity alongside the new coordinate.
        Assert.Equal( "p93", page.Page.ElementId );
        Assert.Equal( "93", page.Page.Label );
        var coordinate = Assert.Single( captured.Library.Coordinates );
        Assert.True( page is { Outcome: ScanMarkerOutcome.Added, Placement: ReferenceCaretStatus.Placed } && page.Coordinate == coordinate.Id, "The page marker was not added at a place" );
        Assert.Equal( new CitationAnchor( LocatorChapterTwo, "d", "Vierter Absatz der zweiten Auflage" ), coordinate.Anchor );
        Assert.Equal( new ReferenceProvenance( ReferenceCertainty.Observed )
        {
            Source = "kant-kdrv-meiner",
            Evidence = "93"
        }, coordinate.Provenance );
        captured.Library.Validate();

        var again = ReferenceBookMarkers.Capture( captured.Library, book, BookSide.Revision, MeinerPages.Id, TestContext.Current.CancellationToken );
        Assert.True( again.Library == captured.Library && again.Count( ScanMarkerOutcome.AlreadyCaptured ) == 1, "Capturing the markers again changed the library" );

        var agreeing = Existing( "93" );
        var disagreeing = Existing( "94" );
        var confirmed = ReferenceBookMarkers.Capture( agreeing, book, BookSide.Revision, MeinerPages.Id, TestContext.Current.CancellationToken );
        var conflict = ReferenceBookMarkers.Capture( disagreeing, book, BookSide.Revision, MeinerPages.Id, TestContext.Current.CancellationToken );
        Assert.True( confirmed.Count( ScanMarkerOutcome.Confirmed ) == 1 && confirmed.Library == agreeing, "Agreement changed the existing coordinate" );
        Assert.True( conflict.Count( ScanMarkerOutcome.Conflict ) == 1 && conflict.Library == disagreeing, "A conflicting marker overwrote the place" );

        var numbered = ReferenceBookMarkers.Capture( definitions, book, BookSide.Revision, KantA.Id, TestContext.Current.CancellationToken );
        Assert.True( numbered is { Pages.IsEmpty: true, Unreadable.Length: 1 } && numbered.Library == definitions, "A label the scheme cannot read was captured" );

        var before = book.GetDocumentSource( LocatorChapterTwo );
        var ( session, workbench, status ) = await RevisionMarkersImported( book, definitions, MeinerPages );
        Assert.Equal( string.Format( CultureInfo.CurrentCulture, ReferenceUiText.SourceCoordinatesPageMarkersImported, 1, 0, 0, 0, 0, 0 ), status );
        Assert.Equal( ReferenceUiText.SourceCoordinatesNoSideText, await workbench.ImportPageMarkersAsync( MeinerPages.Id, BookSide.Original, TestContext.Current.CancellationToken ) );
        Assert.True( session.HistoryCount == 2 && book.GetDocumentSource( LocatorChapterTwo ) == before, "The capture was not one step or changed the book" );
        await session.UndoAsync( TestContext.Current.CancellationToken );
        Assert.Empty( session.Project.References.Coordinates );
        return;

        ReferenceSystemLibrary Existing( string label ) => definitions with
        {
            Coordinates = [ Coordinate( MeinerPages, Label( label ), LocatorChapterTwo, "d", "Vierter Absatz der zweiten Auflage" ) with
            {
                Provenance = new( ReferenceCertainty.Verified )
            } ]
        };
    }

    // Issue #686 (from #609's open point "confirming a co-located label pair with one action"): "original-side and co-located labels".
    // Protects that labels of other schemes of the same work at the same place are offered, never recorded on their own (#609 decision: no
    // co-location inference), that uncertain labels, other places, other works and recorded pairs are not offered, and that confirming an
    // offered pair is one Undo step with a stated basis while a pair that is not offered is refused without a change.
    [ Fact( DisplayName = "Co-located labels of one work are offered and confirmed as a correspondence in one Undo step, never recorded on their own" ) ]
    public async Task ColocatedConfirmation()
    {
        var session = new EditingSession( new()
        {
            After = await LocatorBook()
        } );
        session.ChangeReferences( session.Project.References, LocatorSystems() );
        EditionComparisonWorkbench workbench = new( session, null );
        ReferenceLocator a19 = new( KantA.Id, Label( "19" ) );
        ReferenceLocator b33 = new( KantB.Id, Label( "33" ) );
        Assert.Equal( [ ( a19, b33 ), ( a19, new ReferenceLocator( MeinerPages.Id, Label( "93" ) ) ) ], ReferenceCorrespondences.Colocated( session.Project.References, a19 ) );
        Assert.Empty( ReferenceCorrespondences.Colocated( session.Project.References, new( KantA.Id, Label( "52" ) ) ) );
        Assert.Empty( ReferenceCorrespondences.Colocated( session.Project.References, new( Stephanus.Id, Label( "514", "a" ) ) ) );
        Assert.Empty( session.Project.References.Correspondences );
        Assert.Equal( string.Format( CultureInfo.CurrentCulture, ReferenceUiText.EditionComparisonColocatedPair, "A19", "B33" ), workbench.Colocated( a19 )[ 0 ].Text );

        var history = session.HistoryCount;
        Assert.Equal( ReferenceUiText.EditionComparisonNotColocated, workbench.ConfirmColocated( new( KantA.Id, Label( "20" ) ), b33, "" ) );
        Assert.Equal( history, session.HistoryCount );
        Assert.Equal( string.Format( CultureInfo.CurrentCulture, ReferenceUiText.EditionComparisonConfirmedStatus, "A19", "B33" ), workbench.ConfirmColocated( a19, b33, " " ) );
        var confirmed = Assert.Single( session.Project.References.Correspondences );
        Assert.True( confirmed is { Provenance: { Certainty: ReferenceCertainty.Verified, Evidence: var evidence } } && evidence == ReferenceUiText.EditionComparisonColocatedBasis,
            "The confirmed pair does not record its basis" );
        Assert.Equal( history + 1, session.HistoryCount );
        Assert.DoesNotContain( ( a19, b33 ), ReferenceCorrespondences.Colocated( session.Project.References, a19 ) );
        await session.UndoAsync( TestContext.Current.CancellationToken );
        Assert.Empty( session.Project.References.Correspondences );
    }
}
