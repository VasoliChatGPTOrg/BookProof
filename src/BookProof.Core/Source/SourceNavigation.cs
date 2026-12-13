using System.Net;
using AngleSharp.Dom;
using AngleSharp.Html.Parser;

namespace Vipl.BookProof.Core;

public sealed record SourceSpan( int Offset, int Length );

public sealed record SourceLinePosition( int Offset, int Line, int Column );

public sealed record SourceTagTarget( SourceSpan Range, string Name, bool Empty );

public sealed record SourceReference( string Value, SourceSpan Range, string Kind );

public sealed record LocalSourceTarget( string Path, string? Fragment );

/// <summary>Read-only navigation against exact UTF-16 source. References never become filesystem or network requests.</summary>
public static class SourceNavigation
{
    public static SourceLinePosition AtLine( string source, int line, int column = 1 )
    {
        var lines = SourceText.LineStarts( source );
        if ( line < 1 || line > lines.Length )
        {
            throw new InvalidDataException( ErrorText.ChooseALineWithinTheCurrentSource );
        }

        var start = lines[ line - 1 ];
        var end = SourceText.LineEnd( source, lines, line - 1 );

        if ( column < 1 || column > end - start + 1 )
        {
            throw new InvalidDataException( ErrorText.ChooseAColumnWithinTheSelectedSourceLine );
        }

        var offset = start + column - 1;
        if ( offset > start && SourceText.SplitsSurrogate( source, offset ) )
        {
            offset --;
        }

        return new( offset, line, offset - start + 1 );
    }

    public static SourceTagTarget MatchingTag( string source, int caret, CancellationToken ct = default )
    {
        CheckCaret( source, caret );
        SourceTagTarget? result = null;
        var priority = int.MaxValue;
        var size = int.MaxValue;
        foreach ( var element in SourceXml.Read( source, ct ) )
        {
            if ( element.Empty )
            {
                if ( caret >= element.Start && caret < element.End )
                {
                    Choose( new( new( element.Start, element.End - element.Start ), element.Name, true ), 0, element.End - element.Start );
                }

                continue;
            }
            if ( caret < element.Start || caret > element.End )
                continue;
            var closing = caret >= element.CloseStart && caret < element.End;
            var tag = closing || caret >= element.Start && caret < element.OpenEnd;
            Choose( new( closing ? new( element.Start, element.OpenEnd - element.Start ) : new( element.CloseStart, element.End - element.CloseStart ), element.Name, false ),
                tag ? 0 : 1,
                element.End - element.Start );
        }
        return result ?? throw new InvalidDataException( ErrorText.PlaceTheCaretInsideAnXMLElementOrTag );
        void Choose( SourceTagTarget target, int candidatePriority, int candidateSize )
        {
            if ( candidatePriority >= priority && ( candidatePriority != priority || candidateSize >= size ) )
                return;
            result = target;
            priority = candidatePriority;
            size = candidateSize;
        }
    }

    public static SourceReference ReferenceAt( string source, int caret, bool css = false, bool html = false, CancellationToken ct = default )
    {
        CheckCaret( source, caret );
        if ( css )
            return CssReference( source, caret, ct );
        if ( html )
            return HtmlReference( source, caret, ct );
        SourceReference? found = null;
        var hasBase = false;
        foreach ( var element in SourceXml.Read( source, ct ) )
        {
            hasBase |= DeclaresBase( element );
            foreach ( var attribute in element.Attributes.Where( attribute => HtmlGrammar.ResourceReferenceAttributes.Contains( attribute.Local ) ) )
            {
                if ( caret >= attribute.ValueStart && caret <= attribute.ValueStart + attribute.ValueLength )
                {
                    found = new( attribute.Value, new( attribute.ValueStart, attribute.ValueLength ), attribute.Name );
                }
            }
        }
        if ( found is null )
        {
            throw new InvalidDataException( ErrorText.PlaceTheCaretInsideACompleteHrefSrcPoster );
        }

        return hasBase ? throw new InvalidDataException( ErrorText.ThisSourceDeclaresABaseURIUseBookTo ) : found;
    }

