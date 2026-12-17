using System.Globalization;
using Vipl.BookProof.Core.Localization;

namespace Vipl.BookProof.References.Tests;

internal sealed partial class ReferenceSuite
{
    private async Task CoordinateWorkbenchChecks()
    {
        await Test( "Defining a scan scheme is undoable and a missing text layer never creates a second edit", DefineScanScheme );
        await Test( "A retired scan view stops between opening a page and revealing its text", RetiredCoordinateNavigation );
        await Test( "A coordinate removed while opening Code can no longer select text", ChangedCoordinateSelection );
        await Test( "A locator export requires the same session and drafts after choosing a file", PendingLocatorExport );
        await Test( "A locator no longer selects text after its marker changes while opening the editor", PendingLocatorSelection );
        // #608 and #659 (2e6525cc). A dialog left open in an old view cannot copy or publish its original locator.
        await Test( "Locator searches and quotations cannot outlive the originating book and reference systems", RetiredQuotation );
        await Test( "A pending clipboard operation cannot report an old quotation after session handover", PendingClipboard );
        await Test( "A backwards selection copies its canonical quotation once and a changed source cannot be quoted", CopySelectedQuotation );
        await Test( "The same Bekker label finds both editions once and names each source in Serbian", CompareSelectedEditions );
        await Test( "Locator maps prepared off the UI thread give the answers of maps built per operation and a stale opening gives nothing", PreparedLocatorMaps );
    }

    // Issue #686 (from #608's open point "the quotation preview builds maps on the UI thread for very large books"): "background large-book
    // mapping". Protects that PrepareAsync builds every scheme's map once and that the quotation, the references at the selection and a
    // search then answer exactly as the synchronous per-operation path does (which keeps its own API and tests), that a cancelled preparation
    // leaves the workbench on that path, and that OpenAsync gives no workbench when the session changed while the maps were built.
    private static async Task PreparedLocatorMaps()
    {
        var ( session, _, _ ) = await CoordinateNavigation();
        var book = session.Project.After!;
        var selection = SelectedQuotation( book );
        ReferenceLocatorWorkbench perOperation = new( book, session.Project.References, selection, Ignore );
        ReferenceLocatorWorkbench prepared = new( book, session.Project.References, selection, Ignore );

        using CancellationTokenSource cancelled = new();
        await cancelled.CancelAsync();
        // The preparation checks its token before any work, so the returned task has already ended.
        Check( Throws<OperationCanceledException>( () => prepared.PrepareAsync( cancelled.Token ).GetAwaiter().GetResult() ) && !prepared.Prepared,
            "A cancelled preparation kept maps" );
        await prepared.PrepareAsync();
        await prepared.PrepareAsync();
        Check( prepared.Prepared, "The maps were not prepared" );

        Check( prepared.AtSelection() == perOperation.AtSelection() && prepared.AtSelection() != ReferenceUiText.ReferenceLocatorAtNothing,
            "The references at the selection differ with prepared maps: " + prepared.AtSelection() );
        foreach ( var scheme in new string?[] { null, KantA.Id, KantB.Id, Stephanus.Id } )
        {
            Check( prepared.Quotation( scheme ) == perOperation.Quotation( scheme ), $"The quotation in {scheme ?? "all schemes"} differs with prepared maps" );
        }
        foreach ( var text in new[]
        {
            "A19–20", "B76", "A53", "514a–c", "B275", "A999"
        } )
        {
            var ( rows, summary ) = await prepared.SearchAsync( text, null );
            var expected = await perOperation.SearchAsync( text, null );
            Check( summary == expected.Summary && rows.Select( row => row.Text ).SequenceEqual( expected.Rows.Select( row => row.Text ) ),
                $"The search for {text} differs with prepared maps" );
        }

        ReferenceLocatorRequest request = new( session, () => session );
        Check( await request.OpenAsync( selection, Ignore, true ) is { Prepared: true, ShowStatus: true }, "A current opening did not prepare its maps" );

        // The session is current when the opening starts and has been handed over once the maps are built.
        var checks = 0;
        ReferenceLocatorRequest handedOver = new( session, () => checks ++ == 0 ? session : null );
        Check( await handedOver.OpenAsync( selection, Ignore, false ) is null && checks == 2, "An opening outlived its session while the maps were built" );
        return;

        static Task Ignore( string text ) => Task.CompletedTask;
    }

