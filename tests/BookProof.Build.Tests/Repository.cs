using System.Reflection;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Vipl.BookProof.Build.Tests;

internal static class Repository
{
    internal static readonly string Root = typeof( Repository ).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>()
        .Single( item => item.Key == "RepositoryRoot" ).Value!;

    internal static string Source( string project, string file ) => Path.Combine( Root, "src", "BookProof." + project, file );

    internal static CompilationUnitSyntax Parse( string project, string file ) =>
        SyntaxFactory.ParseCompilationUnit( File.ReadAllText( Source( project, file ) ) );
}