    public static LocalSourceTarget Resolve( Book book, string from, string reference )
        => Resolve( book.Resources.Keys.ToImmutableHashSet( StringComparer.Ordinal ), from, reference );

    internal static bool DeclaresBase( SourceElement element ) => element.Attribute( "base", XmlNamespaces.Xml ) is not null ||
        element.Local == HtmlTags.Base && element.Attributes.Any( attribute => attribute.Name == MarkupAttributes.Href );

    internal static LocalSourceTarget Resolve( IReadOnlySet<string> paths, string from, string reference )
    {
        if ( reference.Length == 0 || reference != reference.Trim() )
        {
            throw new InvalidDataException( ErrorText.UseAnExplicitLocalReferenceWithoutLeadingOrTrailing );
        }

        if ( reference.StartsWith( "//", StringComparison.Ordinal ) || Uri.TryCreate( reference, UriKind.Absolute, out _ ) )
        {
            throw new InvalidDataException( ErrorText.OnlyReferencesToResourcesInThisLoadedBookCan );
        }

        var target = ResolveLocal( from, reference );
        return paths.Contains( target.Path )
            ? target
            : throw new InvalidDataException( ErrorText.Format( ErrorText.ReferenceTargetIsNotAResourceInThisLoaded, target.Path ) );
    }

    /// <summary>Resolve a local URI before checking membership in a book or a transform's narrower document scope.</summary>
    internal static LocalSourceTarget ResolveLocal( string from, string reference )
    {
        var parts = reference.Split( '#', 2 );
        var raw = parts[ 0 ].Split( '?', 2 )[ 0 ];
        var path = raw.Length == 0 ? from : Book.ResolvePath( from, parts[ 0 ] );
        var fragment = parts is [ _, { Length: > 0 } ] ? Uri.UnescapeDataString( parts[ 1 ] ) : null;
        return new( path, fragment );
    }

    public static string Relative( string from, string to )
    {
        return Resource( from ).MakeRelativeUri( Resource( to ) ).ToString();
        static Uri Resource( string path ) => new( EpubFormat.DocumentBase + string.Join( '/', path.Split( '/' ).Select( Uri.EscapeDataString ) ) );
    }

    public static SourceSpan FindId( string source, string id, bool html = false, CancellationToken ct = default )
    {
        var matches = new List<int>();
        if ( html )
        {
            ct.ThrowIfCancellationRequested();
            using var document = new HtmlParser( new HtmlParserOptions
            {
                IsKeepingSourceReferences = true
            } ).ParseDocument( source );
            matches.AddRange( document.All.Where( element => element.Id == id && element.SourceReference is not null ).Select( element => element.SourceReference!.Position.Index ) );
        }
        else
        {
            matches.AddRange( SourceXml.Read( source, ct ).Where( element => element.Id == id ).Select( element => element.Start ) );
        }
        ct.ThrowIfCancellationRequested();
        if ( matches.Count != 1 )
        {
            throw new InvalidDataException( matches.Count == 0 ? ErrorText.Format( ErrorText.TheFragmentIDIsMissingInTheCurrentTarget, id ) : ErrorText.Format( ErrorText.TheFragmentIDIsAmbiguousInTheCurrentTarget, id ) );
        }

        var start = matches[ 0 ];
        return new( start, SourceFormatting.TagEnd( source, start ) - start );
    }

    /// <summary>A raw attribute in tag source; <see cref="HasValue"/> is false for a name without an assignment.</summary>
    private readonly record struct TagAttribute( string Name, int ValueStart, int ValueEnd, bool HasValue );

