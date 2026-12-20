using System.Text.Json;
using Xunit;

namespace Vipl.BookProof.References.Tests;

public sealed partial class ReferenceSuite
{
    // #659 and #603: existing references.json files survive the move out of the shell and the host still owns atomic replacement.
    [ Fact( DisplayName = "The local reference file preserves its schema, Unicode records and update lock" ) ]
    public async Task LocalFileRoundTrip()
    {
        var directory = Directory.CreateTempSubdirectory( "bookproof-references-" ).FullName;
        try
        {
            var path = Path.Combine( directory, "references.json" );
            var edit = new SuppressionScope();
            List<string> suppressedPaths = [];
            var store = new ReferencePreferenceFile( directory,
                target =>
            {
                suppressedPaths.Add( target );
                return edit.Enter();
            },
                ( target, library, format ) =>
            {
                Assert.True( edit.Suppressed && target == path );
                File.WriteAllBytes( target, JsonSerializer.SerializeToUtf8Bytes( library, format ) );
            } );
            LocalReferenceLibrary local = new( store );
            var empty = await local.ReadAsync( CancellationToken.None );
            Assert.True( empty == new CitationLibrary() && !File.Exists( path ) );
            var records = ParseReferences( "works.json", CslImportFixture ).Preview( empty, ct: TestContext.Current.CancellationToken ).Apply( empty );
            Assert.True( await local.TryReplaceAsync( empty, records, CancellationToken.None ) );
            Assert.Equal( path, Assert.Single( suppressedPaths ) );
            Assert.True( !edit.Suppressed && await local.ReadAsync( CancellationToken.None ) == records );
            var saved = await File.ReadAllBytesAsync( path, cancellationToken: TestContext.Current.CancellationToken );
            using var json = JsonDocument.Parse( saved );
            Assert.Equal( 1, json.RootElement.GetProperty( "SchemaVersion" ).GetInt32() );
            Assert.True( json.RootElement.GetProperty( "Items" ).GetArrayLength() == records.Items.Length );
            Assert.Equal( 0, json.RootElement.GetProperty( "Occurrences" ).GetArrayLength() );
            Assert.False( await local.TryReplaceAsync( empty, empty, CancellationToken.None ) );
            var unchanged = await File.ReadAllBytesAsync( path, cancellationToken: TestContext.Current.CancellationToken );
            Assert.True( !edit.Suppressed && unchanged.SequenceEqual( saved ) );
        }
        finally
        {
            Directory.Delete( directory, true );
        }
    }

    // #659: malformed data encountered after preview must leave the original bytes and release the edit lock.
    [ Fact( DisplayName = "A corrupt local library cannot be mistaken for a missing or empty one" ) ]
    public async Task RefuseDamagedLibrary()
    {
        var directory = Directory.CreateTempSubdirectory( "bookproof-corrupt-library-" ).FullName;
        try
        {
            var path = Path.Combine( directory, "references.json" );
            var edit = new SuppressionScope();
            ReferencePreferenceFile store = new( directory, _ => edit.Enter(), ( _, _, _ ) => throw new CheckFailedException( "A damaged library was overwritten" ) );
            LocalReferenceLibrary library = new( store );
            foreach ( var damaged in new[] { "null", "{}", "{", "" }

            )
            {
                await File.WriteAllTextAsync( path, damaged, cancellationToken: TestContext.Current.CancellationToken );
                try
                {
                    await library.TryReplaceAsync( new(), new(), CancellationToken.None );
                    throw new CheckFailedException( "A damaged library passed validation" );
                }
                catch ( InvalidDataException error )
                {
                    Assert.True( error.Message == ReferenceUiText.LocalReferenceLibraryInvalid );
                }

                Assert.True( !edit.Suppressed
                    && await File.ReadAllTextAsync( path, cancellationToken: TestContext.Current.CancellationToken ) == damaged );
            }
        }
        finally
        {
            Directory.Delete( directory, true );
        }
    }
}
