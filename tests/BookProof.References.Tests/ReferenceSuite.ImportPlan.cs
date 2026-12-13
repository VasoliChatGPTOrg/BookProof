using System.Text;
using Vipl.BookProof.Core;
using Vipl.BookProof.Core.Localization;

namespace Vipl.BookProof.References.Tests;

internal sealed partial class ReferenceSuite
{
    private async Task ImportPlanChecks()
    {
        await Test( "An unavailable project, dismissal and duplicate-only imports never write to the device", ImportDestinations );
        await Test( "A bibliographic project preview cannot write into a different revision of the same session", ReplacedImportRevision );
        await Test( "Each bibliographic preview commits only to its own unchanged library", ImportSnapshots );
        await Test( "Import titles stop at eight and never split a surrogate pair", PreviewTitles );
    }

    private static Task<ReferenceImportPlan> PrepareImport( EditingSession session, LocalStore store ) =>
        ReferenceImportPlan.PrepareAsync( session, new( store ), "library.json", Encoding.UTF8.GetBytes( CslImportFixture ), CancellationToken.None );

    // #386, #659. The device is a separate, explicit choice even when there is no open book.
    private static async Task ImportDestinations()
    {
        EditingSession session = new( new() );
        LocalStore store = new();
        var plan = await PrepareImport( session, store );
        Check( plan.Project is null );
        Check( plan.Local.CanImport );
        Check( await plan.ApplyAsync( null, CancellationToken.None ) == 0 );
        Check( await plan.ApplyAsync( ReferenceImportScope.Project, CancellationToken.None ) == 0 );
        Check( store.Writes == 0 );
        Check( await plan.ApplyAsync( ReferenceImportScope.Local, CancellationToken.None ) == 1 );
        Check( store.Saved.Items.Single() == plan.Local.Added.Single() );

        var again = await PrepareImport( session, store );
        Check( again.Local.Duplicates == 1 );
        Check( !again.Local.CanImport );
        Check( await again.ApplyAsync( ReferenceImportScope.Local, CancellationToken.None ) == 0 );
        Check( store.Writes == 1 );
        Check( !session.CanUndo );
    }

    // #386 and #659. Share the unmodified project and device setup from 4323b0db across
    // the independent library and revision replacement checks.
    private static async Task<( EditingSession Session, LocalStore Store, CitationLibrary Original, ReferenceImportPlan Plan )> PrepareProjectImport()
    {
        EditingSession session = new( new()
        {
            After = await LocatorBook()
        } );
        LocalStore store = new();
        return ( session, store, session.Project.Citations, await PrepareImport( session, store ) );
    }

    // #386, #648 and #659. Replacing the revision can keep the same empty citation library.
    // A stale project confirmation must never target the replacement or fall back to the device.
    private static async Task ReplacedImportRevision()
    {
        var ( session, store, original, plan ) = await PrepareProjectImport();
        Check( plan.Project is { CanImport: true } );

        session.SetBook( BookSide.Revision, await LocatorBook() );
        var version = session.ChangeVersion;
        Check( ReferenceEquals( original, session.Project.Citations ) );
        Check( await plan.ApplyAsync( ReferenceImportScope.Project, CancellationToken.None ) == 0 );
        Check( session.ChangeVersion == version && session.HistoryCount == 0 );
        Check( ReferenceEquals( original, session.Project.Citations ) && store.Writes == 0 );
        Check( await plan.ApplyAsync( ReferenceImportScope.Local, CancellationToken.None ) == 1 );
        Check( store.Writes == 1 && session.ChangeVersion == version );
    }

    // #386, #659. An edit between preview and confirmation must survive and never redirect to the other destination.
    private static async Task ImportSnapshots()
    {
        var ( session, store, original, plan ) = await PrepareProjectImport();
        var competing = ParseReferences( "other.ris", RisImportFixture ).Preview( original ).Apply( original );
        store.Saved = competing;
        try
        {
            await plan.ApplyAsync( ReferenceImportScope.Local, CancellationToken.None );
            throw new CheckFailedException( "A stale device preview was accepted" );
        }
        catch ( InvalidDataException error ) when ( error.Message == ReferenceUiText.LocalReferenceLibraryChanged )
        {
            Check( store.Saved == competing );
            Check( store.Writes == 0 );
            Check( !session.CanUndo );
        }

        var second = await PrepareImport( session, store );
        Check( await second.ApplyAsync( ReferenceImportScope.Project, CancellationToken.None ) == 1 );
        var committed = session.Project.Citations;
        Check( committed.Items.Single() == second.Project?.Added.Single() );
        try
        {
            await plan.ApplyAsync( ReferenceImportScope.Project, CancellationToken.None );
            throw new CheckFailedException( "A stale project preview was accepted" );
        }
        catch ( BookOperationRefusedException error ) when ( error.Message == ErrorText.CitationLibraryChanged )
        {
            Check( session.Project.Citations == committed );
            Check( store.Writes == 0 );
            Check( session.HistoryCount == 1 );
        }

        await session.UndoAsync();
        Check( session.Project.Citations == original );
        Check( store.Saved == competing );
    }

    // #386, #659. Keep the existing preview limit and its Unicode boundary when the module owns the title list.
    private static Task PreviewTitles()
    {
        var prefix = new string( 'a', 158 );
        var item = ParseReferences( "library.json", CslImportFixture ).Items.Single();
        var longTitle = item with
        {
            Metadata = item.Metadata with
            {
                Title = prefix + "📖b"
            }
        };
        ReferenceImportPreview preview = new( [ .. Enumerable.Repeat( longTitle, 9 ) ], 0, 0, 0 );
        var titles = preview.Titles.Split( Environment.NewLine );
        Check( titles.Length == 8 );
        Check( titles.All( title => title == prefix + "…" ) );
        return Task.CompletedTask;
    }
}
