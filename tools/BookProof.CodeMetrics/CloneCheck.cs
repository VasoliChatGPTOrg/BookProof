using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;

namespace Vipl.BookProof.CodeMetrics;

internal sealed record CloneEntry( string Path, int Tokens, string Code );

[ JsonSerializable( typeof( CloneEntry[] ) ) ]
internal sealed partial class CloneJson : JsonSerializerContext;

internal static class CloneCheck
{
    private const int Width = 40;
    private const int MinimumDistinct = 12;
    private static readonly CloneJson Json = new( new JsonSerializerOptions
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    } );

    internal static int Run( string[] args )
    {
        var index = Array.IndexOf( args, "--root" );
        var root = Path.GetFullPath( index < 0 ? "." : args[ index + 1 ] );
        var details = args.Contains( "--details" );
        var write = args.Contains( "--write" );
        var source = Check( root, "src", "clone-allowlist.json", details, write, args.Contains( "--accept-new" ) );
        var tests = Check( root, "tests", "test-clone-allowlist.json", details, write, false );
        return source && tests ? 0 : 1;
    }

    private static bool Check( string root, string scope, string name, bool details, bool write, bool accept )
    {
        var path = Path.Combine( root, "scripts", name );
        var remaining = File.Exists( path ) ? JsonSerializer.Deserialize( File.ReadAllBytes( path ), Json.CloneEntryArray )!.ToList() : [];
        var regions = Find( root, scope ).ToArray();
        var unmatched = Enumerable.Range( 0, regions.Length ).Where( i => !remaining.Remove( regions[ i ].Entry ) ).ToArray();
        var stale = remaining.Count;
        var added = new HashSet<int>();
        foreach ( var i in unmatched )
        {
            var ( entry, first, last ) = regions[ i ];
            var prior = remaining.FindIndex( old => old.Path == entry.Path && old.Tokens > entry.Tokens &&
                $" {old.Code} ".Contains( $" {entry.Code} ", StringComparison.Ordinal ) );
            if ( prior >= 0 )
            {
                remaining.RemoveAt( prior );
                continue;
            }
            added.Add( i );
            var message = $"New duplicated block: {entry.Path}:{first}-{last} ({entry.Tokens} tokens).";
            Console.WriteLine( message );
            if ( details )
            {
                Console.WriteLine( entry.Code );
            }
            if ( Environment.GetEnvironmentVariable( "GITHUB_ACTIONS" ) == "true" )
            {
                Console.WriteLine( $"::error file={entry.Path},line={first},endLine={last}::{message}" );
            }
        }
        Console.WriteLine( $"{scope}: {regions.Length} duplicated blocks, {regions.Sum( item => item.Entry.Tokens )} tokens in all." );
        if ( Environment.GetEnvironmentVariable( "GITHUB_STEP_SUMMARY" ) is { Length: > 0 } summary )
        {
            File.AppendAllText( summary, $"- **{scope}** — {regions.Length} duplicated blocks, {added.Count} new, {stale} removed or reduced.\n" );
        }
        if ( stale > 0 )
        {
            Console.WriteLine( $"{stale} listed clones were removed or shrank. Run CodeMetrics clones --write." );
        }
        if ( write )
        {
            var kept = regions.Where( ( _, i ) => accept || !added.Contains( i ) ).Select( region => region.Entry ).ToArray();
            Directory.CreateDirectory( Path.GetDirectoryName( path )! );
            File.WriteAllText( path, JsonSerializer.Serialize( kept, Json.CloneEntryArray ) + "\n" );
            return accept || added.Count == 0;
        }
        return unmatched.Length == 0 && stale == 0;
    }

    private sealed record Source( string Path, int[] Tokens, int[] Lines );

    private readonly record struct Window( Source Source, int Start )
    {
        private ReadOnlySpan<int> Values => Source.Tokens.AsSpan( Start, Width );

        public bool Equals( Window other ) => Values.SequenceEqual( other.Values );

        public override int GetHashCode()
        {
            var hash = new HashCode();
            hash.AddBytes( System.Runtime.InteropServices.MemoryMarshal.AsBytes( Values ) );
            return hash.ToHashCode();
        }

        internal bool Uniform()
        {
            var window = Values;
            Span<int> distinct = stackalloc int[ MinimumDistinct ];
            var count = 0;
            foreach ( var token in window )
            {
                if ( distinct[ .. count ].Contains( token ) )
                    continue;
                distinct[ count ++ ] = token;
                if ( count == MinimumDistinct )
                    break;
            }
            if ( count < MinimumDistinct )
                return true;
            for ( var shift = 1; shift <= Width / 2; shift ++ )
            {
                if ( window[ .. ^ shift ].SequenceEqual( window[ shift .. ] ) )
                    return true;
            }
            return false;
        }
    }

    // #667. Only non-overlapping occurrences establish a clone. Once established, cover every occurrence.
    private static IEnumerable<( CloneEntry Entry, int First, int Last )> Find( string root, string scope )
    {
        var directory = Path.Combine( root, scope );
        if ( !Directory.Exists( directory ) )
        {
            yield break;
        }
        var ids = new Dictionary<string, int>( StringComparer.Ordinal );
        var files = Directory.EnumerateFiles( directory, "*.cs", SearchOption.AllDirectories )
            .Select( path => Path.GetRelativePath( root, path ).Replace( '\\', '/' ) )
            .Where( path => !path.Split( '/' ).Any( part => part is "Assets" or "obj" or "bin" ) )
            .Order( StringComparer.Ordinal ).Select( path => Read( root, path, ids ) ).ToArray();
        var names = ids.OrderBy( item => item.Value ).Select( item => item.Key ).ToArray();
        var first = new HashSet<Window>();
        var duplicates = new HashSet<Window>();
        foreach ( var file in files )
        {
            for ( var i = 0; i <= file.Tokens.Length - Width; i ++ )
            {
                var current = new Window( file, i );
                if ( !first.TryGetValue( current, out var other ) )
                {
                    first.Add( current );
                }
                else if ( ( !ReferenceEquals( other.Source, file ) || i - other.Start >= Width ) && !current.Uniform() )
                {
                    duplicates.Add( current );
                }
            }
        }
        foreach ( var file in files )
        {
            var covered = new bool[ file.Tokens.Length ];
            for ( var i = 0; i <= file.Tokens.Length - Width; i ++ )
            {
                if ( duplicates.Contains( new Window( file, i ) ) )
                {
                    Array.Fill( covered, true, i, Width );
                }
            }
            for ( var i = 0; i < covered.Length; i ++ )
            {
                if ( !covered[ i ] )
                    continue;
                var start = i;
                while ( i + 1 < covered.Length && covered[ i + 1 ] )
                {
                    i ++;
                }
                var code = string.Join( ' ', file.Tokens[ start .. ( i + 1 ) ].Select( id => names[ id ] ) );
                yield return ( new CloneEntry( file.Path, i - start + 1, code ), file.Lines[ start ], file.Lines[ i ] );
            }
        }
    }

    private static Source Read( string root, string path, Dictionary<string, int> ids )
    {
        var text = SourceText.From( File.ReadAllText( Path.Combine( root, path ) ) );
        var tree = CSharpSyntaxTree.ParseText( text ).GetRoot();
        // Include all editions. Keep source line boundaries while lifting conditional compilation.
        if ( tree.ContainsDirectives )
        {
            var changes = tree.DescendantTrivia().Where( trivia => trivia.IsDirective )
                .Select( trivia => new TextChange( trivia.Span, "" ) );
            text = text.WithChanges( changes );
            tree = CSharpSyntaxTree.ParseText( text ).GetRoot();
        }
        var reader = new Tokens( text, ids );
        reader.Visit( tree );
        return new Source( path, reader.Values.ToArray(), reader.Lines.ToArray() );
    }

    private sealed class Tokens( SourceText text, Dictionary<string, int> ids ) : CSharpSyntaxWalker( SyntaxWalkerDepth.Token )
    {
        internal List<int> Values { get; } = [];
        internal List<int> Lines { get; } = [];

        public override void VisitUsingDirective( UsingDirectiveSyntax node )
        {
        }

        public override void VisitInterpolatedStringExpression( InterpolatedStringExpressionSyntax node ) => Add( "L", node.SpanStart );

        public override void VisitToken( SyntaxToken token )
        {
            if ( token.IsMissing || token.Span.IsEmpty )
                return;
            if ( token.IsKind( SyntaxKind.DotToken ) && token.Parent is MemberBindingExpressionSyntax &&
                token.SpanStart > 0 && text[ token.SpanStart - 1 ] == '?' )
                return;
            var value = token.Kind() switch
            {
                SyntaxKind.StringLiteralToken or SyntaxKind.CharacterLiteralToken or SyntaxKind.NumericLiteralToken or
                    SyntaxKind.SingleLineRawStringLiteralToken or SyntaxKind.MultiLineRawStringLiteralToken => "L",
                SyntaxKind.QuestionToken when token.Parent is ConditionalAccessExpressionSyntax &&
                    token.Span.End < text.Length && text[ token.Span.End ] == '.' => "?.",
                _ => token.Text
            };
            Add( value, token.SpanStart );
        }

        private void Add( string value, int position )
        {
            if ( !ids.TryGetValue( value, out var id ) )
            {
                id = ids.Count;
                ids.Add( value, id );
            }
            Values.Add( id );
            Lines.Add( text.Lines.GetLinePosition( position ).Line + 1 );
        }
    }
}
