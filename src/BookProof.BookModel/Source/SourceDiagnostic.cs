using System.Xml;
using Vipl.BookProof.BookModel.Localization;

namespace Vipl.BookProof.BookModel;

public enum SourceDiagnosticSeverity
{
    Error, Warning
}

/// <summary>A UTF-16 source range reported against one exact draft, with one-based editor coordinates.</summary>
public sealed record SourceDiagnostic( int Offset, int Length, int Line, int Column, string Rule, string Message )
{
    /// <summary>An error blocks the source where it is the authoritative syntax diagnostic; a warning never blocks.</summary>
    public SourceDiagnosticSeverity Severity { get; init; } = SourceDiagnosticSeverity.Error;

    public static SourceDiagnostic Syntax( string source, XmlException error ) => At( source, error.LineNumber, error.LinePosition, BookModelErrors.XhtmlSyntaxRule, FailureReason.Of( error ) );

    public static SourceDiagnostic Root( string source, string message )
    {
        using var reader = SourceText.ReadXml( source );
        reader.MoveToContent();
        var info = ( IXmlLineInfo ) reader;
        var diagnostic = At( source, info.LineNumber, Math.Max( 1, info.LinePosition - 1 ), BookModelErrors.XhtmlRootRule, message );
        return diagnostic with
        {
            Length = SourceXml.TagEnd( source, diagnostic.Offset ) - diagnostic.Offset
        };
    }

    public static SourceDiagnostic At( string source, int line, int column, string rule, string message )
    {
        var starts = SourceText.LineStarts( source );
        var index = Math.Clamp( line - 1, 0, starts.Length - 1 );
        var start = starts[ index ];
        var end = SourceText.LineEnd( source, starts, index );
        var offset = start + Math.Clamp( column - 1, 0, end - start );
        if ( offset > start && SourceText.SplitsSurrogate( source, offset ) )
        {
            offset --;
        }

        var finish = offset;
        while ( finish < end && ( char.IsLetterOrDigit( source[ finish ] ) || source[ finish ] is '_' or ':' or '-' or '.' ) )
        {
            finish ++;
        }

        if ( finish == offset && offset < source.Length )
        {
            finish = offset + ( SourceText.SplitsSurrogate( source, offset + 1 ) ? 2 : 1 );
        }

        return new( offset, finish - offset, index + 1, offset - start + 1, rule, message );
    }
}
