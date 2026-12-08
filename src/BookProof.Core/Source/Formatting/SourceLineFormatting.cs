using System.Text.RegularExpressions;
using AngleSharp.Css.Parser;

namespace Vipl.BookProof.Core;

public sealed record SourceLineFormat( int Width = 100, int Indentation = 2, bool Tabs = false, bool Reflow = true )
{
    public const int MinimumWidth = 40;
    public const int MaximumWidth = 300;

    public SourceLineFormat Normalize() => this with
    {
        Width = Math.Clamp( Width, MinimumWidth, MaximumWidth ),
        Indentation = DocumentViewState.NormalizeIndentation( Indentation )
    };
}

/// <summary>Only adds line breaks at lexical boundaries where the surrounding representation is preserved.</summary>
public static partial class SourceFormatting
{
    private readonly record struct LineBoundary( int Start, int Length, int Indent );

    [ GeneratedRegex( @"[ \t\r\n\f]+", RegexOptions.CultureInvariant ) ]
    private static partial Regex HtmlSpaces();

    private static string CollapseHtmlSpaces( string value ) => HtmlSpaces().Replace( value, " " );

    public static FormattedSource FormatLongXhtml( string source, int start, int end, SourceLineFormat options, CancellationToken ct = default )
    {
        options = options.Normalize();
        if ( !options.Reflow )
            return FormatXhtml( source, start, end, ct, options );
        SourceStructure.CheckRange( source, start, end, ct );
        var elements = SourceXml.Read( source, ct ).ToArray();
        var safeWhitespace = !source.Contains( XmlSyntax.StylesheetInstruction, StringComparison.OrdinalIgnoreCase ) &&
            !elements.Any( element => element.Local is HtmlTags.Style or HtmlTags.Link ||
                element.Attribute( MarkupAttributes.Style, "" ) is not null || element.Attribute( MarkupAttributes.Space, XmlNamespaces.Xml ) is not null );
        var boundaries = new List<LineBoundary>();
        foreach ( var element in elements )
        {
            var previous = element.NameStart + element.Name.Length;
            foreach ( var attribute in element.Attributes )
            {
                if ( element.Start >= start && element.OpenEnd <= end )
                {
                    boundaries.Add( new( previous, attribute.Start - previous, element.Depth + 1 ) );
                }
                previous = attribute.End;
            }
        }
        if ( safeWhitespace )
        {
            AddBlockBoundaries( source, elements, boundaries, ct );
            foreach ( var run in SourceTextRuns.Scan( source, ct ).Where( run => run.Supported &&
                run.Ancestors.Any( element => element.Local == HtmlTags.Paragraph ) &&
                run.Ancestors.All( element => element.Local != HtmlTags.Preformatted && !element.IsSemanticReference ) ) )
            {
                for ( var offset = Math.Max( start, run.Start + 1 ); offset < Math.Min( end, run.End - 1 ); offset ++ )
                {
                    if ( source[ offset ] == ' ' && char.IsAsciiLetterOrDigit( source[ offset - 1 ] ) && char.IsAsciiLetterOrDigit( source[ offset + 1 ] ) )
                    {
                        boundaries.Add( new( offset, 1, run.Ancestors.Length ) );
                    }
                }
            }
        }
        var formatted = WrapBoundaries( source, boundaries.Where( item => item.Start >= start && item.Start + item.Length <= end ), options, ct );
        return !Equivalent( source, formatted.Text, safeWhitespace )
            ? throw new InvalidDataException( ErrorText.FormattingWouldChangeXMLContentSourceWasRetained )
            : formatted;
    }

    private static void AddBlockBoundaries( string source, SourceElement[] elements, List<LineBoundary> boundaries, CancellationToken ct )
    {
        var parents = new Stack<SourceElement>();
        var previousBlocks = new HashSet<( int Parent, int End )>();
        foreach ( var element in elements )
        {
            ct.ThrowIfCancellationRequested();
            while ( parents.TryPeek( out var preceding ) && preceding.End <= element.Start )
            {
                parents.Pop();
            }
            if ( parents.TryPeek( out var parent ) && parent.Namespace == XmlNamespaces.Xhtml && element.Namespace == XmlNamespaces.Xhtml &&
                parents.All( ancestor => ancestor.Local != HtmlTags.Preformatted && !ancestor.IsSemanticReference ) &&
                parent.Local is HtmlTags.Body or HtmlTags.Div or HtmlTags.Section &&
                element.Local is HtmlTags.Paragraph or HtmlTags.Div or HtmlTags.Section && !element.IsSemanticReference )
            {
                if ( element.Start == parent.OpenEnd || previousBlocks.Contains( ( parent.Start, element.Start ) ) )
                {
                    boundaries.Add( new( element.Start, 0, element.Depth ) );
                }
                if ( element.End == parent.CloseStart && source[ element.End ] == '<' )
                {
                    boundaries.Add( new( element.End, 0, parent.Depth ) );
                }
                previousBlocks.Add( ( parent.Start, element.End ) );
            }
            if ( !element.Empty )
            {
                parents.Push( element );
            }
        }
    }

