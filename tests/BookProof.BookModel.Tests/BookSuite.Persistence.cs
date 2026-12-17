using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using Xunit;

namespace Vipl.BookProof.BookModel.Tests;

public sealed partial class BookSuite
{
    [ Fact( DisplayName = "Source encoding metadata agrees with decoding declarations and byte-order marks" ) ]
    public void SourceEncoding()
    {
        Encoding.RegisterProvider( CodePagesEncodingProvider.Instance );
        var legacy = Encoding.GetEncoding( 1250 ).GetBytes( "<html><head><meta charset='windows-1250'/></head><body>Encoding fixture</body></html>" );
        Assert.True( Book.SourceEncodingName( legacy ) == "windows-1250" && Book.Decode( legacy ).Contains( "Encoding fixture" ) );
        var utf16 = Encoding.Unicode.GetPreamble().Concat( Encoding.Unicode.GetBytes( "<html><body>UTF16 fixture</body></html>" ) ).ToArray();
        Assert.True( Book.SourceEncodingName( utf16 ) == "utf-16" && Book.Decode( utf16 ).Contains( "UTF16 fixture" ) );
        var utf8 = Encoding.UTF8.GetPreamble().Concat( "<html><body>UTF8 fixture</body></html>"u8.ToArray() ).ToArray();
        Assert.True( Book.SourceEncodingName( utf8 ) == "utf-8" && Book.Decode( utf8 ).Contains( "UTF8 fixture" ) );
    }
}
