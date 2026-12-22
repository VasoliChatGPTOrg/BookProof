using System.Text.RegularExpressions;

namespace Vipl.BookProof.EpubNavigation;

/// <summary>What a broken reference names that the book does not hold.</summary>
public enum BrokenReference
{
    File, Element
}

/// <summary>
/// A reference in a file of the book at its value in the source (#463). <paramref name="Target"/> is the file that it leads to, or that a broken one
/// names.
/// </summary>
public sealed record FileReference( string From, int Start, int Length, string Value, string Target, string? ElementId, BrokenReference? Broken );

public static partial class BookFiles
{
    [ GeneratedRegex( """url\(\s*(?<quote>['"]?)(?<value>[^'"\)]+)\k<quote>\s*\)""" ) ]
    private static partial Regex CssUrl();

    [ GeneratedRegex( """@import\s+(?<quote>['"])(?<value>[^'"]+)\k<quote>""" ) ]
    private static partial Regex CssImport();

    /// <summary>A reference in one text resource to another resource, located at its value in the source.</summary>
    private sealed record ResourceReference( string From, int Start, int Length, string Target, string Suffix, bool Css );

    /// <summary>
    /// The references between the files of the book, and the broken ones: to a file that the book does not hold, or to an element that its file does
    /// not have. The package names every file of the book by itself, so its own references are left out. So are links to the web and links inside
    /// one file that work.
    /// </summary>
    public static ImmutableArray<FileReference> ReadReferences( Book book, CancellationToken ct = default )
    {
        ArgumentNullException.ThrowIfNull( book );
        var ids = new Dictionary<string, HashSet<string>>( StringComparer.Ordinal );
        var references = new List<FileReference>();
        foreach ( var path in book.Resources.Keys.Where( path => path != book.PackagePath && !path.StartsWith( EpubFormat.ContainerDirectory, StringComparison.Ordinal ) ) )
        {
            if ( Values( book, path, ct ) is not var ( _, elements, values ) )
                continue;

            if ( elements.Length > 0 )
            {
                ids.Add( path, elements.Select( element => element.Id ).OfType<string>().ToHashSet( StringComparer.Ordinal ) );
            }

            references.AddRange( values
                .Where( value => value.Value.Length > 0 && !SourceNavigation.IsExternal( value.Value ) )
                .Select( value => Named( path, value.Start, value.Length, value.Value ) ) );
        }

        return [ .. references.Select( Checked ).Where( reference => reference.Broken is not null || reference.Target != reference.From ) ];

        FileReference Checked( FileReference reference ) => reference with
        {
            Broken = !book.Resources.ContainsKey( reference.Target ) ? BrokenReference.File
                : reference.ElementId is { } id && ids.TryGetValue( reference.Target, out var known ) && !known.Contains( id ) ? BrokenReference.Element
                : null
        };
    }

    /// <summary>What a reference names, before the book is asked whether it is there.</summary>
    private static FileReference Named( string from, int start, int length, string value )
    {
        try
        {
            var ( path, fragment ) = SourceNavigation.ResolveLocal( from, value );
            return new( from, start, length, value, path, fragment, null );
        }
        catch ( InvalidDataException )
        {
            return new( from, start, length, value, value, null, null );
        }
    }

    private static string? FragmentId( string suffix ) => suffix.StartsWith( '#' ) ? Uri.UnescapeDataString( suffix[ 1 .. ] ) : null;

    /// <summary>The link from <paramref name="from"/> to <paramref name="to"/>, which names the file itself when both are the same.</summary>
    private static string Link( string from, string to ) => SourceNavigation.Relative( from, to ) is { Length: > 0 } relative ? relative : Path.GetFileName( to );

    /// <summary>Every reference in the book's text resources, or only in <paramref name="only"/>, to another resource.</summary>
    private static IEnumerable<ResourceReference> References( Book book, string? only = null )
    {
        var paths = book.Resources.Keys.ToImmutableHashSet( StringComparer.Ordinal );
        foreach ( var path in only is null ? book.Resources.Keys.ToArray() : [ only ] )
        {
            if ( Values( book, path ) is not var ( css, _, values ) )
                continue;

            foreach ( var ( start, length, value ) in values )
            {
                if ( Resolve( paths, path, value ) is { } resolved )
                {
                    yield return new( path, start, length, resolved.Target, resolved.Suffix, css );
                }
            }
        }
    }

    private static bool IsReference( SourceAttribute attribute ) => HtmlGrammar.ResourceReferenceAttributes.Contains( attribute.Local ) && attribute.Namespace is "" or XmlNamespaces.Xlink;

    /// <summary>The values that refer to something in a text file, with the elements of an XML file; null for a file without text.</summary>
    private static ( bool Css, SourceElement[] Elements, IEnumerable<( int Start, int Length, string Value )> Values )? Values( Book book, string path, CancellationToken ct = default )
    {
        ct.ThrowIfCancellationRequested();
        if ( book.FindResource( path ) is not { IsText: true } resource )
            return null;

        var source = book.GetResourceSource( path );
        if ( resource.MediaType == EpubFormat.Css )
            return ( true, [], CssValues( source ) );
        var elements = SourceXml.ReadWellFormed( source, ct );
        return ( false, elements, elements
            .SelectMany( element => element.Attributes )
            .Where( IsReference )
            .Select( attribute => ( attribute.ValueStart, attribute.ValueLength, attribute.Value ) ) );
    }

    private static IEnumerable<( int Start, int Length, string Value )> CssValues( string source ) => CssUrl().Matches( source )
        .Concat( CssImport().Matches( source ) )
        .Select( match => match.Groups[ "value" ] )
        .Select( value => ( value.Index, value.Length, value.Value.Trim() ) );

    /// <summary>The resource a reference leads to and the query or fragment after its path; null for fragment-only, remote or missing targets.</summary>
    private static ( string Target, string Suffix )? Resolve( IReadOnlySet<string> paths, string from, string value )
    {
        var cut = value.IndexOfAny( [ '#', '?' ] );
        if ( cut == 0 || value.Length == 0 )
            return null;
        try
        {
            return ( SourceNavigation.Resolve( paths, from, value ).Path, cut < 0 ? "" : value[ cut .. ] );
        }
        catch ( InvalidDataException )
        {
            return null;
        }
    }
}
