using System.Buffers.Binary;
using System.Text;

namespace Vipl.BookProof.TestFixtures;

public abstract partial class BookFixtureSuite
{
    /// <summary>A PNG signature, a header and the given chunks with unchecked checksums, then the end chunk.</summary>
    protected static byte[] Png( params ( string Type, byte[] Data )[] chunks )
    {
        var output = new List<byte>( [ 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A ] );
        foreach ( var ( type, data ) in chunks.Prepend( ( "IHDR", new byte[ 13 ] ) ).Append( ( "IEND", [] ) ) )
        {
            var length = new byte[ 4 ];
            BinaryPrimitives.WriteInt32BigEndian( length, data.Length );
            output.AddRange( [ .. length, .. Encoding.ASCII.GetBytes( type ), .. data, 0, 0, 0, 0 ] );
        }

        return [ .. output ];
    }
}
