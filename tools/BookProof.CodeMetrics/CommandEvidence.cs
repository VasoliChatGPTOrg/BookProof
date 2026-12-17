using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;

namespace Vipl.BookProof.CodeMetrics;

internal sealed class CommandEvidence
{
    private readonly Dictionary<string, SortedSet<string>> _tests = new( StringComparer.Ordinal );
    private readonly Dictionary<string, SortedSet<string>> _documents = new( StringComparer.Ordinal );

    internal IEnumerable<string> Tests( string id ) => _tests.TryGetValue( id, out var files ) ? files : [];

    internal IEnumerable<string> Documents( string id ) => _documents.TryGetValue( id, out var files ) ? files : [];

    internal CommandEvidence( string root )
    {
        var tests = Path.Combine( root, "tests" );
        foreach ( var file in Directory.EnumerateFiles( tests, "*.cs", SearchOption.AllDirectories ) )
        {
            var path = Path.GetRelativePath( tests, file );
            if ( path.Split( Path.DirectorySeparatorChar ).Any( part => part is "bin" or "obj" ) )
                continue;
            foreach ( var id in TestIds( File.ReadAllText( file ) ) )
            {
                Record( _tests, id, Path.GetFileName( file ) );
            }
        }
        foreach ( var folder in Directory.EnumerateDirectories( Path.Combine( root, "docs/design" ) ) )
        {
            var path = Path.Combine( folder, "command-coverage.md" );
            if ( !File.Exists( path ) )
                continue;
            foreach ( var line in File.ReadLines( path ) )
            {
                var parts = line.Split( '`' );
                for ( var index = 1; index + 1 < parts.Length; index += 2 )
                {
                    Record( _documents, parts[ index ], Path.GetFileName( folder ) );
                }
            }
        }
    }

    private static void Record( Dictionary<string, SortedSet<string>> index, string id, string file )
    {
        if ( !index.TryGetValue( id, out var files ) )
        {
            files = new( StringComparer.Ordinal );
            index.Add( id, files );
        }
        files.Add( file );
    }

    // #471, #604. Only the ID column of a portable command pattern names a command. An icon can equal another ID.
    internal static IEnumerable<string> TestIds( string source )
    {
        var root = EditionSyntax.Parse( SourceText.From( source ) );
        foreach ( var literal in root.DescendantNodes().OfType<LiteralExpressionSyntax>() )
        {
            if ( literal.Token.Value is not string id || id.Length == 0 || id.Any( c => !char.IsAsciiLetterLower( c ) && !char.IsAsciiDigit( c ) && c != '-' ) )
                continue;
            if ( literal.Parent?.Parent is SubpatternSyntax column && column.Parent is PositionalPatternClauseSyntax tuple
                && tuple.Parent?.Parent is ListPatternSyntax && tuple.Subpatterns.IndexOf( column ) != 0 )
                continue;
            yield return id;
        }
    }
}
