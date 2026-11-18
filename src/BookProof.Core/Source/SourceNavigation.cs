using AngleSharp.Html.Parser;

namespace BookProof.Core;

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
            throw new InvalidDataException( "Choose a line within the current source." );
        }

        var start = lines[ line - 1 ];
        var end = line < lines.Length ? lines[ line ] : source.Length;
        while ( end > start && source[ end - 1 ] is '\r' or '\n' )
        {
            end --;
        }

        if ( column < 1 || column > end - start + 1 )
        {
            throw new InvalidDataException( "Choose a column within the selected source line." );
        }

        var offset = start + column - 1;
        if ( offset > start && offset < source.Length && char.IsHighSurrogate( source[ offset - 1 ] ) && char.IsLowSurrogate( source[ offset ] ) )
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
        return result ?? throw new InvalidDataException( "Place the caret inside an XML element or tag." );
        void Choose( SourceTagTarget target, int candidatePriority, int candidateSize )
        {
            if ( candidatePriority < priority || candidatePriority == priority && candidateSize < size )
            {
                result = target;
                priority = candidatePriority;
                size = candidateSize;
            }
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
            hasBase |= element.Attribute( "base", SourceXml.Xml ) is not null || element.Local == "base" && element.Attributes.Any( attribute => attribute.Name == "href" );
            foreach ( var attribute in element.Attributes.Where( attribute => attribute.Local is "href" or "src" or "poster" or "data" ) )
            {
                if ( caret >= attribute.ValueStart && caret <= attribute.ValueStart + attribute.ValueLength )
                {
                    found = new( attribute.Value, new( attribute.ValueStart, attribute.ValueLength ), attribute.Name );
                }
            }
        }
        if ( found is null )
        {
            throw new InvalidDataException( "Place the caret inside a complete href, src, poster or data attribute value." );
        }

        if ( hasBase )
        {
            throw new InvalidDataException( "This source declares a base URI. Use Book to navigate its resources; relative resolution is not assumed." );
        }

        return found;
    }

    public static LocalSourceTarget Resolve( Book book, string from, string reference )
    {
        if ( reference.Length == 0 || reference != reference.Trim() )
        {
            throw new InvalidDataException( "Use an explicit local reference without leading or trailing whitespace." );
        }

        if ( reference.StartsWith( "//", StringComparison.Ordinal ) || Uri.TryCreate( reference, UriKind.Absolute, out _ ) )
        {
            throw new InvalidDataException( "Only references to resources in this loaded book can be opened here." );
        }

        var parts = reference.Split( '#', 2 );
        var raw = parts[ 0 ].Split( '?', 2 )[ 0 ];
        var path = raw.Length == 0 ? from : Book.ResolvePath( from, parts[ 0 ] );
        if ( !book.Resources.ContainsKey( path ) )
        {
            throw new InvalidDataException( "Reference target is not a resource in this loaded book: " + path );
        }

        var fragment = parts.Length == 2 && parts[ 1 ].Length > 0 ? Uri.UnescapeDataString( parts[ 1 ] ) : null;
        return new( path, fragment );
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
            throw new InvalidDataException( matches.Count == 0 ? "The fragment ID is missing in the current target source: " + id : "The fragment ID is ambiguous in the current target source: " + id );
        }

        var start = matches[ 0 ];
        return new( start, SourceFormatting.TagEnd( source, start ) - start );
    }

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
            hasBase |= element.LocalName == "base" && element.HasAttribute( "href" ) || element.HasAttribute( "xml:base" );
            if ( element.SourceReference?.Position.Index is not { } opening || opening < 0 || opening >= source.Length || source[ opening ] != '<' )
                continue;
            var end = SourceFormatting.TagEnd( source, opening );
            if ( caret < opening || caret > end )
                continue;
            var names = new HashSet<string>( StringComparer.OrdinalIgnoreCase );
            var duplicate = new HashSet<string>( StringComparer.OrdinalIgnoreCase );
            SourceReference? candidate = null;
            var index = opening + 1;
            while ( index < end && !char.IsWhiteSpace( source[ index ] ) && source[ index ] is not ( '>' or '/' ) )
            {
                index ++;
            }

            while ( index < end )
            {
                while ( index < end && char.IsWhiteSpace( source[ index ] ) )
                {
                    index ++;
                }

                if ( index >= end || source[ index ] is '>' or '/' )
                    break;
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
                if ( !names.Add( name ) )
                {
                    duplicate.Add( name );
                }

                while ( index < end && char.IsWhiteSpace( source[ index ] ) )
                {
                    index ++;
                }

                if ( index >= end || source[ index ] != '=' )
                    continue;
                index ++;
                while ( index < end && char.IsWhiteSpace( source[ index ] ) )
                {
                    index ++;
                }

                var quote = index < end && source[ index ] is '\'' or '"' ? source[ index ++ ] : '\0';
                var start = index;
                while ( index < end && ( quote != '\0' ? source[ index ] != quote : !char.IsWhiteSpace( source[ index ] ) && source[ index ] != '>' ) )
                {
                    index ++;
                }

                var finish = index;
                if ( quote != '\0' && index < end )
                {
                    index ++;
                }

                if ( caret >= start && caret <= finish && name.Split( ':' ).Last().ToLowerInvariant() is "href" or "src" or "poster" or "data" )
                {
                    candidate = new( element.GetAttribute( name.ToLowerInvariant() ) ?? element.GetAttribute( name ) ?? System.Net.WebUtility.HtmlDecode( source[ start .. finish ] ),
                        new( start, finish - start ),
                        name );
                }
            }
            if ( candidate is not null )
            {
                if ( duplicate.Contains( candidate.Kind ) )
                {
                    throw new InvalidDataException( "The reference attribute is duplicated; use an unambiguous reference." );
                }

                found = candidate;
            }
        }
        if ( found is null )
        {
            throw new InvalidDataException( "Place the caret inside a complete local resource reference value." );
        }

        if ( hasBase )
        {
            throw new InvalidDataException( "This source declares a base URI. Use Book to navigate its resources; relative resolution is not assumed." );
        }

        return found;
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
            var import = source[ index ] == '@' && source.AsSpan( index ).StartsWith( "@import", StringComparison.OrdinalIgnoreCase ) && index + 7 < source.Length && char.IsWhiteSpace( source[ index + 7 ] );
            var url = ( index == 0 || !NameChar( source[ index - 1 ] ) ) && source.AsSpan( index ).StartsWith( "url(", StringComparison.OrdinalIgnoreCase );
            if ( !import && !url )
            {
                index ++;
                continue;
            }
            index += import ? 7 : 4;
            while ( index < source.Length && char.IsWhiteSpace( source[ index ] ) )
            {
                index ++;
            }

            if ( import && ( index >= source.Length || source[ index ] is not ( '\'' or '"' ) ) )
                continue;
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

            if ( !import )
            {
                while ( index < source.Length && char.IsWhiteSpace( source[ index ] ) )
                {
                    index ++;
                }

                complete &= index < source.Length && source[ index ] == ')';
                if ( complete )
                {
                    index ++;
                }
            }
            if ( caret >= start && caret <= end && complete )
            {
                if ( escaped )
                {
                    throw new InvalidDataException( "CSS-escaped URLs require explicit resource navigation in Book." );
                }

                return new( source[ start .. end ], new( start, end - start ), import ? "CSS import" : "CSS URL" );
            }
        }
        throw new InvalidDataException( "Place the caret inside a complete CSS url(...) or quoted @import reference." );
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