    private static async Task<( EditingSession Session, SourceCoordinateWorkbench Workbench, ReferenceCoordinate Target )> CoordinateNavigation()
    {
        var references = LocatorSystems();
        var session = new EditingSession( new()
        {
            After = await LocatorBook()
        } );
        session.ChangeReferences( session.Project.References, references );
        return ( session, new( session, PrivateScan, "edition.pdf", null, 1 ), references.Coordinates[ 0 ] );
    }

    // #607 and #659 (5d2cdbfe, ef8aa00c). A PDF page can finish opening after a
    // replacement view adopts the same project. Neither its text nor its status belongs there.
    private static async Task RetiredCoordinateNavigation()
    {
        var ( session, workbench, target ) = await CoordinateNavigation();
        var history = session.HistoryCount;
        var active = session;
        var revealed = false;
        var status = await workbench.ShowAsync( target.Id,
            () => active,
            page =>
        {
            Check( page == 3 );
            session.ShowPdfPage( page );
            active = new( session.Project );
            return Task.CompletedTask;
        },
            ( _, _ ) =>
        {
            revealed = true;
            return Task.FromResult( true );
        } );
        Check( active != session && !revealed && status is null );
        Check( session.HistoryCount == history && active.HistoryCount == 0 );
    }

    // #607 and #648. The editor rechecks ownership after opening Code. An updated
    // reference library invalidates that selection even if the session itself survives.
    private static async Task ChangedCoordinateSelection()
    {
        var ( session, workbench, target ) = await CoordinateNavigation();
        var library = session.Project.References;
        var message = await workbench.ShowAsync( target.Id,
            () => session,
            page =>
        {
            session.ShowPdfPage( page );
            return Task.CompletedTask;
        },
            ( place, current ) =>
        {
            Check( current() && place.Path == LocatorChapterOne && place.Length == target.Anchor!.Text.Length );
            session.ChangeReferences( library, library with
            {
                Coordinates = library.Coordinates.Remove( target )
            } );
            Check( !current() );
            return Task.FromResult( false );
        } );
        Check( message == ReferenceUiText.SourceCoordinatesContextChanged );
        Check( !session.Project.References.Coordinates.Contains( target ) );
    }

    // #608 and #659 (9db97e3e, 367149f9). Applying drafts belongs to the actual export.
    // Picking its path cannot silently adopt a newer draft or a new view of the same book.
    private static async Task PendingLocatorExport()
    {
        var ( session, _, _ ) = await CoordinateNavigation();
        var active = session;
        ReferenceLocatorRequest request = new( session, () => active );
        ReferenceLocatorChoice choice = new( ExportScheme: KantA.Id, PageList: true );
        List<( string Path, string Scheme, bool Pages )> writes = [];
        Check( await Pick( () => null ) is null );
        Check( await Pick( () => "first.epub" ) is null );
        Check( writes.Single() == ( "first.epub", KantA.Id, true ) );

        var retired = await Pick( () =>
        {
            active = new( session.Project );
            return "retired.epub";
        } );
        Check( retired is null && writes.Count == 1 );

        active = session;
        var changed = await Pick( () =>
        {
            var buffer = session.Open( BookSide.Revision, LocatorChapterOne );
            session.UpdateDraft( buffer, buffer.Draft + " " );
            return "changed.epub";
        } );
        Check( changed == ReferenceUiText.ReferenceLocatorsContextChanged && writes.Count == 1 );
        return;

        Task<string?> Pick( Func<string?> destination ) => request.ApplyAsync( choice,
            ( _, _ ) => throw new InvalidOperationException(),
            book =>
        {
            Check( ReferenceEquals( book, session.Project.After ) );
            return Task.FromResult( destination() );
        },
            ( path, scheme, pages ) =>
        {
            writes.Add( ( path, scheme, pages ) );
            return Task.CompletedTask;
        } );
    }