    public static FormattedSource FormatLongCss( string source, SourceLineFormat options, CancellationToken ct = default )
    {
        options = options.Normalize();
        if ( !options.Reflow )
            return new( source, [] );
        var boundaries = CssDeclarationBoundaries( source, ct );
        var formatted = WrapBoundaries( source, boundaries, options, ct );
        var parser = new CssParser();
        return RuleText( source ) != RuleText( formatted.Text )
            ? throw new InvalidDataException( ErrorText.FormattingWouldChangeCssContent )
            : formatted;

        string RuleText( string css ) => string.Concat( parser.ParseStyleSheet( css ).Rules.Select( rule => rule.CssText ) );
    }

    private static IEnumerable<LineBoundary> CssDeclarationBoundaries( string source, CancellationToken ct )
    {
        var open = new Stack<char>();
        var quote = '\0';
        for ( var index = 0; index < source.Length; index ++ )
        {
            ct.ThrowIfCancellationRequested();
            var character = source[ index ];
            if ( character == '\\' )
            {
                index ++;
                continue;
            }
            if ( quote != '\0' )
            {
                if ( character == quote )
                {
                    quote = '\0';
                }
                continue;
            }
            switch ( character )
            {
                case '/' when index + 1 < source.Length && source[ index + 1 ] == '*':
                    index = source.IndexOf( "*/", index + 2, StringComparison.Ordinal ) + 1;
                    if ( index == 0 )
                    {
                        throw new InvalidDataException( ErrorText.FormattingWouldChangeCssContent );
                    }
                    break;
                case '\'' or '"':
                    quote = character;
                    break;
                case '{' or '[' or '(':
                    open.Push( character );
                    break;
                case '}' or ']' or ')':
                    var opening = character switch
                    {
                        '}' => '{',
                        ']' => '[',
                        _ => '('
                    };
                    if ( !open.TryPop( out var actual ) || actual != opening )
                    {
                        throw new InvalidDataException( ErrorText.FormattingWouldChangeCssContent );
                    }
                    break;
                case ';' when open.Count == 1 && open.Peek() == '{':
                    var end = index + 1;
                    while ( end < source.Length && source[ end ] is ' ' or '\t' )
                    {
                        end ++;
                    }
                    if ( end < source.Length && source[ end ] is not ( '}' or '\r' or '\n' ) )
                    {
                        yield return new( index + 1, end - index - 1, 1 );
                    }
                    break;
            }
        }
        if ( open.Count > 0 || quote != '\0' || source.EndsWith( '\\' ) )
        {
            throw new InvalidDataException( ErrorText.FormattingWouldChangeCssContent );
        }
    }

    private static FormattedSource WrapBoundaries( string source, IEnumerable<LineBoundary> boundaries, SourceLineFormat options, CancellationToken ct )
    {
        var eol = source.Contains( "\r\n", StringComparison.Ordinal ) ? "\r\n" : "\n";
        var candidates = boundaries.DistinctBy( item => item.Start ).OrderBy( item => item.Start ).ToArray();
        var edits = new List<SourceFormatEdit>();
        var column = 0;
        var consumed = 0;
        for ( var i = 0; i < candidates.Length; i ++ )
        {
            ct.ThrowIfCancellationRequested();
            var candidate = candidates[ i ];
            var end = candidate.Start + candidate.Length;
            var next = i + 1 < candidates.Length ? candidates[ i + 1 ].Start : source.Length;
            if ( candidate.Start < consumed || next < end )
                continue;
            column = ColumnAfter( source.AsSpan( consumed, candidate.Start - consumed ), column, options.Indentation );
            consumed = candidate.Start;
            var nextSegment = source.AsSpan( candidate.Start, next - candidate.Start );
            var lineEnd = nextSegment.IndexOfAny( '\r', '\n' );
            if ( lineEnd >= 0 )
            {
                nextSegment = nextSegment[ .. lineEnd ];
            }
            if ( nextSegment.Length <= candidate.Length || column == 0 || ColumnAfter( nextSegment, column, options.Indentation ) <= options.Width )
                continue;
            var indent = LineIndent( candidate.Indent, options );
            edits.Add( new( candidate.Start, source[ candidate.Start .. end ], eol + indent, [] ) );
            column = ColumnAfter( indent, 0, options.Indentation );
            consumed = end;
        }
        return new( SourceText.Splice( source, edits.Select( edit => ( edit.Start, edit.Before.Length, edit.After ) ), ct ), edits );
    }

    private static string LineIndent( int depth, SourceLineFormat options ) => options.Tabs
        ? new( '\t', Math.Min( depth, MaximumIndentDepth ) ) : new( ' ', Math.Min( depth, MaximumIndentDepth ) * options.Indentation );

    public static int CountLongLines( string text, SourceLineFormat format )
    {
        var options = format.Normalize();
        return text.Split( '\n' ).Count( line => ColumnAfter( line.AsSpan().TrimEnd( '\r' ), 0, options.Indentation ) > options.Width );
    }

    private static int ColumnAfter( ReadOnlySpan<char> text, int column, int tabWidth )
    {
        foreach ( var character in text )
        {
            column = character switch
            {
                '\t' => column + tabWidth - column % tabWidth,
                '\r' or '\n' => 0,
                _ => column + 1
            };
        }
        return column;
    }
}
