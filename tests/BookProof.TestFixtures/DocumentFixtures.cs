using Vipl.BookProof.BookModel;
using System.Text;
using System.Xml.Linq;
using Vipl.BookProof.Core;

namespace Vipl.BookProof.TestFixtures;

// #643. Shared document-only inputs deliberately have no project or workspace dependencies.
public abstract class DocumentFixtures
{
    protected const string NoteNamespace = "http://www.idpf.org/2007/ops";

    protected static string XhtmlSource( string body ) => "<html xmlns='http://www.w3.org/1999/xhtml'><head><title></title></head><body>" + body + "</body></html>";

    protected static string NoteSource( string body ) => XhtmlSource( body ).Replace( "<html ", "<html xmlns:epub='" + NoteNamespace + "' ", StringComparison.Ordinal );

    protected static Task<Book> Html( string body, string head = "", string name = "test.html" ) => Book.LoadBytesAsync( name, Encoding.UTF8.GetBytes( $"<html xmlns:epub='http://www.idpf.org/2007/ops'><head><title>Test</title>{head}</head><body>{body}</body></html>" ) );

    protected static XElement ListElement( XContainer xml, string id ) => xml.Descendants().Single( element => ( string? ) element.Attribute( "id" ) == id );
}
