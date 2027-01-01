using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Vipl.BookProof.ModuleBuild;

// #703. A new standalone type cannot participate in lookup without its name. Reject partial classes,
// extension providers, assembly attributes, global imports and conditional code as independent additions.
internal sealed record BindingSurface( string Configuration, Dictionary<string, string> Files, Dictionary<string, string> Classes,
    Dictionary<string, string> Namespaces )
{
    internal static string? StandaloneType( SyntaxTree tree )
    {
        var root = tree.GetCompilationUnitRoot();
        if ( root.ContainsDiagnostics || root.ContainsDirectives || root.AttributeLists.Count != 0 || root.Usings.Any( item => item.GlobalKeyword.IsKind( SyntaxKind.GlobalKeyword ) )
            || root.Members is not [ BaseNamespaceDeclarationSyntax { Members: [ BaseTypeDeclarationSyntax type ] } ]
            || type.Modifiers.Any( SyntaxKind.PartialKeyword )
            || type.AttributeLists.Count != 0 || type.BaseList is not null || type.Identifier.ValueText.EndsWith( "Attribute", StringComparison.Ordinal ) )
            return null;

        if ( type is ClassDeclarationSyntax helper && helper.Modifiers.Any( SyntaxKind.StaticKeyword ) )
            return IsIndependentHelper( helper ) ? helper.Identifier.ValueText : null;
        if ( type is ClassDeclarationSyntax )
            return type.Identifier.ValueText;
        if ( type.DescendantNodes().OfType<AttributeListSyntax>().Any() )
            return null;
        return type is EnumDeclarationSyntax or InterfaceDeclarationSyntax || IsDataRecord( type ) ? type.Identifier.ValueText : null;
    }

    // #703. Both extension blocks and classic receiver parameters can change unnamed consumers.
    private static bool IsIndependentHelper( ClassDeclarationSyntax helper ) =>
        helper.Members.All( member => member is FieldDeclarationSyntax or PropertyDeclarationSyntax or MethodDeclarationSyntax )
        && !helper.DescendantNodes().OfType<AttributeListSyntax>().Any()
        && !helper.DescendantNodes().OfType<ParameterSyntax>().Any( parameter => parameter.Modifiers.Any( SyntaxKind.ThisKeyword ) );

    // #703. Synthesized members of positional value records and sealed records belong to the declared type.
    private static bool IsDataRecord( BaseTypeDeclarationSyntax type ) =>
        type is RecordDeclarationSyntax { ParameterList: not null } record
        && record.SemicolonToken.IsKind( SyntaxKind.SemicolonToken ) && record.OpenBraceToken.IsKind( SyntaxKind.None )
        && ( record.IsKind( SyntaxKind.RecordDeclaration ) && record.Modifiers.Any( SyntaxKind.SealedKeyword )
            || record.IsKind( SyntaxKind.RecordStructDeclaration ) && record.Modifiers.Any( SyntaxKind.ReadOnlyKeyword ) );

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
            if ( StandaloneType( tree ) is { } identifier )
            {
                classes.Add( name, identifier );
            }
        }
        return new BindingSurface( module.Configuration, files, classes, namespaces );
    }
}