    private static SourceReference HtmlReference( string source, int caret, CancellationToken ct )
    {
        ct.ThrowIfCancellationRequested();
        using var document = new HtmlParser( new HtmlParserOptions
        {
            IsKeepingSourceReferences = true
        } ).ParseDocument( source );
        SourceReference? found = null;
        var hasBase = false;
        foreach ( var element in document.All )
        {
            ct.ThrowIfCancellationRequested();
            hasBase |= element.LocalName == HtmlTags.Base && element.HasAttribute( MarkupAttributes.Href ) || element.HasAttribute( MarkupAttributes.XmlBase );
            found = ReferenceInElement( source, caret, element ) ?? found;
        }
        if ( found is null )
        {
            throw new InvalidDataException( ErrorText.PlaceTheCaretInsideACompleteLocalResourceReference );
        }

        return hasBase ? throw new InvalidDataException( ErrorText.ThisSourceDeclaresABaseURIUseBookTo ) : found;
    }

    /// <summary>The resource reference whose value holds the caret in this element's start tag; a duplicated attribute is ambiguous.</summary>
    private static SourceReference? ReferenceInElement( string source, int caret, IElement element )
    {
        if ( element.SourceReference?.Position.Index is not { } opening || opening < 0 || opening >= source.Length || source[ opening ] != '<' )
            return null;
        var end = SourceFormatting.TagEnd( source, opening );
        if ( caret < opening || caret > end )
            return null;
        var names = new HashSet<string>( StringComparer.OrdinalIgnoreCase );
        var duplicate = new HashSet<string>( StringComparer.OrdinalIgnoreCase );
        SourceReference? candidate = null;
        foreach ( var attribute in TagAttributes( source, opening, end ) )
        {
            if ( !names.Add( attribute.Name ) )
            {
                duplicate.Add( attribute.Name );
            }

            if ( !attribute.HasValue || caret < attribute.ValueStart || caret > attribute.ValueEnd || !HtmlGrammar.ResourceReferenceAttributes.Contains( attribute.Name.Split( ':' ).Last().ToLowerInvariant() ) )
                continue;
            var raw = WebUtility.HtmlDecode( source[ attribute.ValueStart .. attribute.ValueEnd ] );
            candidate = new( element.GetAttribute( attribute.Name.ToLowerInvariant() ) ?? element.GetAttribute( attribute.Name ) ?? raw,
                new( attribute.ValueStart, attribute.ValueEnd - attribute.ValueStart ),
                attribute.Name );
        }
        if ( candidate is not null && duplicate.Contains( candidate.Kind ) )
        {
            throw new InvalidDataException( ErrorText.TheReferenceAttributeIsDuplicatedUseAnUnambiguousReference );
        }

        return candidate;
    }

    /// <summary>Attributes after the tag name in source order, with quoted or unquoted value bounds.</summary>
    private static IEnumerable<TagAttribute> TagAttributes( string source, int opening, int end )
    {
        var index = opening + 1;
        while ( index < end && !char.IsWhiteSpace( source[ index ] ) && source[ index ] is not ( '>' or '/' ) )
        {
            index ++;
        }

        while ( index < end )
        {
            index = SkipWhiteSpace( source, index, end );
            if ( index >= end || source[ index ] is '>' or '/' )
            {
                yield break;
            }
            var nameStart = index;
            while ( index < end && !char.IsWhiteSpace( source[ index ] ) && source[ index ] is not ( '=' or '>' or '/' ) )
            {
                index ++;
            }

            if ( index == nameStart )
            {
                index ++;
                continue;
            }
            var name = source[ nameStart .. index ];
            index = SkipWhiteSpace( source, index, end );
            if ( index >= end || source[ index ] != '=' )
            {
                yield return new( name, 0, 0, false );
                continue;
            }
            index = SkipWhiteSpace( source, index + 1, end );
            var quote = index < end && source[ index ] is '\'' or '"' ? source[ index ++ ] : '\0';
            var valueStart = index;
            while ( index < end && ( quote != '\0' ? source[ index ] != quote : !char.IsWhiteSpace( source[ index ] ) && source[ index ] != '>' ) )
            {
                index ++;
            }

            var valueEnd = index;
            if ( quote != '\0' && index < end )
            {
                index ++;
            }

            yield return new( name, valueStart, valueEnd, true );
        }
    }