    // #608 and #659 (9db97e3e, db64c4db). An editor can reopen asynchronously just like
    // a scan page. Check ownership immediately before selecting and before reporting success.
    private static async Task PendingLocatorSelection()
    {
        var ( session, _, target ) = await CoordinateNavigation();
        var library = session.Project.References;
        ReferenceLocatorRequest request = new( session, () => session );
        ReferenceLocatorChoice choice = new( new( 0, LocatorChapterOne, 11 ), new( 0, LocatorChapterOne, 19 ), "A19" );
        var status = await request.ApplyAsync( choice,
            ( place, current ) =>
        {
            Check( current() && place == ( LocatorChapterOne, 11, 8 ) );
            session.ChangeReferences( library, library with
            {
                Coordinates = library.Coordinates.Remove( target )
            } );
            Check( !current() );
            return Task.FromResult( true );
        },
            _ => throw new InvalidOperationException(),
            ( _, _, _ ) => throw new InvalidOperationException() );
        Check( status == ReferenceUiText.ReferenceLocatorsContextChanged );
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

    private static ReferenceSelection SelectedQuotation( Book book )
    {
        var source = book.GetDocumentSource( LocatorChapterOne );
        return new( LocatorChapterOne, source, OffsetOf( source, "Zweiter" ) + "Zweiter".Length, OffsetOf( source, "über Raum." ) );
    }

    // #608, #659 and #648. Copying from a retired selection must leave the existing clipboard untouched.
    private static async Task RetiredQuotation()
    {
        var ( session, _, target ) = await CoordinateNavigation();
        var active = session;
        var copied = 0;
        var book = session.Project.After!;
        var selection = SelectedQuotation( book );
        ReferenceLocatorRequest request = new( session, () => active );
        var dialog = request.Open( selection, Copy, false )!;
        Check( dialog.Quotation( KantA.Id ).Text is not null );
        active = new( session.Project );
        var reason = ReferenceUiText.ReferenceLocatorsContextChanged;
        Check( await dialog.CopyQuotationAsync( KantA.Id ) == reason && copied == 0, "A retired dialog wrote to the clipboard" );
        Check( request.Open( selection, Copy, false ) is null );
        Check( dialog.Quotation( null ) == ( null, reason ) && dialog.AtSelection() == reason );
        var results = await dialog.SearchAsync( "A19", KantA.Id );
        Check( results.Rows.IsEmpty && results.Summary == reason );

        active = session;
        var systems = session.Project.References;
        session.ChangeReferences( systems, systems with
        {
            Coordinates = systems.Coordinates.Remove( target )
        } );
        Check( await dialog.CopyQuotationAsync( null ) == reason && copied == 0 );
        await session.UndoAsync();
        ReferenceLocatorRequest reopened = new( session, () => session );
        var current = reopened.Open( selection, Copy, false )!;
        Check( current.Quotation( KantA.Id ).Text is not null );
        session.SetBook( BookSide.Revision, await LocatorBook() );
        Check( await current.CopyQuotationAsync( KantA.Id ) == reason && copied == 0 );
        return;

        Task Copy( string _ )
        {
            copied ++;
            return Task.CompletedTask;
        }
    }

    // #659 and #608. The OS can finish writing after a new session takes over the same project.
    private static async Task PendingClipboard()
    {
        var ( session, _, _ ) = await CoordinateNavigation();
        var active = session;
        var selection = SelectedQuotation( session.Project.After! );
        TaskCompletionSource completed = new( TaskCreationOptions.RunContinuationsAsynchronously );
        ReferenceLocatorRequest request = new( session, () => active );
        var copied = new List<string>();
        var dialog = request.Open( selection, text =>
        {
            copied.Add( text );
            return completed.Task;
        }, false )!;
        var expected = dialog.Quotation( KantA.Id ).Text;
        var pending = dialog.CopyQuotationAsync( KantA.Id );
        Check( !pending.IsCompleted && copied.Single() == expected );
        active = new( session.Project );
        completed.SetResult();
        Check( await pending == ReferenceUiText.ReferenceLocatorsContextChanged && copied.Count == 1 );
    }

    // #659, #608 (ef8aa00c). A clipboard callback may run only for a selection from the committed revision.
    private static async Task CopySelectedQuotation()
    {
        var book = await LocatorBook();
        var selection = SelectedQuotation( book );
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
            Source = selection.Source + " "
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
