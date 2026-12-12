using System.Text.Json;
using Vipl.BookProof.Core;

namespace Vipl.BookProof.References.Tests;

internal sealed partial class ReferenceSuite
{
    // #659 and #603: existing references.json files survive the move out of the shell and the host still owns atomic replacement.
    private static async Task LocalFileRoundTrip()
    {
        var directory = Directory.CreateTempSubdirectory( "bookproof-references-" ).FullName;
        try
        {
            var path = Path.Combine( directory, "references.json" );
            var edit = new SuppressionScope();
            var store = new ReferencePreferenceFile( directory,
                target =>
            {
                Check( target == path );
                return edit.Enter();
            },
                ( target, library, format ) =>
            {
                Check( edit.Suppressed && target == path );
                File.WriteAllBytes( target, JsonSerializer.SerializeToUtf8Bytes( library, format ) );
            } );
            LocalReferenceLibrary local = new( store );
            var empty = await local.ReadAsync( CancellationToken.None );
            Check( empty == new CitationLibrary() && !File.Exists( path ) );
            var records = ParseReferences( "works.json", CslImportFixture ).Preview( empty ).Apply( empty );
            Check( await local.TryReplaceAsync( empty, records, CancellationToken.None ) );
            Check( !edit.Suppressed && await local.ReadAsync( CancellationToken.None ) == records );
            var saved = await File.ReadAllBytesAsync( path );
            using var json = JsonDocument.Parse( saved );
            Check( json.RootElement.GetProperty( "SchemaVersion" ).GetInt32() == 1 );
            Check( json.RootElement.GetProperty( "Items" ).GetArrayLength() == records.Items.Length );
            Check( json.RootElement.GetProperty( "Occurrences" ).GetArrayLength() == 0 );
            Check( !await local.TryReplaceAsync( empty, empty, CancellationToken.None ) );
            var unchanged = await File.ReadAllBytesAsync( path );
            Check( !edit.Suppressed && unchanged.SequenceEqual( saved ) );
        }
        finally
        {
            Directory.Delete( directory, true );
        }
    }

    // #659: malformed data encountered after preview must leave the original bytes and release the edit lock.
    private static async Task RefuseDamagedLibrary()
    {
        var directory = Directory.CreateTempSubdirectory( "bookproof-corrupt-library-" ).FullName;
        try
        {
            var path = Path.Combine( directory, "references.json" );
            var edit = new SuppressionScope();
            ReferencePreferenceFile store = new( directory, _ => edit.Enter(), ( _, _, _ ) => throw new CheckFailedException( "A damaged library was overwritten" ) );
            LocalReferenceLibrary library = new( store );
            foreach ( var damaged in new[] { "null", "{}", "{", "" } )
            {
                await File.WriteAllTextAsync( path, damaged );
                try
                {
                    await library.TryReplaceAsync( new(), new(), CancellationToken.None );
                    throw new CheckFailedException( "A damaged library passed validation" );
                }
                catch ( InvalidDataException error )
                {
                    Check( error.Message == ReferenceUiText.LocalReferenceLibraryInvalid );
                }
                Check( !edit.Suppressed && await File.ReadAllTextAsync( path ) == damaged );
            }
        }
        finally
        {
            Directory.Delete( directory, true );
        }
    }
}
