using System.Text;
using System.Xml;
using Vipl.BookProof.Core;

namespace Vipl.BookProof.TestFixtures;

/// <summary>Source builders and refusal checks shared by the domain suites of every module.</summary>
public abstract partial class BookFixtureSuite
{
    protected static Task<Book> Html( string body, string head = "", string name = "test.html" ) => Book.LoadBytesAsync( name, Encoding.UTF8.GetBytes( $"<html xmlns:epub='http://www.idpf.org/2007/ops'><head><title>Test</title>{head}</head><body>{body}</body></html>" ) );

    protected static string HtmlChapter( string body ) =>
        $"<html xmlns='http://www.w3.org/1999/xhtml' xmlns:epub='http://www.idpf.org/2007/ops'><head><title>t</title></head><body>\n{body}\n</body></html>";

    protected static ( int Start, int End ) RangeOf( string source, string from, string through )
    {
        var start = source.IndexOf( from, StringComparison.Ordinal );
        return ( start, source.IndexOf( through, start, StringComparison.Ordinal ) + through.Length );
    }

    protected static void SourceRejected( Action edit )
    {
        try
        {
            edit();
        }
        catch ( Exception error ) when ( error is InvalidDataException or XmlException )
        {
            return;
        }
        Check( false, "The invalid source operation should have been rejected" );
    }

    protected static void Canceled( Action operation )
    {
        try
        {
            operation();
        }
        catch ( OperationCanceledException )
        {
            return;
        }
        Check( false, "The operation should have stopped for its canceled token" );
    }
}
