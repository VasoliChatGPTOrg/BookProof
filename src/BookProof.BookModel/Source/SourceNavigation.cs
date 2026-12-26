using AngleSharp.Html.Parser;
using Vipl.BookProof.BookModel.Localization;

namespace Vipl.BookProof.BookModel;

public sealed record SourceSpan( int Offset, int Length );

public sealed record SourceLinePosition( int Offset, int Line, int Column );

public sealed record LocalSourceTarget( string Path, string? Fragment );

/// <summary>Read-only navigation against exact UTF-16 source. References never become filesystem or network requests.</summary>
public static class SourceNavigation
{
    public static SourceLinePosition AtLine( string source, int line, int column = 1 )
    {
        var lines = SourceText.LineStarts( source );
        if ( line < 1 || line > lines.Length )
        {
            throw new InvalidDataException( BookModelErrors.ChooseALineWithinTheCurrentSource );
        }

        var start = lines[ line - 1 ];
        var end = SourceText.LineEnd( source, lines, line - 1 );

        if ( column < 1 || column > end - start + 1 )
        {
            throw new InvalidDataException( BookModelErrors.ChooseAColumnWithinTheSelectedSourceLine );
        }

        var offset = start + column - 1;
        if ( offset > start && SourceText.SplitsSurrogate( source, offset ) )
        {
            offset --;
        }

        return new( offset, line, offset - start + 1 );
    }

    public static LocalSourceTarget Resolve( Book book, string from, string reference )
        => Resolve( book.Resources.Keys.ToImmutableHashSet( StringComparer.Ordinal ), from, reference );

    /// <summary>Whether a reference names no file of the book, as a web address does, or data that is written into the reference itself.</summary>
    public static bool IsExternal( string reference ) => reference.StartsWith( "//", StringComparison.Ordinal ) || Uri.TryCreate( reference, UriKind.Absolute, out _ );

    public static bool DeclaresBase( SourceElement element ) => element.Attribute( "base", XmlNamespaces.Xml ) is not null ||
        element.Local == HtmlTags.Base && element.Attributes.Any( attribute => attribute.Name == MarkupAttributes.Href );

    public static LocalSourceTarget Resolve( IReadOnlySet<string> paths, string from, string reference )
    {
        if ( reference.Length == 0 || reference != reference.Trim() )
        {
            throw new InvalidDataException( BookModelErrors.UseAnExplicitLocalReferenceWithoutLeadingOrTrailing );
        }

        if ( IsExternal( reference ) )
        {
            throw new InvalidDataException( BookModelErrors.OnlyReferencesToResourcesInThisLoadedBookCan );
        }

        var target = ResolveLocal( from, reference );
        return paths.Contains( target.Path )
            ? target
            : throw new InvalidDataException( ErrorText.Format( BookModelErrors.ReferenceTargetIsNotAResourceInThisLoaded, target.Path ) );
    }

    /// <summary>Resolve a local URI before checking membership in a book or a transform's narrower document scope.</summary>
    public static LocalSourceTarget ResolveLocal( string from, string reference )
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
            throw new InvalidDataException( matches.Count == 0 ? ErrorText.Format( BookModelErrors.TheFragmentIDIsMissingInTheCurrentTarget, id ) : ErrorText.Format( BookModelErrors.TheFragmentIDIsAmbiguousInTheCurrentTarget, id ) );
        }

        var start = matches[ 0 ];
        return new( start, SourceXml.TagEnd( source, start ) - start );
    }
}
