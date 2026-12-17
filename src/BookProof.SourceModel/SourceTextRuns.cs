using Vipl.BookProof.SourceModel.Localization;

namespace Vipl.BookProof.SourceModel;

public sealed record SourceTextRun( int Start, int End, SourceElement[] Ancestors )
{
    public bool Supported => Ancestors.Any( element => element is { Local: HtmlTags.Body, Namespace: XmlNamespaces.Xhtml } ) &&
        Ancestors.Where( element => element.InBody ).All( element => element.Namespace == XmlNamespaces.Xhtml && HtmlGrammar.DesignSupportedElements.Contains( element.Local ) );
}

/// <summary>Exact lexical text spans and legal character boundaries shared by formatting and paste.</summary>
public static class SourceTextRuns
{
    public static ( int Start, int End ) Bounds( string source, int anchor, int active )
    {
        var start = Math.Min( anchor, active );
        var end = Math.Max( anchor, active );
        CheckBoundary( source, start );
        CheckBoundary( source, end );
        return ( start, end );
    }

    public static List<SourceTextRun> Read( string source, int start, int end, CancellationToken ct )
        => Read( source, new SourceSpan( start, end - start ), ct );

    public static List<SourceTextRun> Scan( string source, CancellationToken ct ) => Read( source, null, ct );

    private static List<SourceTextRun> Read( string source, SourceSpan? selection, CancellationToken ct )
    {
        var elements = SourceXml.Read( source, ct ).ToDictionary( element => element.Start );
        var ancestors = new List<SourceElement>();
        var runs = new List<SourceTextRun>();
        for ( var offset = 0; offset < source.Length; )
        {
            ct.ThrowIfCancellationRequested();
            if ( source[ offset ] != '<' )
            {
                var next = source.IndexOf( '<', offset );
                next = next < 0 ? source.Length : next;
                runs.Add( new( offset, next, [ .. ancestors ] ) );
                offset = next;
                continue;
            }
            var finish = SourceXml.TagEnd( source, offset );
            if ( selection is not null && ( selection.Offset > offset && selection.Offset < finish ||
                selection.Offset + selection.Length > offset && selection.Offset + selection.Length < finish ||
                source.AsSpan( offset ).StartsWith( XmlSyntax.CDataStart ) && offset < selection.Offset + selection.Length && finish > selection.Offset ) )
            {
                throw new InvalidDataException( SourceModelErrors.InlineFormattingRequiresBodyText );
            }
            if ( elements.TryGetValue( offset, out var element ) && !element.Empty )
            {
                ancestors.Add( element );
            }
            else if ( source.AsSpan( offset ).StartsWith( "</" ) )
            {
                ancestors.RemoveAt( ancestors.Count - 1 );
            }
            offset = finish;
        }
        return runs;
    }

    public static void CheckBoundary( string source, int offset )
    {
        if ( SourceText.SplitsSurrogate( source, offset ) )
        {
            throw new InvalidDataException( SourceModelErrors.TheSelectionSplitsAUnicodeCharacter );
        }
        if ( SplitsEntity( source, offset ) )
        {
            throw new InvalidDataException( SourceModelErrors.InlineFormattingSplitsAnEntity );
        }
    }

    /// <summary>Whether the offset lies inside a character reference such as <c>&amp;amp;</c>.</summary>
    public static bool SplitsEntity( string source, int offset )
    {
        var ampersand = source.LastIndexOf( '&', Math.Max( 0, offset - 1 ) );
        return ampersand >= 0 && source.IndexOf( ';', ampersand ) is var semicolon && semicolon >= offset;
    }
}
