using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;

namespace Vipl.BookProof.CodeMetrics;

internal static class EditionSyntax
{
    // #667. Keep spans aligned with the original file for both source edits and diagnostics.
    internal static CompilationUnitSyntax Parse( SourceText text )
    {
        var tree = CSharpSyntaxTree.ParseText( text ).GetCompilationUnitRoot();
        if ( !tree.ContainsDirectives )
            return tree;
        var changes = tree.DescendantTrivia().Where( trivia => trivia.IsDirective )
            .Select( trivia => new TextChange( trivia.Span, new string( ' ', trivia.Span.Length ) ) );
        return CSharpSyntaxTree.ParseText( text.WithChanges( changes ) ).GetCompilationUnitRoot();
    }
}
