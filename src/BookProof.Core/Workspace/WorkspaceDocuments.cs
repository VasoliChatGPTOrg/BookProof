namespace BookProof.Core;

public sealed partial class WorkspaceState
{
    public IReadOnlyList<string> OpenDocumentPathsFor( BookSide side, Book book )
    {
        var html = book.AllDocuments.Select( document => document.Path ).ToHashSet( StringComparer.Ordinal );
        bool Available( string? path ) => path is not null && book.Resources.ContainsKey( path ) && ( html.Contains( path ) || IsTextResource( book, path ) );
        var paths = ( OpenDocuments.GetValueOrDefault( side ) ?? book.Documents.Select( document => document.Path ).ToList() )
            .Where( Available )
            .Distinct( StringComparer.Ordinal )
            .ToList();
        var active = side == ActiveSide ? ActivePath : ActiveResources.GetValueOrDefault( side );
        if ( Available( active ) && !paths.Contains( active!, StringComparer.Ordinal ) )
        {
            paths.Add( active! );
        }

        OpenDocuments[ side ] = paths;
        return paths;
    }

    /// <summary>Follows a renamed resource in the open documents, the active and reading resources, its view state and bookmarks.</summary>
    public void RenameResource( BookSide side, string from, string to )
    {
        if ( OpenDocuments.GetValueOrDefault( side ) is { } open && open.IndexOf( from ) is var index and >= 0 )
        {
            open[ index ] = to;
        }

        foreach ( var resources in new[] { ActiveResources, ReadingResources, CodeReadingResources, DesignReadingResources } )
        {
            if ( resources.GetValueOrDefault( side ) == from )
            {
                resources[ side ] = to;
            }
        }

        if ( side == ActiveSide && ActivePath == from )
        {
            ActivePath = to;
        }

        if ( Documents.Remove( ViewKey( side, from ), out var view ) )
        {
            Documents[ ViewKey( side, to ) ] = view;
        }

        BookBookmarks.Rename( Bookmarks, side, from, to );
    }

    private static string ViewKey( BookSide side, string path ) => $"{side}:{path}";

    public bool CloseOpenDocument( Book book, DocumentLocation location )
    {
        var ( side, path ) = ( location.Side, location.Path );
        OpenDocumentPathsFor( side, book );
        var paths = OpenDocuments[ side ];
        var index = paths.IndexOf( path );
        if ( index < 0 )
            return false;

        paths.RemoveAt( index );
        foreach ( var resources in new[] { ActiveResources, ReadingResources, CodeReadingResources, DesignReadingResources } )
        {
            if ( resources.GetValueOrDefault( side ) == path )
            {
                resources.Remove( side );
            }
        }
        if ( side == ActiveSide && ActivePath == path )
        {
            ActivePath = paths.Count == 0 ? null : paths[ Math.Min( index, paths.Count - 1 ) ];
        }
        if ( side == ActiveSide && ActivePath is { } next )
        {
            ActiveResources[ side ] = next;
        }

        return true;
    }

    /// <summary>Compare reads one book across its spine; an explicitly opened non-content resource keeps its own Code view.</summary>
    public BookViewScope ScopeFor( BookSide side, Book book ) => Mode == WorkMode.Compare && book.FindDocument( ResourceFor( side, book ) ) is not null
        ? BookViewScope.EntireEpub : Scope;

    public string? ResourceFor( BookSide side, Book book )
    {
        bool Available( string? candidate ) => Scope == BookViewScope.EntireEpub ? book.FindDocument( candidate ) is not null : IsTextResource( book, candidate );
        if ( OpenDocuments.GetValueOrDefault( side ) is { Count: 0 } && ( side != ActiveSide || !Available( ActivePath ) ) )
        {
            ActiveResources.Remove( side );
            if ( side == ActiveSide )
            {
                ActivePath = null;
            }

            return null;
        }
        var path = side == ActiveSide && Available( ActivePath ) ? ActivePath :
            ActiveResources.TryGetValue( side, out var saved ) && Available( saved ) ? saved :
            OpenDocuments.GetValueOrDefault( side )?.FirstOrDefault( Available ) ?? ( Available( ActivePath ) ? ActivePath : book.Documents.FirstOrDefault()?.Path );
        if ( path is not null )
        {
            ActiveResources[ side ] = path;
            if ( side == ActiveSide )
            {
                ActivePath = path;
            }
        }
        return path;
    }

    public static bool IsTextResource( Book book, string? path ) => path is not null && book.Resources.ContainsKey( path ) &&
        ( book.FindDocument( path ) is not null || Path.GetExtension( path ).ToLowerInvariant() is var extension && ( extension is EpubFormat.CssExtension or EpubFormat.SvgExtension || EpubFormat.IsPackageDocument( extension ) ) ||
          book.FindResource( path )?.IsText == true );
}
