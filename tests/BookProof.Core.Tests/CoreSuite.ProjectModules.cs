using System.Text.Json;
using System.Text.Json.Nodes;

namespace Vipl.BookProof.Tests;

internal sealed partial class CoreSuite
{
    private async Task ProjectModules()
    {
        // #650: a Reading edition without the optional module saves a Full project without interpreting its payload.
        await Test( "Project module sections and attachments survive Full to Reading to Full and explicit migration",
            async () =>
            {
                var folder = Directory.CreateTempSubdirectory( "bookproof-module" );
                try
                {
                    var path = Path.Combine( folder.FullName, "project.bookproof" );
                    var full = new ReviewProject
                    {
                        After = await Html( "<p>Book</p>" )
                    };
                    var original = new ProjectModuleSection( 1, JsonElement.Parse( """{"labels":["čćж",3]}""" ) );
                    ImmutableArray<byte> bytes = [ 0, 255, 17 ];
                    var attachments = ImmutableDictionary<string, ImmutableArray<byte>>.Empty.Add( "source.bin", bytes );
                    Check( full.TryReadModule( "sample", 1, out var absent ) && absent is null );
                    Check( full.TryWriteModule( "sample", 0, original, attachments ) );
                    await full.SaveAsync( path );

                    var reading = await ReviewProject.LoadAsync( path );
                    reading.Workspace.ShowFormattingMarks = true;
                    await reading.SaveAsync( path );

                    var reopened = await ReviewProject.LoadAsync( path );
                    Check( reopened.Workspace.ShowFormattingMarks );
                    Check( reopened.TryReadModule( "sample", 2, out var restored ) );
                    Check( restored is { Version: 1 } && JsonElement.DeepEquals( restored.Data, original.Data ) );
                    Check( reopened.ReadModuleAttachment( "sample", "source.bin" ).SequenceEqual( bytes ) );
                    var migrated = new ProjectModuleSection( 2, JsonElement.Parse( """{"edition":2}""" ) );
                    Check( !reopened.TryWriteModule( "sample", 0, migrated ) );
                    Check( reopened.TryWriteModule( "sample", 1, migrated ) );
                    await reopened.SaveAsync( path );

                    var older = await ReviewProject.LoadAsync( path );
                    Check( !older.TryReadModule( "sample", 1, out _ ) );
                    Check( !older.TryWriteModule( "sample", 2, original ) );
                    Check( older.TryReadModule( "sample", 2, out var current ) );
                    Check( current is { Version: 2 } && JsonElement.DeepEquals( current.Data, migrated.Data ) );
                    Check( older.ReadModuleAttachment( "sample", "source.bin" ).SequenceEqual( bytes ) );
                }
                finally
                {
                    folder.Delete( true );
                }
            } );

        // #650: an unknown envelope, even with a familiar version, may impose new restrictions.
        await Test( "Unsupported module data remains read-only and attachments cannot escape their owner",
            async () =>
            {
                var folder = Directory.CreateTempSubdirectory( "bookproof-future" );
                try
                {
                    var path = Path.Combine( folder.FullName, "future.bookproof" );
                    await new ReviewProject().SaveAsync( path );
                    const string future = """{"Version":1,"Data":false,"Future":true}""";
                    await RewriteProjectJson( path, node => node[ "module.sample" ] = JsonNode.Parse( future ) );
                    var project = await ReviewProject.LoadAsync( path );
                    var update = new ProjectModuleSection( 1, JsonElement.Parse( "true" ) );
                    Check( !project.TryReadModule( "sample", 1, out _ ) );
                    Check( !project.TryWriteModule( "sample", 1, update ) );
                    Check( !project.TryWriteModule( "Sample", 0, update ) );
                    Check( !project.TryWriteModule( "../sample", 0, update ) );
                    var invalid = ImmutableDictionary<string, ImmutableArray<byte>>.Empty.Add( "../project.json", [ 1 ] );
                    Check( !project.TryWriteModule( "other", 0, update, invalid ) );
                    Check( project.TryReadModule( "other", 1, out var absent ) && absent is null );
                    await project.SaveAsync( path );
                    await using var archive = await ZipFile.OpenReadAsync( path );
                    await using var input = await archive.GetEntry( "project.json" )!.OpenAsync();
                    using var saved = await JsonDocument.ParseAsync( input );
                    Check( JsonElement.DeepEquals( saved.RootElement.GetProperty( "module.sample" ), JsonElement.Parse( future ) ) );
                }
                finally
                {
                    folder.Delete( true );
                }
            } );
    }
}
