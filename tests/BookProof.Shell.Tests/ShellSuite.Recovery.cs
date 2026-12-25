using System.Collections.Immutable;
using Avalonia.Headless.XUnit;
using Vipl.BookProof.Core;
using Vipl.BookProof.Shell.Dialogs;
using Xunit;

namespace Vipl.BookProof.Shell.Tests;

public sealed partial class ShellSuite
{
    // #651 moves the full abandoned-workspace scenario introduced in 335e6f47 with its owner.
    [ AvaloniaFact( DisplayName = "Recovery versions keep committed books and every valid or invalid draft apart from the user's project and offer only abandoned workspaces" ) ]
    public async Task RecoveryVersions()
    {
        var root = Path.Combine( Path.GetTempPath(), "bookproof-recovery-" + Guid.NewGuid().ToString( "N" ) );
        var projectPath = Path.Combine( root, "user.bookproof" );
        try
        {
            var project = new ReviewProject
            {
                Before = await LoadSourceSample( "original.html", TestContext.Current.CancellationToken ),
                After = await LoadSourceSample( "revision.epub", TestContext.Current.CancellationToken )
            };
            var committed = project.After.Resources.ToDictionary( pair => pair.Key, pair => pair.Value.ToArray() );
            var session = new EditingSession( project );
            var book = session.Open( BookSide.Revision, "book.xhtml" );
            var valid = book.Draft.Replace( "</body>", "<p>Recovered paragraph</p></body>", StringComparison.Ordinal );
            session.UpdateDraft( book, valid );
            var nav = session.Open( BookSide.Revision, "nav.xhtml" );
            session.UpdateDraft( nav, "<invalid" );
            using var recording = RecoverySession.Start( root );
            Assert.True( RecoverySession.FindAbandoned( root ).Count == 0, "A running workspace was offered for recovery" );
            RecoveryVersion? first = null;
            for ( var write = 0; write < RecoverySession.RetainedVersions + 2; write ++ )
            {
                var written = await recording.SaveAsync( session, projectPath, cancellationToken: TestContext.Current.CancellationToken );
                first ??= written;
            }

            Assert.True( !File.Exists( projectPath )
                && session.HasDrafts
                && book.Draft == valid
                && nav is { Draft: "<invalid", Error: not null }, "Writing a recovery version saved the project or applied or changed its drafts" );
            Assert.True( project.After.Resources.All( pair => committed[ pair.Key ].SequenceEqual( pair.Value ) ), "Writing a recovery version changed the committed revision" );
            recording.Abandon();
            var versions = RecoverySession.FindAbandoned( root );
            Assert.True( versions.Count == RecoverySession.RetainedVersions
                && versions.Zip( versions.Skip( 1 ) ).All( pair => pair.First.Created >= pair.Second.Created ),
                $"Expected the {RecoverySession.RetainedVersions} newest versions first, found {versions.Count}" );
            Assert.True( versions.All( version => version.Directory != first!.Directory ), "The oldest version was retained beyond the limit" );
            Assert.True( versions[ 0 ] is { Drafts: 2, InvalidDrafts: 1 }
                && versions[ 0 ].ProjectPath == projectPath
                && versions[ 0 ].RevisionName == project.After.Name );
            var recovered = await RecoverySession.LoadAsync( versions[ 0 ], cancellationToken: TestContext.Current.CancellationToken );
            Assert.True( recovered.ProjectPath == projectPath
                && recovered.Drafts.Count == 2
                && recovered.Drafts.Any( draft => draft is { Side: BookSide.Revision, Path: "book.xhtml" }
                && draft.Source == valid )
                && recovered.Drafts.Any( draft => draft is { Side: BookSide.Revision, Path: "nav.xhtml", Source: "<invalid" } ),
                "The recovery version lost a valid or invalid draft" );
            Assert.True( recovered.Project.After!.Resources.Count == committed.Count
                && recovered.Project.After.Resources.All( pair => committed[ pair.Key ].SequenceEqual( pair.Value ) ),
                "The recovery version did not keep the committed revision bytes" );
            RecoverySession.Discard( versions );
            Assert.True( RecoverySession.FindAbandoned( root ).Count == 0
                && !Directory.EnumerateDirectories( root ).Any(), "Discarded versions remained" );
            using ( var closing = RecoverySession.Start( root ) )
            {
                await closing.SaveAsync( session, null, cancellationToken: TestContext.Current.CancellationToken );
            }

            Assert.True( RecoverySession.FindAbandoned( root ).Count == 0
                && !Directory.EnumerateDirectories( root ).Any(), "A normally closed workspace left recovery versions" );
        }
        finally
        {
            if ( Directory.Exists( root ) )
            {
                Directory.Delete( root, true );
            }
        }
    }

