using System.Xml.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;

namespace Vipl.BookProof.CodeMetrics;

// #649. Keep the catalog and its accessor references together when moving a responsibility.
internal static class CatalogMove
{
    private static readonly string[] Trees = [ "src", "tests" ];

    internal static int Run( string[] args )
    {
        var source = "src/BookProof.App/Localization/UiText";
        var option = Array.IndexOf( args, "--source" );
        if ( option >= 0 && option + 1 < args.Length )
        {
            source = args[ option + 1 ];
            args = [ .. args[ .. option ], .. args[ ( option + 2 ) .. ] ];
        }
        if ( args is not [ var target, var ns, .. var names ] || names.Length == 0 || names.Any( name => !SyntaxFacts.IsValidIdentifier( name ) )
            || ns.Split( '.' ).Any( part => !SyntaxFacts.IsValidIdentifier( part ) ) || !SyntaxFacts.IsValidIdentifier( Path.GetFileName( target ) ) )
        {
            Console.Error.WriteLine( "Usage: move-catalog [--source catalog] target namespace key..." );
            return 2;
        }
        var keys = names.ToHashSet( StringComparer.Ordinal );
        var changes = new Dictionary<string, string>( StringComparer.Ordinal );
        try
        {
            foreach ( var suffix in new[] { ".resx", ".sr-Latn.resx" } )
            {
                Move( source + suffix, target + suffix, keys, changes );
            }
            Rewrite( Path.GetFileName( source ), Path.GetFileName( target ), ns, keys, changes );
        }
        catch ( InvalidDataException error )
        {
            Console.Error.WriteLine( error.Message );
            return 1;
        }
        foreach ( var ( file, content ) in changes )
        {
            Directory.CreateDirectory( Path.GetDirectoryName( Path.GetFullPath( file ) )! );
            File.WriteAllText( file, content );
        }
        Console.WriteLine( $"Moved {keys.Count} keys into {target} and updated {changes.Count - 4} C# files." );
        return 0;
    }

    private static void Move( string source, string target, HashSet<string> keys, Dictionary<string, string> changes )
    {
        var origin = XElement.Load( source, LoadOptions.PreserveWhitespace );
        var destination = File.Exists( target ) ? XElement.Load( target, LoadOptions.PreserveWhitespace ) :
            XElement.Parse( """
                <root>
                  <resheader name="resmimetype">
                    <value>text/microsoft-resx</value>
                  </resheader>
                  <resheader name="version">
                    <value>2.0</value>
                  </resheader>
                </root>
                """, LoadOptions.PreserveWhitespace );
        foreach ( var key in keys.Order( StringComparer.Ordinal ) )
        {
            var entries = origin.Elements( "data" ).Where( entry => ( string? ) entry.Attribute( "name" ) == key ).ToArray();
            if ( entries.Length != 1 )
            {
                throw new InvalidDataException( $"Expected one entry for {key} in {source}." );
            }
            if ( destination.Elements( "data" ).Any( entry => ( string? ) entry.Attribute( "name" ) == key ) )
            {
                throw new InvalidDataException( $"{target} already contains {key}." );
            }
            var entry = entries[ 0 ];
            if ( entry.PreviousNode is XText indent && string.IsNullOrWhiteSpace( indent.Value ) )
            {
                indent.Remove();
            }
            entry.Remove();
            if ( destination.LastNode is XText tail && string.IsNullOrWhiteSpace( tail.Value ) )
            {
                tail.AddBeforeSelf( "\n  ", entry );
            }
            else
            {
                destination.Add( "\n  ", entry, "\n" );
            }
        }
        changes.Add( source, Serialize( origin ) );
        changes.Add( target, Serialize( destination ) );
    }

    private static string Serialize( XElement root ) =>
        "<?xml version=\"1.0\" encoding=\"utf-8\"?>\n" + root.ToString( SaveOptions.DisableFormatting ).ReplaceLineEndings( "\n" ) + "\n";

    private static void Rewrite( string origin, string target, string ns, HashSet<string> keys, Dictionary<string, string> changes )
    {
        foreach ( var tree in Trees.Where( Directory.Exists ) )
        {
            foreach ( var file in Directory.EnumerateFiles( tree, "*.cs", SearchOption.AllDirectories ) )
            {
                if ( file.Split( Path.DirectorySeparatorChar ).Any( part => part is "bin" or "obj" ) )
                    continue;
                var text = File.ReadAllText( file );
                if ( !text.Contains( origin, StringComparison.Ordinal ) )
                    continue;
                var source = SourceText.From( text );
                var unit = EditionSyntax.Parse( source );
                var edits = unit.DescendantNodes().OfType<MemberAccessExpressionSyntax>()
                    .Where( access => access.Expression is IdentifierNameSyntax id && id.Identifier.ValueText == origin && keys.Contains( access.Name.Identifier.ValueText ) )
                    .Select( access => new TextChange( access.Expression.Span, target ) )
                    .ToList();
                if ( edits.Count == 0 )
                    continue;
                if ( !Imports( unit, ns ) && !GlobalImport( file, ns ) && !unit.Members.OfType<BaseNamespaceDeclarationSyntax>().Any( item => item.Name.ToString() == ns ) )
                {
                    var line = unit.Usings.LastOrDefault( item => item.GlobalKeyword.IsKind( SyntaxKind.GlobalKeyword ) )?.FullSpan.End ?? 0;
                    var newline = text.Contains( "\r\n", StringComparison.Ordinal ) ? "\r\n" : "\n";
                    edits.Add( new TextChange( new TextSpan( line, 0 ), $"using {ns};{newline}" ) );
                }
                changes.Add( file, source.WithChanges( edits ).ToString() );
            }
        }
    }

    private static bool Imports( CompilationUnitSyntax unit, string ns ) =>
        unit.Usings.Any( item => item.Alias is null && item.StaticKeyword.IsKind( SyntaxKind.None ) && item.Name?.ToString() == ns );

    private static bool GlobalImport( string file, string ns )
    {
        for ( var directory = new FileInfo( file ).Directory; directory is not null; directory = directory.Parent )
        {
            if ( !directory.EnumerateFiles( "*.csproj" ).Any() )
                continue;
            var path = Path.Combine( directory.FullName, "GlobalUsings.cs" );
            return File.Exists( path ) && Imports( SyntaxFactory.ParseCompilationUnit( File.ReadAllText( path ) ), ns );
        }
        return false;
    }
}
