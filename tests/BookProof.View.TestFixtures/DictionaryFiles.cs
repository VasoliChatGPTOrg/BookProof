using System.Buffers.Binary;
using System.Text;

namespace Vipl.BookProof.View.TestFixtures;

/// <summary>Real StarDict files for the views that look words up (#440). LexiconChecks covers the other shapes that the format allows.</summary>
public static class DictionaryFiles
{
    private const string InfoExtension = ".ifo";

    /// <summary>Writes a plain-text StarDict dictionary with the headwords in the given order; returns its information file.</summary>
    public static string Write( string folder, string name, params ( string Headword, string Article )[] entries )
    {
        var stem = Path.Combine( folder, name );
        List<byte> index = [], articles = [];
        var number = new byte[ sizeof( uint ) ];

        foreach ( var ( headword, article ) in entries )
        {
            var text = Encoding.UTF8.GetBytes( article );
            index.AddRange( [ .. Encoding.UTF8.GetBytes( headword ), 0 ] );
            Number( articles.Count );
            Number( text.Length );
            articles.AddRange( text );
        }

        File.WriteAllBytes( stem + ".idx", [ .. index ] );
        File.WriteAllBytes( stem + ".dict", [ .. articles ] );
        File.WriteAllText( stem + InfoExtension,
            $"StarDict's dict ifo file\nversion=2.4.2\nbookname={name}\nwordcount={entries.Length}\nidxfilesize={index.Count}\nauthor=Test Lexicographer\nsametypesequence=m\n" );
        return stem + InfoExtension;

        void Number( int value )
        {
            BinaryPrimitives.WriteUInt32BigEndian( number, ( uint ) value );
            index.AddRange( number );
        }
    }
}