    // #651: repeated writes coalesce and a failed opening must leave the abandoned copy available.
    [ AvaloniaFact( DisplayName = "Workspace recovery keeps a refused restore and clears snapshots only after saving" ) ]
    public async Task RecoveryRefusal()
    {
        var folder = Directory.CreateTempSubdirectory( "bookproof-recover-open" );
        try
        {
            var session = await GeneratedProjectSession();
            var source = session.Open( BookSide.Revision, "book.xhtml" );
            session.UpdateDraft( source, "<invalid" );
            using var abandoned = RecoverySession.Start( folder.FullName );
            await abandoned.SaveAsync( session, null, cancellationToken: TestContext.Current.CancellationToken );
            abandoned.Abandon();
            var messages = new List<string>();
            var failures = new List<Exception>();
            using var recovery = new WorkspaceRecovery( folder.FullName, () => session, () => null, () => 1000, failures.Add );
            await recovery.WriteAsync();
            await recovery.WriteAsync();
            Assert.True( failures.Count == 0 && Directory.GetDirectories( recovery.Directory ).Length == 1 );

            // #518. A phone leaves the application while a version is being written. The edits made since that version began were not recorded.
            session.UpdateDraft( source, "<second" );
            _ = recovery.WriteAsync();
            session.UpdateDraft( source, "<third" );
            await recovery.WriteAsync();
            Assert.Empty( failures );
            Assert.Contains( Directory.GetFiles( recovery.Directory, "drafts.json", SearchOption.AllDirectories ),
                file => File.ReadAllText( file ).Contains( "third", StringComparison.Ordinal ) );
            await recovery.ClearAfterSaveAsync();
            Assert.False( Directory.EnumerateDirectories( recovery.Directory ).Any() );
            await recovery.OfferAsync( Restore, _ => Task.FromResult( false ), messages.Add );
            Assert.True( messages.Count == 0 && RecoverySession.FindAbandoned( folder.FullName ).Count == 1 );
            var restored = await GeneratedProjectSession();
            await recovery.OfferAsync( Restore, snapshot =>
            {
                snapshot.ApplyTo( restored );
                return Task.FromResult( true );
            }, messages.Add );
            Assert.True( restored.Dirty && restored.Open( BookSide.Revision, "book.xhtml" ).Draft == "<invalid" );
            Assert.True( messages.Count == 1 && RecoverySession.FindAbandoned( folder.FullName ).Count == 0 );
        }
        finally
        {
            folder.Delete( true );
        }

        return;
        static Task<RecoveryDecision> Restore( IReadOnlyList<RecoveryVersion> versions ) => Task.FromResult( new RecoveryDecision( RecoveryAction.Restore, versions.Single() ) );
    }

    // Issues #63 (QUALITY-09, "representative large local documents") and #52 (SAVE-09). Every version held the whole scan. A scan of 400 pages
    // was written again after each pause in typing, 427 MB each time, and five copies of it stood on the disk.
    [ AvaloniaFact( DisplayName = "Recovery versions share one copy of the scan, each opens with the scan it was written with, and a save leaves none" ) ]
    public async Task RecoveryVersionsShareScan()
    {
        var token = TestContext.Current.CancellationToken;
        ImmutableArray<byte> scan = [ .. Enumerable.Range( 0, 100_000 ).Select( index => ( byte ) ( index * 7 ) ) ], replacement = [ .. scan.Reverse() ];
        var root = Directory.CreateTempSubdirectory( "bookproof-recovery-scan" );
        try
        {
            var session = await GeneratedProjectSession();
            session.ReplacePdf( scan, "scan.pdf", 1, false );
            using var recording = RecoverySession.Start( root.FullName );
            RecoveryVersion[] versions = [ await Write(), await Write(), await Write() ];
            Assert.Single( Scans() );
            Assert.All( versions, version => Assert.True( new FileInfo( RecoverySession.ProjectArchive( version ) ).Length < scan.Length, "A version holds the scan itself" ) );

            session.ReplacePdf( replacement, "scan.pdf", 1, false );
            var changed = await Write();
            Assert.Equal( 2, Scans().Length );
            Assert.Equal( scan, ( await RecoverySession.LoadAsync( versions[ 0 ], token ) ).Project.PdfContent );
            var recovered = ( await RecoverySession.LoadAsync( changed, token ) ).Project;
            Assert.Equal( replacement, recovered.PdfContent );
            Assert.Equal( "scan.pdf", recovered.PdfName );

            for ( var version = 0; version < RecoverySession.RetainedVersions; version ++ )
            {
                await Write();
            }
            Assert.Single( Scans() );
            recording.Clear();
            Assert.Empty( Scans() );
            Assert.Equal( replacement, ( await RecoverySession.LoadAsync( await Write(), token ) ).Project.PdfContent );
            return;

            Task<RecoveryVersion> Write() => recording.SaveAsync( session, null, token );
            string[] Scans() => Directory.GetFiles( recording.Directory, "*.pdf" );
        }
        finally
        {
            root.Delete( true );
        }
    }

