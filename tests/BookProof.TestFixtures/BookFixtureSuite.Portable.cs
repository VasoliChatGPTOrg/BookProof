using System.IO.Compression;
using System.Text;

namespace Vipl.BookProof.TestFixtures;

// #667. These archive and refusal helpers also run in isolated suites without a project session.
public abstract partial class BookFixtureSuite
{
    /// <summary>
    /// The bytes of an EPUB that holds its mimetype, a container that names the package document at <paramref name="package"/>
    /// and then <paramref name="files"/> in their order.
    /// </summary>
    protected static async Task<byte[]> EpubBytes( string package, IEnumerable<KeyValuePair<string, byte[]>> files )
    {
        using var memory = new MemoryStream();
        await using ( var zip = new ZipArchive( memory, ZipArchiveMode.Create, true ) )
        {
            await AddEntry( zip, "mimetype", [ .. "application/epub+zip"u8 ] );
            await AddEntry( zip, "META-INF/container.xml", Encoding.UTF8.GetBytes( $"<container><rootfiles><rootfile full-path='{package}'/></rootfiles></container>" ) );
            foreach ( var ( path, content ) in files )
            {
                await AddEntry( zip, path, content );
            }
        }

        return memory.ToArray();
    }

    /// <summary>The bytes of an EPUB whose <paramref name="files"/> hold UTF-8 text, for a scenario that keeps the source bytes it opens (#444).</summary>
    protected static Task<byte[]> EpubBytes( string package, IEnumerable<KeyValuePair<string, string>> files ) =>
        EpubBytes( package, files.Select( file => KeyValuePair.Create( file.Key, Encoding.UTF8.GetBytes( file.Value ) ) ) );

    /// <summary>Adds an entry that holds <paramref name="content"/>, beside any entry of the same name that the archive holds.</summary>
    protected static async Task AddEntry( ZipArchive zip, string path, byte[] content )
    {
        await using var output = await zip.CreateEntry( path ).OpenAsync();
        await output.WriteAsync( content );
    }

    /// <summary>The message a model operation is refused with, or an empty text when it is accepted.</summary>
    protected static string Refusal( Action action )
    {
        try
        {
            action();
            return "";
        }
        catch ( InvalidDataException refused )
        {
            return refused.Message;
        }
    }

    /// <summary>Whether an evaluation stops because its cancellation was requested.</summary>
    protected static bool Cancelled( Action evaluation )
    {
        try
        {
            evaluation();
            return false;
        }
        catch ( OperationCanceledException )
        {
            return true;
        }
    }
}
