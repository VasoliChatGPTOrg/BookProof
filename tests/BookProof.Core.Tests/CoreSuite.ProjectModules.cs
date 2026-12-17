using System.Text.Json;
using System.Text.Json.Nodes;
using Xunit;

namespace Vipl.BookProof.Tests;

public sealed partial class CoreSuite
{
    // #650: a Reading edition without the optional module saves a Full project without interpreting its payload.
    [ Fact( DisplayName = "Project module sections and attachments survive Full to Reading to Full and explicit migration" ) ]
    public async Task ModuleState()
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
            Assert.True( full.TryReadModule( "sample", 1, out var absent ) && absent is null );
            Assert.True( full.TryWriteModule( "sample", 0, original, attachments ) );
            await full.SaveAsync( path, cancellationToken: TestContext.Current.CancellationToken );
            var reading = await ReviewProject.LoadAsync( path, cancellationToken: TestContext.Current.CancellationToken );
            reading.Workspace.ShowFormattingMarks = true;
            await reading.SaveAsync( path, cancellationToken: TestContext.Current.CancellationToken );
            var reopened = await ReviewProject.LoadAsync( path, cancellationToken: TestContext.Current.CancellationToken );
            Assert.True( reopened.Workspace.ShowFormattingMarks );
            Assert.True( reopened.TryReadModule( "sample", 2, out var restored ) );
            Assert.True( restored is { Version: 1 } && JsonElement.DeepEquals( restored.Data, original.Data ) );
            Assert.True( reopened.ReadModuleAttachment( "sample", "source.bin" ).SequenceEqual( bytes ) );
            var migrated = new ProjectModuleSection( 2, JsonElement.Parse( """{"edition":2}""" ) );
            Assert.False( reopened.TryWriteModule( "sample", 0, migrated ) );
            Assert.True( reopened.TryWriteModule( "sample", 1, migrated ) );
            await reopened.SaveAsync( path, cancellationToken: TestContext.Current.CancellationToken );
            var older = await ReviewProject.LoadAsync( path, cancellationToken: TestContext.Current.CancellationToken );
            Assert.False( older.TryReadModule( "sample", 1, out _ ) );
            Assert.False( older.TryWriteModule( "sample", 2, original ) );
            Assert.True( older.TryReadModule( "sample", 2, out var current ) );
            Assert.True( current is { Version: 2 } && JsonElement.DeepEquals( current.Data, migrated.Data ) );
            Assert.True( older.ReadModuleAttachment( "sample", "source.bin" ).SequenceEqual( bytes ) );
        }
        finally
        {
            folder.Delete( true );
        }
    }

    // #650: an unknown envelope, even with a familiar version, may impose new restrictions.
    [ Fact( DisplayName = "Unsupported module data remains read-only and attachments cannot escape their owner" ) ]
    public async Task UnsupportedModule()
    {
        var folder = Directory.CreateTempSubdirectory( "bookproof-future" );
        try
        {
            var path = Path.Combine( folder.FullName, "future.bookproof" );
            await new ReviewProject().SaveAsync( path, cancellationToken: TestContext.Current.CancellationToken );
            const string future = """{"Version":1,"Data":false,"Future":true}""";
            await RewriteProjectJson( path, node => node[ "module.sample" ] = JsonNode.Parse( future ) );
            var project = await ReviewProject.LoadAsync( path, cancellationToken: TestContext.Current.CancellationToken );
            var update = new ProjectModuleSection( 1, JsonElement.Parse( "true" ) );
            Assert.False( project.TryReadModule( "sample", 1, out _ ) );
            Assert.False( project.TryWriteModule( "sample", 1, update ) );
            Assert.False( project.TryWriteModule( "Sample", 0, update ) );
            Assert.False( project.TryWriteModule( "../sample", 0, update ) );
            var invalid = ImmutableDictionary<string, ImmutableArray<byte>>.Empty.Add( "../project.json", [ 1 ] );
            Assert.False( project.TryWriteModule( "other", 0, update, invalid ) );
            Assert.True( project.TryReadModule( "other", 1, out var absent ) && absent is null );
            await project.SaveAsync( path, cancellationToken: TestContext.Current.CancellationToken );
            await using var archive = await ZipFile.OpenReadAsync( path, cancellationToken: TestContext.Current.CancellationToken );
            await using var input = await archive.GetEntry( "project.json" )!.OpenAsync( cancellationToken: TestContext.Current.CancellationToken );
            using var saved = await JsonDocument.ParseAsync( input, cancellationToken: TestContext.Current.CancellationToken );
            Assert.True( JsonElement.DeepEquals( saved.RootElement.GetProperty( "module.sample" ), JsonElement.Parse( future ) ) );
        }
        finally
        {
            folder.Delete( true );
        }
    }
}
