using Vipl.BookProof.Core;
using CultureInfo = System.Globalization.CultureInfo;

namespace Vipl.BookProof.TestFixtures;

/// <summary>Provides shared book fixtures for domain and inter-module tests.</summary>
public abstract partial class BookFixtureSuite : PortableBookFixtures
{
    /// <summary>Distinguishes a failed assertion from an exception raised by the operation under test (#512).</summary>
    protected sealed class CheckFailedException( string message ) : Exception( message );

    protected static void Check( bool condition, string message = "Assertion failed" )
    {
        if ( !condition )
        {
            throw new CheckFailedException( message );
        }
    }

    protected static Dictionary<string, byte[]> ResourceBytes( Book book ) => book.Resources.ToDictionary( entry => entry.Key, entry => entry.Value.ToArray() );

    protected static bool SameResources( Book book, Dictionary<string, byte[]> bytes ) =>
        book.Resources.Count == bytes.Count && book.Resources.All( entry => bytes.TryGetValue( entry.Key, out var saved ) && entry.Value.AsSpan().SequenceEqual( saved ) );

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
