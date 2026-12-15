using System.IO.Compression;
using System.Text;
using Vipl.BookProof.Core;
using CultureInfo = System.Globalization.CultureInfo;

namespace Vipl.BookProof.TestFixtures;

/// <summary>Runs independent domain and print scenarios with the same fixtures and reports every failure.</summary>
public abstract partial class BookFixtureSuite
{
    private int _passed, _failed;

    /// <summary>Distinguishes a failed assertion from an exception raised by the operation under test (#512).</summary>
    protected sealed class CheckFailedException( string message ) : Exception( message );

    protected async Task Test( string name, Func<Task> body )
    {
        try
        {
            await body();
            Console.WriteLine( "PASS " + name );
            _passed ++;
        }
        catch ( Exception e )
        {
            Console.WriteLine( "FAIL " + name + ": " + e );
            _failed ++;
        }
    }

    protected static void Check( bool condition, string message = "Assertion failed" )
    {
        if ( !condition )
        {
            throw new CheckFailedException( message );
        }
    }

    protected int Complete()
    {
        Console.WriteLine( $"\n{_passed} passed; {_failed} failed." );
        return _failed == 0 ? 0 : 1;
    }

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

    protected static Dictionary<string, byte[]> ResourceBytes( Book book ) => book.Resources.ToDictionary( entry => entry.Key, entry => entry.Value.ToArray() );

    protected static bool SameResources( Book book, Dictionary<string, byte[]> bytes ) =>
        book.Resources.Count == bytes.Count && book.Resources.All( entry => bytes.TryGetValue( entry.Key, out var saved ) && entry.Value.AsSpan().SequenceEqual( saved ) );

    protected static Comparison Compare( Book a, Book b, TextScope scope = TextScope.MainText ) => ComparisonEngine.Compare( a, b, new CompareOptions( Scope: scope ) );

    /// <summary>Whether <paramref name="action"/> throws <typeparamref name="TException"/> or an exception derived from it.</summary>
    protected static bool Throws<TException>( Action action ) where TException : Exception
    {
        try
        {
            action();
            return false;
        }
        catch ( TException )
        {
            return true;
        }
    }
}
