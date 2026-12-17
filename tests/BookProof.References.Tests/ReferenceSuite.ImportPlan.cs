using Vipl.BookProof.References.Localization;
using Vipl.BookProof.Core.Localization;
using Xunit;

namespace Vipl.BookProof.References.Tests;

public sealed partial class ReferenceSuite
{
    private static Task<string?> PickReferences( ImmutableArray<string> patterns )
    {
        Assert.True( patterns is [ "*.bib", "*.ris", "*.json" ] );
        return Task.FromResult<string?>( Path.Combine( "books", "library.json" ) );
    }

    private static Task<ImmutableArray<byte>> ReadReferences( string path, CancellationToken ct )
    {
        Assert.True( path == Path.Combine( "books", "library.json" ) );
        ct.ThrowIfCancellationRequested();
        return Task.FromResult<ImmutableArray<byte>>( [ .. Encoding.UTF8.GetBytes( CslImportFixture ) ] );
    }

    private static Task<ReferenceImportScope?> UnexpectedPreview( string name, ReferenceImportPlan plan ) => throw new CheckFailedException( "An obsolete read opened the preview" );
    // #386 and #659 (4323b0db, 97857b05). Neither an old picker nor a delayed read may target another revision.
    [ Fact( DisplayName = "A bibliographic file choice and its read belong to the requesting revision" ) ]
    public async Task ImportDuringReplacement()
    {
        var ( session, store, original, _ ) = await PrepareProjectImport();
        ReferenceImportWorkflow workflow = new( () => session, new( store ) );
        var next = await LocatorBook();
        var canceled = await workflow.RunAsync( patterns =>
        {
            session.SetBook( BookSide.Revision, next );
            return PickReferences( patterns );
        },
            ( _, _ ) => throw new CheckFailedException( "A retired picker started a read" ),
            UnexpectedPreview,
            ct: TestContext.Current.CancellationToken );
        Assert.True( canceled is null );
        TaskCompletionSource<ImmutableArray<byte>> read = new( TaskCreationOptions.RunContinuationsAsynchronously );
        var pending = workflow.RunAsync( PickReferences, ( _, _ ) => read.Task, UnexpectedPreview, ct: TestContext.Current.CancellationToken );
        Assert.False( pending.IsCompleted );
        session.SetBook( BookSide.Revision, await LocatorBook() );
        read.SetResult( [ .. Encoding.UTF8.GetBytes( CslImportFixture ) ] );
        Assert.True( await pending is null && ReferenceEquals( session.Project.Citations, original ) );
        Assert.True( store.Writes == 0 && session.HistoryCount == 0 );
    }

    // #648 and #659. Keep actionable errors for the invoking view and retire only superseded reads.
    [ Fact( DisplayName = "A retired library read cannot report failure to a new session" ) ]
    public async Task ImportReadFailure()
    {
        EditingSession session = new();
        LocalStore store = new();
        ReferenceImportWorkflow workflow = new( () => session, new( store ) );
        var failure = new IOException( "read failure" );
        try
        {
            await workflow.RunAsync( PickReferences, ( _, _ ) => Task.FromException<ImmutableArray<byte>>( failure ), UnexpectedPreview, ct: TestContext.Current.CancellationToken );
            throw new CheckFailedException( "The active view lost its read failure" );
        }
        catch ( IOException error ) when ( ReferenceEquals( error, failure ) )
        {
            Assert.Equal( 0, store.Writes );
        }

        var retired = await workflow.RunAsync( PickReferences, ( _, _ ) =>
        {
            session = new();
            return Task.FromException<ImmutableArray<byte>>( failure );
        }, UnexpectedPreview, ct: TestContext.Current.CancellationToken );
        Assert.True( retired is null && store.Writes == 0 );
    }

    // #386 and #659. A preview that outlives its view cannot silently choose the device as a fallback.
    [ Fact( DisplayName = "A local import is explicit and a retired preview cannot write either library" ) ]
    public async Task ImportChoice()
    {
        EditingSession? active = new();
        LocalStore store = new();
        ReferenceImportWorkflow workflow = new( () => active, new( store ) );
        List<( string Name, ReferenceImportPlan Plan )> previews = [];
        var retired = await workflow.RunAsync( PickReferences,
            ReadReferences,
            ( name, plan ) =>
        {
            previews.Add( ( name, plan ) );
            active = null;
            return Task.FromResult<ReferenceImportScope?>( ReferenceImportScope.Local );
        },
            ct: TestContext.Current.CancellationToken );
        var ( file, preview ) = Assert.Single( previews );
        Assert.Equal( "library.json", file );
        Assert.Null( preview.Project );
        Assert.True( preview.Local.CanImport );
        Assert.True( retired is null && store.Writes == 0 );
        active = new();
        var result = await workflow.RunAsync( PickReferences, ReadReferences, ( _, _ ) => Task.FromResult<ReferenceImportScope?>( ReferenceImportScope.Local ), ct: TestContext.Current.CancellationToken );
        Assert.True( result is { Destination: ReferenceImportScope.Local, Count: 1 } );
        Assert.True( store.Writes == 1 && !active.Dirty && !active.CanUndo );
    }

