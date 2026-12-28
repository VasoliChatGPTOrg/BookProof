using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Vipl.BookProof.ModuleBuild;

// #703. A new standalone class cannot participate in lookup without its name. Reject partial classes,
// extension providers, assembly attributes, global imports and conditional code as independent additions.
internal sealed record BindingSurface( string Configuration, Dictionary<string, string> Files, Dictionary<string, string> Classes,
    Dictionary<string, string> Namespaces )
{
    internal static string? StandaloneClass( SyntaxTree tree )
    {
        var root = tree.GetCompilationUnitRoot();
        if ( root.ContainsDirectives || root.AttributeLists.Count != 0 || root.Usings.Any( item => item.GlobalKeyword.IsKind( SyntaxKind.GlobalKeyword ) )
            || root.Members is not [ BaseNamespaceDeclarationSyntax { Members: [ TypeDeclarationSyntax type ] } ]
            || type.Modifiers.Any( SyntaxKind.StaticKeyword ) || type.Modifiers.Any( SyntaxKind.PartialKeyword )
            || type.AttributeLists.Count != 0 || type.BaseList is not null || type.Identifier.ValueText.EndsWith( "Attribute", StringComparison.Ordinal ) )
            return null;

        return type is ClassDeclarationSyntax || IsDataRecord( type ) ? type.Identifier.ValueText : null;
    }

    // #703. The synthesized members of a sealed positional record belong to that type alone.
    private static bool IsDataRecord( TypeDeclarationSyntax type ) =>
        type is RecordDeclarationSyntax { ParameterList: not null } record && record.IsKind( SyntaxKind.RecordDeclaration )
        && record.Modifiers.Any( SyntaxKind.SealedKeyword ) && record.SemicolonToken.IsKind( SyntaxKind.SemicolonToken )
        && record.OpenBraceToken.IsKind( SyntaxKind.None ) && !record.ContainsDiagnostics
        && !record.DescendantNodes().OfType<AttributeListSyntax>().Any();

    internal static BindingSurface? Capture( string directory, Module module )
    {
        if ( module.Configuration is null || !Directory.Exists( directory ) )
            return null;

        var files = new Dictionary<string, string>( StringComparer.Ordinal );
        var namespaces = new Dictionary<string, string>( StringComparer.Ordinal );
        var classes = new Dictionary<string, string>( StringComparer.Ordinal );
        foreach ( var path in Directory.EnumerateFiles( directory, "*.cs", SearchOption.AllDirectories ).Order( StringComparer.Ordinal ) )
        {
            var name = Path.GetRelativePath( directory, path ).Replace( '\\', '/' );
            if ( name.StartsWith( "obj/", StringComparison.Ordinal ) || name.StartsWith( "bin/", StringComparison.Ordinal ) )
                continue;

            files.Add( name, PackageVerifier.Hash( path ) );
            var tree = CSharpSyntaxTree.ParseText( File.ReadAllText( path ) );
            var root = tree.GetCompilationUnitRoot();
            if ( root is { ContainsDirectives: false, Members: [ BaseNamespaceDeclarationSyntax declaration ] } )
            {
                namespaces.Add( name, declaration.Name.ToString() );
            }
            if ( StandaloneClass( tree ) is { } identifier )
            {
                classes.Add( name, identifier );
            }
        }
        return new BindingSurface( module.Configuration, files, classes, namespaces );
    }
}