    // A version of an earlier release holds the scan in its project. It has to open after an update of the program (#52, SAVE-09).
    [ AvaloniaFact( DisplayName = "A recovery version that holds its scan in the project still opens" ) ]
    public async Task EarlierRecoveryVersionKeepsScan()
    {
        var token = TestContext.Current.CancellationToken;
        var root = Directory.CreateTempSubdirectory( "bookproof-recovery-earlier" );
        try
        {
            var session = await GeneratedProjectSession();
            session.ReplacePdf( [ 1, 2, 3 ], "scan.pdf", 1, false );
            using var recording = RecoverySession.Start( root.FullName );
            var version = await recording.SaveAsync( session, null, token ) with
            {
                Scan = null
            };
            await session.Project.SaveAsync( RecoverySession.ProjectArchive( version ), token );
            Assert.Equal( [ 1, 2, 3 ], ( await RecoverySession.LoadAsync( version, token ) ).Project.PdfContent );
        }
        finally
        {
            root.Delete( true );
        }
    }

    // Issue #63 (QUALITY-09, "representative large local documents"). A program that ended while it wrote its first version left up to a whole
    // scan that was never offered and never removed.
    [ AvaloniaFact( DisplayName = "The next start removes what an interrupted first recovery version left, and no folder of a running workspace" ) ]
    public async Task InterruptedRecoveryIsRemoved()
    {
        var root = Directory.CreateTempSubdirectory( "bookproof-recovery-unfinished" );
        try
        {
            using var interrupted = RecoverySession.Start( root.FullName );
            await File.WriteAllTextAsync( Path.Combine( Directory.CreateDirectory( Path.Combine( interrupted.Directory, "version" ) ).FullName, "project.bookproof" ), "PK",
                TestContext.Current.CancellationToken );
            interrupted.Abandon();
            using var running = RecoverySession.Start( root.FullName );
            var starting = root.CreateSubdirectory( "starting" );
            var session = await GeneratedProjectSession();
            using var recovery = new WorkspaceRecovery( root.FullName, () => session, () => null, () => 1000, error => Assert.Fail( error.Message ) );

            await recovery.OfferAsync( _ => throw new InvalidOperationException( "There is nothing to offer" ), _ => Task.FromResult( false ), Assert.Fail );

            Assert.False( Directory.Exists( interrupted.Directory ), "The unfinished folder is still there" );
            Assert.True( Directory.Exists( running.Directory ) && Directory.Exists( recovery.Directory ) && Directory.Exists( starting.FullName ),
                "A folder of another workspace was removed" );
        }
        finally
        {
            root.Delete( true );
        }
    }

    // TD-75 (#621) and #651: keep the original byte comparison with the recovery writer.
    [ AvaloniaFact( DisplayName = "Generated recovery JSON matches the reflection serializer" ) ]
    public async Task GeneratedRecoveryJson()
    {
        var session = await GeneratedProjectSession();
        var root = Directory.CreateTempSubdirectory( "bookproof-generated-recovery" ).FullName;
        try
        {
            var path = Path.Combine( root, "project.bookproof" );
            await session.Project.SaveAsync( path, cancellationToken: TestContext.Current.CancellationToken );
            using var recording = RecoverySession.Start( Path.Combine( root, "recovery" ) );
            var book = session.Open( BookSide.Revision, "book.xhtml" );
            session.UpdateDraft( book, book.Draft.Replace( "</body>", "<p>Čitanje</p></body>", StringComparison.Ordinal ) );
            var version = await recording.SaveAsync( session, path, cancellationToken: TestContext.Current.CancellationToken );
            var drafts = await RecoverySession.LoadDraftsAsync( version, cancellationToken: TestContext.Current.CancellationToken );
            Assert.True( ( await File.ReadAllBytesAsync( Path.Combine( version.Directory, "drafts.json" ), cancellationToken: TestContext.Current.CancellationToken ) ).AsSpan().SequenceEqual( ReflectionReference.SerializeToUtf8Bytes( drafts.ToArray() ) )
                && ( await File.ReadAllBytesAsync( Path.Combine( version.Directory, "version.json" ), cancellationToken: TestContext.Current.CancellationToken ) ).AsSpan().SequenceEqual( ReflectionReference.SerializeToUtf8Bytes( version with
                {
                    Directory = ""
                } ) ),
                "The generated recovery files differ from the reflection output" );
        }
        finally
        {
            Directory.Delete( root, true );
        }
    }
}