    private static Task<ReferenceImportPlan> PrepareImport( EditingSession session, LocalStore store ) => ReferenceImportPlan.PrepareAsync( session, new( store ), "library.json", Encoding.UTF8.GetBytes( CslImportFixture ), CancellationToken.None );
    // #386, #659. The device is a separate, explicit choice even when there is no open book.
    [ Fact( DisplayName = "An unavailable project, dismissal and duplicate-only imports never write to the device" ) ]
    public async Task ImportDestinations()
    {
        EditingSession session = new( new() );
        LocalStore store = new();
        var plan = await PrepareImport( session, store );
        Assert.True( plan.Project is null );
        Assert.True( plan.Local.CanImport );
        Assert.Equal( 0, await plan.ApplyAsync( null, CancellationToken.None ) );
        Assert.Equal( 0, await plan.ApplyAsync( ReferenceImportScope.Project, CancellationToken.None ) );
        Assert.Equal( 0, store.Writes );
        Assert.Equal( 1, await plan.ApplyAsync( ReferenceImportScope.Local, CancellationToken.None ) );
        Assert.True( store.Saved.Items.Single() == plan.Local.Added.Single() );
        var again = await PrepareImport( session, store );
        Assert.Equal( 1, again.Local.Duplicates );
        Assert.False( again.Local.CanImport );
        Assert.Equal( 0, await again.ApplyAsync( ReferenceImportScope.Local, CancellationToken.None ) );
        Assert.Equal( 1, store.Writes );
        Assert.False( session.CanUndo );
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
    [ Fact( DisplayName = "A bibliographic project preview cannot write into a different revision of the same session" ) ]
    public async Task ReplacedImportRevision()
    {
        var ( session, store, original, plan ) = await PrepareProjectImport();
        Assert.True( plan.Project is { CanImport: true } );
        session.SetBook( BookSide.Revision, await LocatorBook() );
        var version = session.ChangeVersion;
        Assert.True( ReferenceEquals( original, session.Project.Citations ) );
        Assert.Equal( 0, await plan.ApplyAsync( ReferenceImportScope.Project, CancellationToken.None ) );
        Assert.True( session.ChangeVersion == version && session.HistoryCount == 0 );
        Assert.True( ReferenceEquals( original, session.Project.Citations ) && store.Writes == 0 );
        Assert.Equal( 1, await plan.ApplyAsync( ReferenceImportScope.Local, CancellationToken.None ) );
        Assert.True( store.Writes == 1 && session.ChangeVersion == version );
    }

    // #386, #659. An edit between preview and confirmation must survive and never redirect to the other destination.
    [ Fact( DisplayName = "Each bibliographic preview commits only to its own unchanged library" ) ]
    public async Task ImportSnapshots()
    {
        var ( session, store, original, plan ) = await PrepareProjectImport();
        var competing = ParseReferences( "other.ris", RisImportFixture ).Preview( original, ct: TestContext.Current.CancellationToken ).Apply( original );
        store.Saved = competing;
        try
        {
            await plan.ApplyAsync( ReferenceImportScope.Local, CancellationToken.None );
            throw new CheckFailedException( "A stale device preview was accepted" );
        }
        catch ( InvalidDataException error ) when ( error.Message == ReferenceUiText.LocalReferenceLibraryChanged )
        {
            Assert.True( store.Saved == competing );
            Assert.Equal( 0, store.Writes );
            Assert.False( session.CanUndo );
        }

        var second = await PrepareImport( session, store );
        Assert.Equal( 1, await second.ApplyAsync( ReferenceImportScope.Project, CancellationToken.None ) );
        var committed = session.Project.Citations;
        Assert.True( committed.Items.Single() == second.Project?.Added.Single() );
        try
        {
            await plan.ApplyAsync( ReferenceImportScope.Project, CancellationToken.None );
            throw new CheckFailedException( "A stale project preview was accepted" );
        }
        catch ( BookOperationRefusedException error ) when ( error.Message == ReferencesErrors.CitationLibraryChanged )
        {
            Assert.True( session.Project.Citations == committed );
            Assert.Equal( 0, store.Writes );
            Assert.Equal( 1, session.HistoryCount );
        }

        await session.UndoAsync( ct: TestContext.Current.CancellationToken );
        Assert.True( session.Project.Citations == original );
        Assert.True( store.Saved == competing );
    }

    // #386, #659. Keep the existing preview limit and its Unicode boundary when the module owns the title list.
    [ Fact( DisplayName = "Import titles stop at eight and never split a surrogate pair" ) ]
    public void PreviewTitles()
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
        Assert.Equal( 8, titles.Length );
        Assert.True( titles.All( title => title == prefix + "…" ) );
    }
}
