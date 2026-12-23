using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using Xunit;

namespace Vipl.BookProof.Preparation.Tests;

// Issue #421 ("no arbitrary execution of EPUB scripts or implicit upload"): a plan treats a script of the book as a part of the document that it
// neither reads as text nor changes, and the code that runs a plan has no means to open a connection.
public sealed partial class PreparationSuite
{
    [ Fact( DisplayName = "An automation plan keeps a script of the book as it is and has no means to open a connection" ) ]
    public void KeepsScriptsInertAndLocal()
    {
        const string script = "<script>document.title = 'Alpha'; fetch( 'https://example.org/?Alpha' );</script>";
        var preview = PreviewAutomation( new( [ LiteralStage( "Names", ( "Alpha", "Beta" ) ) ] ), [ new( "a.xhtml", HtmlChapter( "<p>Alpha</p>" + script ) ) ] );
        Assert.Equal( "<p>Beta</p>" + script, BodyOf( Assert.Single( preview.Files ).After ).Trim() );
        using var library = new PEReader( File.OpenRead( Path.Combine( AppContext.BaseDirectory, "BookProof.Preparation.dll" ) ) );
        var metadata = library.GetMetadataReader();
        var references = metadata.AssemblyReferences.Select( handle => metadata.GetString( metadata.GetAssemblyReference( handle ).Name ) ).ToArray();
        Assert.Contains( "BookProof.Projects", references );
        Assert.DoesNotContain( references, name => name is "System.Net.Http" or "System.Net.Requests" or "System.Net.Sockets" or "System.Net.WebClient" or "System.Net.WebSockets.Client" );
    }
}
