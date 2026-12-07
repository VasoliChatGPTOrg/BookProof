using System.Xml;
using System.Xml.Linq;
using AngleSharp.Css.Dom.Events;
using AngleSharp.Css.Parser;

namespace Vipl.BookProof.Core;

internal enum ResourceSyntax
{
    PlainText, Xml, Css
}

internal sealed record TextResourceEdit( string Path, string Source );

/// <summary>Validates editable non-content resources while retaining their exact source.</summary>
internal static class ResourceSource
{
    internal static ResourceSyntax SyntaxFor( BookResource resource ) => resource.Group == ResourceGroup.Styles ? ResourceSyntax.Css :
        resource.MediaType.EndsWith( "xml", StringComparison.OrdinalIgnoreCase ) ? ResourceSyntax.Xml : ResourceSyntax.PlainText;

    internal static SourceDiagnostic? Diagnose( string source, ResourceSyntax syntax )
    {
        switch ( syntax )
        {
            case ResourceSyntax.Css:
                return CssDiagnostic( source );
            case ResourceSyntax.Xml:
                try
                {
                    using var reader = SourceText.ReadXml( source );
                    XDocument.Load( reader );
                }
                catch ( XmlException error )
                {
                    return SourceDiagnostic.At( source, error.LineNumber, error.LinePosition, ErrorText.XmlSyntaxRule, error.Message );
                }
                return null;
            case ResourceSyntax.PlainText:
            default:
                return null;
        }
    }

    private static SourceDiagnostic? CssDiagnostic( string source )
    {
        SourceDiagnostic? diagnostic = null;
        var parser = new CssParser( new CssParserOptions
        {
            IsIncludingUnknownDeclarations = true,
            IsIncludingUnknownRules = true
        } );
        parser.Error += ( _, args ) =>
        {
            if ( diagnostic is not null || args is not CssErrorEvent error )
                return;
            var code = ( CssParseError ) error.Code;
            if ( code is CssParseError.UnknownAtRule or CssParseError.UnknownDeclarationName or CssParseError.InvalidValue )
                return;
            diagnostic = SourceDiagnostic.At( source, error.Position.Line, error.Position.Column, ErrorText.CssSyntaxRule, ErrorText.InvalidCssSyntax );
        };
        parser.ParseStyleSheet( source );
        return diagnostic;
    }
}
