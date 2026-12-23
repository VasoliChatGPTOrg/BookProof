namespace Vipl.BookProof.EpubNavigation;

/// <summary>What a broken reference names that the book does not hold.</summary>
public enum BrokenReference
{
    File, Element
}

/// <summary>
/// A reference in a file of the book, at its value in the source. <paramref name="Target"/> is the file that it leads to, or that a broken one
/// names.
/// </summary>
public sealed record FileReference( string From, int Start, int Length, string Value, string Target, string? ElementId, BrokenReference? Broken );

/// <summary>
/// The references between the files of a book as they were read at one moment (#463), with the broken ones: to a file that the book does not
/// hold, or to an element that its file does not have. The package names every file of the book by itself, so its own references are left out.
/// So are links to the web and links inside one file that work.
/// </summary>
public sealed class BookReferences
{
    /// <summary>What one file names and holds. The next reading takes it over while the text of the file stays the same.</summary>
    private sealed record FileContent( string Source, bool Css, ImmutableHashSet<string>? Ids, ImmutableArray<FileReference> References );

    private readonly ImmutableDictionary<string, FileContent> _files;

    private BookReferences( ImmutableDictionary<string, FileContent> files, ImmutableArray<FileReference> all ) => ( _files, All ) = ( files, all );

    public ImmutableArray<FileReference> All { get; }

    public static BookReferences Read( Book book, BookReferences? previous = null, CancellationToken ct = default )
    {
        ArgumentNullException.ThrowIfNull( book );
        var files = ImmutableDictionary.CreateBuilder<string, FileContent>( StringComparer.Ordinal );
        var paths = book.Resources.Keys
            .Where( path => path != book.PackagePath && !path.StartsWith( EpubFormat.ContainerDirectory, StringComparison.Ordinal ) )
            .Order( StringComparer.Ordinal )
            .ToArray();
        foreach ( var path in paths )
        {
            ct.ThrowIfCancellationRequested();
            if ( BookFiles.Text( book, path ) is var ( source, css ) )
            {
                files.Add( path, previous?._files.GetValueOrDefault( path ) is { } known && known.Source == source && known.Css == css ? known : Read( path, source, css, ct ) );
            }
        }

        return new( files.ToImmutable(),
            [ .. paths
                .SelectMany( path => files.GetValueOrDefault( path )?.References ?? [] )
                .Select( Checked )
                .Where( reference => reference.Broken is not null || reference.Target != reference.From ) ] );

        FileReference Checked( FileReference reference ) => reference with
        {
            Broken = !book.Resources.ContainsKey( reference.Target ) ? BrokenReference.File
                : reference.ElementId is { } id && files.GetValueOrDefault( reference.Target )?.Ids?.Contains( id ) == false ? BrokenReference.Element
                : null
        };
    }

    /// <summary>A file that is not well-formed names nothing here, and nothing is said about the elements that others look for in it.</summary>
    private static FileContent Read( string path, string source, bool css, CancellationToken ct )
    {
        var elements = css ? [] : SourceXml.ReadWellFormed( source, ct );
        return new( source,
            css,
            elements.Length == 0 ? null : [ .. elements.Select( element => element.Id ).OfType<string>() ],
            [ .. ( css ? BookFiles.CssValues( source ) : BookFiles.XmlValues( elements ) )
                .Where( value => value.Value.Length > 0 && !SourceNavigation.IsExternal( value.Value ) )
                .Select( value => Named( path, value.Start, value.Length, value.Value ) ) ] );
    }

    /// <summary>What a reference names, before the book is asked for it. A fragment such as <c>xywh=0,0,10,10</c> or <c>epubcfi(/2)</c> names no element.</summary>
    private static FileReference Named( string from, int start, int length, string value )
    {
        try
        {
            var ( path, fragment ) = SourceNavigation.ResolveLocal( from, value );
            return new( from, start, length, value, path, fragment?.AsSpan().ContainsAny( '=', '(' ) == true ? null : fragment, null );
        }
        catch ( InvalidDataException )
        {
            return new( from, start, length, value, value, null, null );
        }
    }
}