    internal static int SkipWhiteSpace( string source, int index, int end )
    {
        while ( index < end && char.IsWhiteSpace( source[ index ] ) )
        {
            index ++;
        }

        return index;
    }

    private static SourceReference CssReference( string source, int caret, CancellationToken ct )
    {
        for ( var index = 0; index < source.Length; )
        {
            ct.ThrowIfCancellationRequested();
            if ( source.AsSpan( index ).StartsWith( "/*" ) )
            {
                var commentEnd = source.IndexOf( "*/", index + 2, StringComparison.Ordinal );
                index = commentEnd < 0 ? source.Length : commentEnd + 2;
                continue;
            }
            if ( source[ index ] is '\'' or '"' )
            {
                SkipString( source, ref index );
                continue;
            }
            var import = source[ index ] == '@' && source.AsSpan( index ).StartsWith( CssRules.ImportRule, StringComparison.OrdinalIgnoreCase )
                && index + CssRules.ImportRule.Length < source.Length && char.IsWhiteSpace( source[ index + CssRules.ImportRule.Length ] );
            var url = ( index == 0 || !NameChar( source[ index - 1 ] ) ) && source.AsSpan( index ).StartsWith( CssRules.UrlFunction, StringComparison.OrdinalIgnoreCase );
            if ( !import && !url )
            {
                index ++;
                continue;
            }
            index += import ? CssRules.ImportRule.Length : CssRules.UrlFunction.Length;
            while ( index < source.Length && char.IsWhiteSpace( source[ index ] ) )
            {
                index ++;
            }

            if ( import && ( index >= source.Length || source[ index ] is not ( '\'' or '"' ) ) )
                continue;
            var value = ReadCssReferenceValue( source, ref index, !import );
            if ( caret < value.Start || caret > value.End || !value.Complete )
                continue;
            return value.Escaped
                ? throw new InvalidDataException( ErrorText.CSSEscapedURLsRequireExplicitResourceNavigationInBook )
                : new( source[ value.Start .. value.End ], new( value.Start, value.End - value.Start ), import ? CssRules.ImportRule : CssRules.UrlFunctionName );
        }
        throw new InvalidDataException( ErrorText.PlaceTheCaretInsideACompleteCSSUrlOr );
    }

    private static ( int Start, int End, bool Complete, bool Escaped ) ReadCssReferenceValue( string source, ref int index, bool parenthesized )
    {
        var quote = index < source.Length && source[ index ] is '\'' or '"' ? source[ index ++ ] : '\0';
        var start = index;
        var escaped = false;
        while ( index < source.Length && ( quote != '\0' ? source[ index ] != quote : source[ index ] != ')' && !char.IsWhiteSpace( source[ index ] ) ) )
        {
            if ( source[ index ] == '\\' )
            {
                escaped = true;
                index = Math.Min( source.Length, index + 2 );
            }
            else
            {
                index ++;
            }
        }
        var end = index;
        var complete = quote == '\0' || index < source.Length && source[ index ] == quote;
        if ( quote != '\0' && complete )
        {
            index ++;
        }

        if ( !parenthesized )
            return ( start, end, complete, escaped );
        while ( index < source.Length && char.IsWhiteSpace( source[ index ] ) )
        {
            index ++;
        }

        complete &= index < source.Length && source[ index ] == ')';
        if ( complete )
        {
            index ++;
        }

        return ( start, end, complete, escaped );
    }

    private static void SkipString( string source, ref int index )
    {
        var quote = source[ index ++ ];
        while ( index < source.Length )
        {
            var value = source[ index ++ ];
            if ( value == '\\' )
            {
                index = Math.Min( source.Length, index + 1 );
            }
            else if ( value == quote )
                break;
        }
    }

    private static bool NameChar( char value ) => char.IsLetterOrDigit( value ) || value is '_' or '-' or '\\';

    private static void CheckCaret( string source, int caret )
    {
        if ( caret < 0 || caret > source.Length )
        {
            throw new ArgumentOutOfRangeException( nameof( caret ) );
        }
    }
}
