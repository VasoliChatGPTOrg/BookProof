namespace Vipl.BookProof.Tests;

internal sealed partial class CoreSuite
{
    private async Task Recovery()
    {
        await Test( "Recovery versions keep committed books and every valid or invalid draft apart from the user's project and offer only abandoned workspaces",
            async () =>
            {
                var root = Path.Combine( Path.GetTempPath(), "bookproof-recovery-" + Guid.NewGuid().ToString( "N" ) );
                var projectPath = Path.Combine( root, "user.bookproof" );
                try
                {
                    var project = new ReviewProject
                    {
                        Before = await Sample( "original.html" ).ConfigureAwait( false ),
                        After = await Sample( "revision.epub" ).ConfigureAwait( false )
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
                        var written = await recording.SaveAsync( session, projectPath ).ConfigureAwait( false );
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

                    var recovered = await RecoverySession.LoadAsync( versions[ 0 ] ).ConfigureAwait( false );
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
                        await closing.SaveAsync( session, null ).ConfigureAwait( false );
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
            } ).ConfigureAwait( false );
    }
}
