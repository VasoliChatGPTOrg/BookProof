using Vipl.BookProof.Core;

namespace Vipl.BookProof.References.Tests;

internal sealed partial class ReferenceSuite
{
    private async Task LocalLibraryChecks()
    {
        await Test( "The local reference file preserves its schema, Unicode records and update lock", LocalFileRoundTrip );
        await Test( "A corrupt local library cannot be mistaken for a missing or empty one", RefuseDamagedLibrary );

        // #386/#659: project-only data must never enter the device library, even through a valid project snapshot.
        await Test( "Local storage rejects project styles, bibliography settings and citation anchors on both read and write",
            async () =>
        {
            var records = ParseReferences( "works.json", CslImportFixture ).Preview( new() ).Apply( new() );
            var anchor = new CitationAnchor( "book.xhtml", "citation", "[1]" );
            CitationOccurrence occurrence = new( Guid.NewGuid(), CitationOwnership.LinkedExisting, anchor, [ new( records.Items.Single().Key ) ] );
            foreach ( var project in new[]
            {
                records with
                {
                    Style = "chicago-author-date"
                },
                records with
                {
                    Bibliography = new( "Works cited" )
                },
                records with
                {
                    Occurrences = [ occurrence ]
                }
            } )
            {
                project.Validate();
                var store = new LocalStore
                {
                    Saved = records
                };
                var library = new LocalReferenceLibrary( store );
                await RefusesProject( library.TryReplaceAsync( records, project, CancellationToken.None ) );
                Check( store.Saved == records && store is { Writes: 0, Locked: false } );

                store.Saved = project;
                await RefusesProject( library.ReadAsync( CancellationToken.None ) );
            }
        } );

        // #659: an import must re-read the device library under its edit lock and preserve a competing writer.
        await Test( "The local import checks its snapshot under the lock and releases the lock on conflicts and cancellation",
            async () =>
        {
            var store = new LocalStore();
            var library = new LocalReferenceLibrary( store );
            var snapshot = await library.ReadAsync( CancellationToken.None );
            var incoming = ParseReferences( "works.json", CslImportFixture ).Preview( snapshot ).Apply( snapshot );
            var competing = ParseReferences( "works.ris", RisImportFixture ).Preview( snapshot ).Apply( snapshot );
            store.OnLock = () => store.Saved = competing;
            Check( !await library.TryReplaceAsync( snapshot, incoming, CancellationToken.None ) );
            Check( store.Saved == competing && store is { Writes: 0, Locked: false } );

            using var cancellation = new CancellationTokenSource();
            store.OnLock = cancellation.Cancel;
            try
            {
                await library.TryReplaceAsync( competing, incoming, cancellation.Token );
                throw new CheckFailedException( "The cancelled import completed" );
            }
            catch ( OperationCanceledException error ) when ( error.CancellationToken == cancellation.Token )
            {
                Check( store.Saved == competing && store is { Writes: 0, Locked: false } );
            }

            store.OnLock = null;
            Check( await library.TryReplaceAsync( competing, incoming, CancellationToken.None ) );
            Check( store is { Writes: 1, Locked: false } && await library.ReadAsync( CancellationToken.None ) == incoming );
        } );
    }

    private static async Task RefusesProject( Task operation )
    {
        try
        {
            await operation;
            throw new CheckFailedException( "Device storage accepted a project snapshot" );
        }
        catch ( InvalidDataException )
        {
            // The domain rejected a valid project because it carries more than local records.
        }
    }

    private sealed class LocalStore : ILocalReferenceStore
    {
        private readonly SuppressionScope _edit = new();

        internal CitationLibrary Saved { get; set; } = new();
        internal Action? OnLock { get; set; }
        internal int Writes { get; private set; }

        internal bool Locked => _edit.Suppressed;

        public CitationLibrary Read() => Saved;

        public IDisposable LockForUpdate()
        {
            var edit = _edit.Enter();
            OnLock?.Invoke();
            return edit;
        }

        public void Write( CitationLibrary library )
        {
            Check( Locked );
            Saved = library;
            Writes ++;
        }
    }
}
