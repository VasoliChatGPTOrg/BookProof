using System.Diagnostics;
using System.Globalization;
using System.Text;

namespace Vipl.BookProof.CodeMetrics;

internal sealed class TextTotals
{
    public int Files { get; private set; }
    public long Bytes { get; private set; }
    public long NonblankLines { get; private set; }
    public long NonwhitespaceCharacters { get; private set; }

    public void Add( string text, int bytes )
    {
        Files ++;
        Bytes += bytes;
        foreach ( var line in text.AsSpan().EnumerateLines() )
        {
            if ( !line.IsWhiteSpace() )
            {
                NonblankLines ++;
            }
        }
        foreach ( var rune in text.EnumerateRunes() )
        {
            if ( !Rune.IsWhiteSpace( rune ) )
            {
                NonwhitespaceCharacters ++;
            }
        }
    }
}

internal static class SourceFiles
{
    private static bool Include( string path, bool report )
    {
        var parts = path.Split( '/' );
        if ( parts.Any( part => part is "Assets" or "bin" or "obj" or "__pycache__" ) )
            return false;
        var extension = Path.GetExtension( path );
        return parts[ 0 ] switch
        {
            "src" => extension is ".cs" or ".axaml" or ".resx" or ".json",
            "docs" => report && extension == ".md",
            "tests" => extension == ".cs" || report && extension is ".py" or ".ps1",
            _ => false
        };
    }

    public static IEnumerable<( string Path, byte[] Data )> Read( string root, string? revision, bool report )
    {
        if ( revision is null )
        {
            foreach ( var folder in new[] { "src", "tests", "docs" } )
            {
                var directory = Path.Combine( root, folder );
                if ( !Directory.Exists( directory ) )
                    continue;
                foreach ( var file in Directory.EnumerateFiles( directory, "*", SearchOption.AllDirectories ) )
                {
                    var path = Path.GetRelativePath( root, file ).Replace( '\\', '/' );
                    if ( Include( path, report ) )
                    {
                        yield return ( path, File.ReadAllBytes( file ) );
                    }
                }
            }
            yield break;
        }

        // Read the exact blobs, including unusual paths. One Git process serves all requested objects.
        using var tree = Git( root, "ls-tree", "-rz", "--end-of-options", revision, "--", "src", "tests", "docs" );
        var entries = tree.StandardOutput.ReadToEnd().Split( '\0', StringSplitOptions.RemoveEmptyEntries );
        tree.WaitForExit();
        if ( tree.ExitCode != 0 )
        {
            throw new InvalidOperationException( "Cannot list the baseline tree." );
        }
        using var reader = Git( root, "cat-file", "--batch" );
        reader.StandardInput.NewLine = "\n";
        using var output = new BufferedStream( reader.StandardOutput.BaseStream );
        foreach ( var entry in entries )
        {
            var fields = entry.Split( '\t', 2 );
            if ( !Include( fields[ 1 ], report ) )
                continue;
            var hash = fields[ 0 ].Split( ' ' )[ 2 ];
            reader.StandardInput.WriteLine( hash );
            reader.StandardInput.Flush();
            yield return ( fields[ 1 ], ReadBlob( output, hash ) );
        }
        reader.StandardInput.Close();
        reader.WaitForExit();
        if ( reader.ExitCode != 0 )
        {
            throw new InvalidOperationException( "Cannot read baseline files." );
        }
    }

    private static byte[] ReadBlob( Stream output, string hash )
    {
        var header = new StringBuilder();
        while ( output.ReadByte() is var value && value != '\n' )
        {
            if ( value < 0 )
            {
                throw new EndOfStreamException();
            }
            header.Append( ( char ) value );
        }
        if ( header.ToString().Split( ' ' ) is not [ var id, "blob", var size ] || id != hash )
        {
            throw new InvalidDataException( "Unexpected Git object." );
        }
        var data = new byte[ int.Parse( size, CultureInfo.InvariantCulture ) ];
        output.ReadExactly( data );
        if ( output.ReadByte() != '\n' )
        {
            throw new InvalidDataException( "Incomplete Git blob." );
        }
        return data;
    }

    private static Process Git( string root, params string[] arguments )
    {
        var start = new ProcessStartInfo( "git" )
        {
            WorkingDirectory = root,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            StandardOutputEncoding = Encoding.UTF8,
            UseShellExecute = false
        };
        foreach ( var argument in arguments )
        {
            start.ArgumentList.Add( argument );
        }
        return Process.Start( start ) ?? throw new InvalidOperationException( "Could not start Git." );
    }
}
