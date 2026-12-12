using System.Globalization;
using Vipl.BookProof.Core;
using Vipl.BookProof.Core.Localization;

namespace Vipl.BookProof.References.Tests;

internal sealed partial class ReferenceSuite
{
    private async Task CoordinateWorkbenchChecks()
    {
        await Test( "Defining a scan scheme is undoable and a missing text layer never creates a second edit", DefineScanScheme );
        await Test( "A backwards selection copies its canonical quotation once and a changed source cannot be quoted", CopySelectedQuotation );
        await Test( "The same Bekker label finds both editions once and names each source in Serbian", CompareSelectedEditions );
    }

    // #659, #607. The same session owns the undo history with or without the Studio dialog.
    private static async Task DefineScanScheme()
    {
        var session = new EditingSession( new()
        {
            After = await LocatorBook()
        } );
        var original = session.Project.References;
        SourceCoordinateWorkbench coordinates = new( session, PrivateScan, "edition.pdf", null, 1 );
        Check( coordinates.Define( " ", "A" ).Scheme is null );
        Check( session.HistoryCount == 0 );
        var defined = coordinates.Define( "Kant A", "A" );
        var scheme = coordinates.Schemes.Single().Id;
        Check( scheme == defined.Scheme );
        Check( await coordinates.ImportAsync( scheme ) == ReferenceUiText.SourceCoordinatesNoText );
        Check( session.HistoryCount == 1 );
        await session.UndoAsync();
        Check( session.Project.References == original );
        Check( await coordinates.ImportAsync( scheme ) == ErrorText.ReferenceSchemeNotFound );
        Check( !session.CanUndo );
        Check( session.CanRedo );
    }

    // #659, #608. A clipboard callback may run only for a selection from the committed revision.
    private static async Task CopySelectedQuotation()
    {
        var book = await LocatorBook();
        var source = book.GetDocumentSource( LocatorChapterOne );
        ReferenceSelection selection = new( LocatorChapterOne, source, OffsetOf( source, "Zweiter" ) + "Zweiter".Length, OffsetOf( source, "über Raum." ) );
        var systems = LocatorSystems();
        List<string> copied = [];
        ReferenceLocatorWorkbench locators = new( book, systems, selection, Copy );
        var found = await locators.SearchAsync( "A19–20", KantA.Id );
        Check( found.Rows.Single().Lookup.Status == ReferenceLookupStatus.Found );
        await locators.CopyQuotationAsync( KantA.Id );
        var expected = string.Format( CultureInfo.CurrentCulture, ReferenceUiText.ReferenceQuotationFormat, "über Raum. Zweiter", "A19–20" );
        Check( copied.Single() == expected );

        ReferenceLocatorWorkbench stale = new( book, systems, selection with
        {
            Source = source + " "
        }, Copy );
        Check( stale.AtSelection() == ReferenceUiText.ReferenceLocatorAtNothing );
        Check( await stale.CopyQuotationAsync( KantA.Id ) == ErrorText.ReferenceQuotationDraftPending );
        Check( copied.Count == 1 );
        return;

        Task Copy( string text )
        {
            copied.Add( text );
            return Task.CompletedTask;
        }
    }

    // #659, #609, #521. A module consumer can compare two witnesses offline with the localized source captions.
    private static async Task CompareSelectedEditions()
    {
        var session = new EditingSession( new()
        {
            Before = await EthicsOriginal(),
            After = await EthicsTranslation()
        } );
        session.ChangeReferences( session.Project.References, EthicsSystems() );
        EditionComparisonWorkbench editions = new( session, null );
        var unavailable = await editions.CompareAsync( "1094a1", Bekker.Id, [ ReferenceWitnessKind.Scan ] );
        Check( unavailable.Rows.IsEmpty );
        Check( unavailable.Summary == ReferenceUiText.EditionComparisonNoSources );

        var initial = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo( "sr-Cyrl" );
            var result = await editions.CompareAsync( "1094a1", Bekker.Id,
                [ ReferenceWitnessKind.Original, ReferenceWitnessKind.Revision, ReferenceWitnessKind.Original ] );
            Check( result.Rows.Length == 2 );
            Check( result.Rows.All( row => row.Match.Status == ReferenceMatchStatus.Exact ) );
            var captions = result.Rows.ToDictionary( row => row.Match.Witness.Kind, row => row.Text );
            Check( captions[ ReferenceWitnessKind.Original ].Contains( "Оригинал", StringComparison.Ordinal ) );
            Check( captions[ ReferenceWitnessKind.Revision ].Contains( "Ревизија", StringComparison.Ordinal ) );
            Check( EditionComparisonWorkbench.Targets( result.Rows[ 0 ].Comparison, editions.Library )?.Matches.Length == 2 );
        }
        finally
        {
            CultureInfo.CurrentUICulture = initial;
        }

        Check( session.HistoryCount == 1 );
    }
}
