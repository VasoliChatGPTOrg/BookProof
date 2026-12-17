using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;

namespace Vipl.BookProof.CodeMetrics;

internal static class CommandBindings
{
    // #471, #632. Check the receiver, the ID projection and the complete loop source, not a method name in a comment.
    internal static IEnumerable<string> Registrations( string source )
    {
        var root = EditionSyntax.Parse( SourceText.From( source ) );
        foreach ( var call in root.DescendantNodes().OfType<InvocationExpressionSyntax>() )
        {
            var target = call.Expression switch
            {
                IdentifierNameSyntax identifier => identifier.Identifier.ValueText,
                MemberAccessExpressionSyntax member => member.Name.Identifier.ValueText,
                _ => ""
            };
            if ( target != "register" && !target.StartsWith( "Register", StringComparison.Ordinal ) )
                continue;
            var receiver = Normalize( call.Expression );
            if ( receiver is "Views.Register" or "window.Views.Register" )
                continue;
            var args = call.ArgumentList.Arguments;
            var key = args.FirstOrDefault()?.Expression switch
            {
                null => "",
                LambdaExpressionSyntax => "lambda",
                var expression => Normalize( expression )
            };
            var loop = call.Ancestors().OfType<ForEachStatementSyntax>().FirstOrDefault();
            var iteration = loop == null ? "" : $"foreach {loop.Identifier.ValueText} in {Normalize( loop.Expression )} ";
            var method = call.Ancestors().OfType<MethodDeclarationSyntax>().FirstOrDefault()?.Identifier.ValueText;
            yield return $"{method} -> {iteration}{receiver}({key})";
        }
    }

    private static string Normalize( ExpressionSyntax expression ) => expression.NormalizeWhitespace( eol: "\n" ).ToString();
}
