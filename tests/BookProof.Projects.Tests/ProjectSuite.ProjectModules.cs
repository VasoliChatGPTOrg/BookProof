using System.Text.Json;
using System.Text.Json.Nodes;
using Xunit;

namespace Vipl.BookProof.Projects.Tests;

public sealed partial class ProjectSuite
{
    // #650, #659. Exercise history and round trips without installing a feature assembly in Core tests.
    [ Fact ]
    public async Task ManifestSectionFollowsHistoryAndSurvivesAnAbsentOwner()
    {
        var session = new EditingSession( new()
        {
            After = await Html( "<p>Book</p>" )
        } );
        var project = session.Project;
        var initial = project.Section<SampleSection>();
        var edited = new SampleSection( 7 );
        session.ChangeSection( initial, edited, "Stale section" );
        await session.UndoAsync( TestContext.Current.CancellationToken );
        Assert.Same( initial, project.Section<SampleSection>() );
        await session.RedoAsync( TestContext.Current.CancellationToken );
        Assert.Same( edited, project.Section<SampleSection>() );
        await WithTemporaryProjectAsync( async path =>
        {
            var reduced = await ReopenAtAsync( project, path );
            var full = await ReopenAtAsync( reduced, path );
            Assert.Equal( edited, full.Section<SampleSection>() );
        } );
    }

    private sealed record SampleSection( byte Value ) : IProjectSection<SampleSection>
    {
        public static string Entry => "Sample";

        public static bool Manifest => true;

        public long HistoryBytes => 1;

        public static SampleSection Read( ImmutableArray<byte> content ) =>
            new( content.IsDefault ? ( byte ) 0 : JsonElement.Parse( content.AsSpan() ).GetByte() );

        public byte[] Write() => Encoding.UTF8.GetBytes( Value.ToString( System.Globalization.CultureInfo.InvariantCulture ) );

        public void Validate() => ArgumentOutOfRangeException.ThrowIfGreaterThan( Value, ( byte ) 9 );

        public IProjectSection Unplaced( BookSide side ) => this;

        public IProjectSection? Relocate( Func<CitationAnchor, CitationAnchor?> move ) => null;
    }

    // #650, #659. A project opened without the coordinates module must preserve even a future format.
    [ Fact ]
    public async Task UnknownSectionSurvivesSaveWithoutItsOwner()
    {
        var folder = Directory.CreateTempSubdirectory( "bookproof-section" );
        try
        {
            var path = Path.Combine( folder.FullName, "project.bookproof" );
            var project = new ReviewProject
            {
                After = await Html( "<p>Book</p>" )
            };
            var token = TestContext.Current.CancellationToken;
            await project.SaveAsync( path, cancellationToken: token );
            byte[] original = [ 0, 255, 13, 10 ];
            const string entry = "references.json";
            await RewriteProjectJson( path, _ =>
            {
            }, changeEntries: zip => AddEntry( zip, entry, original ) );
            var reopened = await ReviewProject.LoadAsync( path, cancellationToken: token );
            await reopened.SaveAsync( path, cancellationToken: token );
            await using var archive = await ZipFile.OpenAsync( path, ZipArchiveMode.Read, cancellationToken: token );
            Assert.Equal( original, await ReadEntryAsync( archive, entry ) );
        }
        finally
        {
            folder.Delete( true );
        }
    }

    // #650: an older edition cannot infer ownership or format from an attachment name alone.
    [ Fact ]
    public async Task UnversionedAttachmentsSurviveModuleInstallation()
    {
        var folder = Directory.CreateTempSubdirectory( "bookproof-attachments" );
        try
        {
            var path = Path.Combine( folder.FullName, "project.bookproof" );
            var project = new ReviewProject
            {
                After = await Html( "<p>Book</p>" )
            };
            var section = new ProjectModuleSection( 1, JsonElement.Parse( "true" ) );
            ImmutableArray<byte> original = [ 1, 7, 9 ];
            var files = ImmutableDictionary<string, ImmutableArray<byte>>.Empty.Add( "index.bin", original );
            Assert.True( project.TryWriteModule( "notes", 0, section, files ) );
            await project.SaveAsync( path, cancellationToken: TestContext.Current.CancellationToken );
            await RewriteProjectJson( path, node => node.Remove( "module.notes" ) );
            var reader = await ReviewProject.LoadAsync( path, cancellationToken: TestContext.Current.CancellationToken );
            var replacement = files.SetItem( "index.bin", [ 2 ] );
            Assert.False( reader.TryWriteModule( "notes", 0, section, replacement ) );
            Assert.False( reader.TryReadModule( "notes", 1, out _ ) );
            Assert.False( reader.TryWriteModule( "Notes", 0, section ) );
            Assert.True( reader.TryWriteModule( "note", 0, section, replacement ) );
            var restored = await ReopenAtAsync( reader, path );
            Assert.True( restored.ReadModuleAttachment( "notes", "index.bin" ).SequenceEqual( original ) );
            Assert.False( restored.TryReadModule( "notes", 1, out _ ) );
        }
        finally
        {
            folder.Delete( true );
        }
    }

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
            var reading = await ReopenAtAsync( full, path );
            reading.Workspace.ShowFormattingMarks = true;
            var reopened = await ReopenAtAsync( reading, path );
            Assert.True( reopened.Workspace.ShowFormattingMarks );
            Assert.True( reopened.TryReadModule( "sample", 2, out var restored ) );
            Assert.True( restored is { Version: 1 } && JsonElement.DeepEquals( restored.Data, original.Data ) );
            Assert.True( reopened.ReadModuleAttachment( "sample", "source.bin" ).SequenceEqual( bytes ) );
            var migrated = new ProjectModuleSection( 2, JsonElement.Parse( """{"edition":2}""" ) );
            Assert.False( reopened.TryWriteModule( "sample", 0, migrated ) );
            Assert.True( reopened.TryWriteModule( "sample", 1, migrated ) );
            var older = await ReopenAtAsync( reopened, path );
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
