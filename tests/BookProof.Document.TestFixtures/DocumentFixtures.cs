using System.Buffers.Binary;
using System.IO.Compression;

namespace Vipl.BookProof.TestFixtures;

// #643. Shared document-only inputs deliberately have no project or workspace dependencies.
public abstract class DocumentFixtures
{
    protected const string NoteNamespace = "http://www.idpf.org/2007/ops";

    protected static ( int Anchor, int Active ) InlineTextSelection( string source, string first, string last )
    {
        var start = source.IndexOf( first, StringComparison.Ordinal );
        var finish = source.IndexOf( last, start, StringComparison.Ordinal ) + last.Length;
        return ( start, finish );
    }

    protected static string XhtmlSource( string body ) => "<html xmlns='http://www.w3.org/1999/xhtml'><head><title></title></head><body>" + body + "</body></html>";

    /// <summary>The document of a body in which one bar marks a caret or two bars a selection, without the bars.</summary>
    protected static ( string Source, int Start, int End ) MarkedSource( string marked )
    {
        var parts = XhtmlSource( marked ).Split( '|' );
        var start = parts[ 0 ].Length;
        return ( string.Concat( parts ), start, parts.Length == 3 ? start + parts[ 1 ].Length : start );
    }

    protected static string NoteSource( string body ) => XhtmlSource( body ).Replace( "<html ", "<html xmlns:epub='" + NoteNamespace + "' ", StringComparison.Ordinal );

    protected static Task<Book> Html( string body, string head = "", string name = "test.html" ) => Book.LoadBytesAsync( name, Encoding.UTF8.GetBytes( $"<html xmlns:epub='http://www.idpf.org/2007/ops'><head><title>Test</title>{head}</head><body>{body}</body></html>" ) );

    protected static XElement ListElement( XContainer xml, string id ) => xml.Descendants().Single( element => ( string? ) element.Attribute( "id" ) == id );

    protected static string[] ElementIds( XContainer xml ) => [ .. xml.Descendants().Attributes( "id" ).Select( attribute => attribute.Value ) ];

    /// <summary>
    /// An archive of the entries in memory. Where a length is given, the directory of the archive declares it instead of the real one, as a damaged
    /// or malicious file does (#513).
    /// </summary>
    protected static async Task<byte[]> ArchiveAsync( params ( string Name, byte[] Content, uint? Declared )[] entries )
    {
        const int declaredLength = 24;
        using var stream = new MemoryStream();
        await using ( var zip = new ZipArchive( stream, ZipArchiveMode.Create, true ) )
        {
            foreach ( var ( name, content, _ ) in entries )
            {
                await using var entry = await zip.CreateEntry( name, CompressionLevel.Fastest ).OpenAsync();
                await entry.WriteAsync( content );
            }
        }

        var archive = stream.ToArray();
        var record = 0;
        foreach ( var ( _, _, declared ) in entries )
        {
            record += archive.AsSpan( record ).IndexOf( "PK\u0001\u0002"u8 );
            if ( declared is { } length )
            {
                BinaryPrimitives.WriteUInt32LittleEndian( archive.AsSpan( record + declaredLength ), length );
            }

            record ++;
        }

        return archive;
    }
}
