using Vipl.BookProof.Core;
using Vipl.BookProof.Shell.Dialogs;

namespace Vipl.BookProof.Shell.Tests;

internal sealed partial class ShellSuite
{
    private async Task Recovery()
    {
        // #651 moves the full abandoned-workspace scenario introduced in 335e6f47 with its owner.
        await Test( "Recovery versions keep committed books and every valid or invalid draft apart from the user's project and offer only abandoned workspaces",
            async () =>
            {
                var root = Path.Combine( Path.GetTempPath(), "bookproof-recovery-" + Guid.NewGuid().ToString( "N" ) );
                var projectPath = Path.Combine( root, "user.bookproof" );
                try
                {
                    var project = new ReviewProject
                    {
                        Before = await LoadSourceSample( "original.html" ),
                        After = await LoadSourceSample( "revision.epub" )
                    };
                    var committed = project.After.Resources.ToDictionary( pair => pair.Key, pair => pair.Value.ToArray() );
                    var session = new EditingSession( project );
                    var book = session.Open( BookSide.Revision, "book.xhtml" );
                    var valid = book.Draft.Replace( "</body>", "<p>Recovered paragraph</p></body>", StringComparison.Ordinal );
                    session.UpdateDraft( book, valid );
                    var nav = session.Open( BookSide.Revision, "nav.xhtml" );
                    session.UpdateDraft( nav, "<invalid" );

                    using var recording = RecoverySession.Start( root );
                    Check( RecoverySession.FindAbandoned( root ).Count == 0, "A running workspace was offered for recovery" );
                    RecoveryVersion? first = null;
                    for ( var write = 0; write < RecoverySession.RetainedVersions + 2; write ++ )
                    {
                        var written = await recording.SaveAsync( session, projectPath );
                        first ??= written;
                    }

                    Check( !File.Exists( projectPath ) && session.HasDrafts && book.Draft == valid && nav is { Draft: "<invalid", Error: not null },
                        "Writing a recovery version saved the project or applied or changed its drafts" );
                    Check( project.After.Resources.All( pair => committed[ pair.Key ].SequenceEqual( pair.Value ) ), "Writing a recovery version changed the committed revision" );

                    recording.Abandon();
                    var versions = RecoverySession.FindAbandoned( root );
                    Check( versions.Count == RecoverySession.RetainedVersions && versions.Zip( versions.Skip( 1 ) ).All( pair => pair.First.Created >= pair.Second.Created ),
                        $"Expected the {RecoverySession.RetainedVersions} newest versions first, found {versions.Count}" );
                    Check( versions.All( version => version.Directory != first!.Directory ), "The oldest version was retained beyond the limit" );
                    Check( versions[ 0 ] is { Drafts: 2, InvalidDrafts: 1 } && versions[ 0 ].ProjectPath == projectPath && versions[ 0 ].RevisionName == project.After.Name );

                    var recovered = await RecoverySession.LoadAsync( versions[ 0 ] );
                    Check( recovered.ProjectPath == projectPath && recovered.Drafts.Count == 2
                                                                && recovered.Drafts.Any( draft => draft is { Side: BookSide.Revision, Path: "book.xhtml" } && draft.Source == valid )
                                                                && recovered.Drafts.Any( draft => draft is { Side: BookSide.Revision, Path: "nav.xhtml", Source: "<invalid" } ),
                        "The recovery version lost a valid or invalid draft" );
                    Check( recovered.Project.After!.Resources.Count == committed.Count && recovered.Project.After.Resources.All( pair => committed[ pair.Key ].SequenceEqual( pair.Value ) ),
                        "The recovery version did not keep the committed revision bytes" );

                    RecoverySession.Discard( versions );
                    Check( RecoverySession.FindAbandoned( root ).Count == 0 && !Directory.EnumerateDirectories( root ).Any(), "Discarded versions remained" );
                    using ( var closing = RecoverySession.Start( root ) )
                    {
                        await closing.SaveAsync( session, null );
                    }

                    Check( RecoverySession.FindAbandoned( root ).Count == 0 && !Directory.EnumerateDirectories( root ).Any(), "A normally closed workspace left recovery versions" );
                }
                finally
                {
                    if ( Directory.Exists( root ) )
                    {
                        Directory.Delete( root, true );
                    }
                }
            } );

        // #651: repeated writes coalesce and a failed opening must leave the abandoned copy available.
        await Test( "Workspace recovery keeps a refused restore and clears snapshots only after saving",
            async () =>
            {
                var folder = Directory.CreateTempSubdirectory( "bookproof-recover-open" );
                try
                {
                    var session = await GeneratedProjectSession();
                    var source = session.Open( BookSide.Revision, "book.xhtml" );
                    session.UpdateDraft( source, "<invalid" );
                    using var abandoned = RecoverySession.Start( folder.FullName );
                    await abandoned.SaveAsync( session, null );
                    abandoned.Abandon();

                    var messages = new List<string>();
                    var failures = new List<Exception>();
                    using var recovery = new WorkspaceRecovery( folder.FullName, () => session, () => null, () => 1000, failures.Add );
                    await recovery.WriteAsync();
                    await recovery.WriteAsync();
                    Check( failures.Count == 0 && Directory.GetDirectories( recovery.Directory ).Length == 1 );
                    await recovery.ClearAfterSaveAsync();
                    Check( !Directory.EnumerateDirectories( recovery.Directory ).Any() );

                    await recovery.OfferAsync( Restore, _ => Task.FromResult( false ), messages.Add );
                    Check( messages.Count == 0 && RecoverySession.FindAbandoned( folder.FullName ).Count == 1 );
                    var restored = await GeneratedProjectSession();
                    await recovery.OfferAsync( Restore, snapshot =>
                    {
                        snapshot.ApplyTo( restored );
                        return Task.FromResult( true );
                    }, messages.Add );
                    Check( restored.Dirty && restored.Open( BookSide.Revision, "book.xhtml" ).Draft == "<invalid" );
                    Check( messages.Count == 1 && RecoverySession.FindAbandoned( folder.FullName ).Count == 0 );
                }
                finally
                {
                    folder.Delete( true );
                }

                return;

                static Task<RecoveryDecision> Restore( IReadOnlyList<RecoveryVersion> versions ) =>
                    Task.FromResult( new RecoveryDecision( RecoveryAction.Restore, versions.Single() ) );
            } );

        // TD-75 (#621) and #651: keep the original byte comparison with the recovery writer.
        await Test( "Generated recovery JSON matches the reflection serializer",
            async () =>
            {
                var session = await GeneratedProjectSession();
                var root = Directory.CreateTempSubdirectory( "bookproof-generated-recovery" ).FullName;
                try
                {
                    var path = Path.Combine( root, "project.bookproof" );
                    await session.Project.SaveAsync( path );
                    using var recording = RecoverySession.Start( Path.Combine( root, "recovery" ) );
                    var book = session.Open( BookSide.Revision, "book.xhtml" );
                    session.UpdateDraft( book, book.Draft.Replace( "</body>", "<p>Čitanje</p></body>", StringComparison.Ordinal ) );
                    var version = await recording.SaveAsync( session, path );
                    var drafts = await RecoverySession.LoadDraftsAsync( version );
                    Check( ( await File.ReadAllBytesAsync( Path.Combine( version.Directory, "drafts.json" ) ) ).AsSpan().SequenceEqual( ReflectionReference.SerializeToUtf8Bytes( drafts.ToArray() ) )
                           && ( await File.ReadAllBytesAsync( Path.Combine( version.Directory, "version.json" ) ) ).AsSpan().SequenceEqual( ReflectionReference.SerializeToUtf8Bytes( version with
                           {
                               Directory = ""
                           } ) ),
                        "The generated recovery files differ from the reflection output" );
                }
                finally
                {
                    Directory.Delete( root, true );
                }
            } );
    }
}
