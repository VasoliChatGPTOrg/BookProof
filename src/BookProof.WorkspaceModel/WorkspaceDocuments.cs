namespace Vipl.BookProof.WorkspaceModel;

public sealed partial class WorkspaceState
{
    public IReadOnlyList<string> OpenDocumentPathsFor( BookSide side, Book book )
    {
        var html = book.AllDocuments.Select( document => document.Path ).ToHashSet( StringComparer.Ordinal );
        var paths = ( OpenDocuments.GetValueOrDefault( side ) ?? [ .. book.Documents.Select( document => document.Path ) ] )
            .Where( Available )
            .Distinct( StringComparer.Ordinal )
            .ToList();
        var active = side == ActiveSide ? ActivePath : ActiveResources.GetValueOrDefault( side );
        if ( Available( active ) && !paths.Contains( active!, StringComparer.Ordinal ) )
        {
            paths.Add( active! );
        }

        // Pinned documents lead the strip in the order they were pinned; a pin of a document that is no longer open goes.
        var pinned = ( PinnedDocuments.GetValueOrDefault( side ) ?? [] ).Where( path => paths.Contains( path, StringComparer.Ordinal ) ).Distinct( StringComparer.Ordinal ).ToList();
        PinnedDocuments[ side ] = pinned;
        paths = [ .. pinned, .. paths.Where( path => !pinned.Contains( path, StringComparer.Ordinal ) ) ];
        OpenDocuments[ side ] = paths;
        return paths;
        bool Available( string? path ) => path is not null && book.Resources.ContainsKey( path ) && ( html.Contains( path ) || IsTextResource( book, path ) );
    }

    public bool IsPinned( BookSide side, string path ) => PinnedDocuments.GetValueOrDefault( side )?.Contains( path, StringComparer.Ordinal ) == true;

    /// <summary>Pins an open document to the start of its strip or releases it; returns whether it is pinned now.</summary>
    public bool TogglePinned( Book book, DocumentLocation location )
    {
        if ( !OpenDocumentPathsFor( location.Side, book ).Contains( location.Path, StringComparer.Ordinal ) )
            return false;
        var pinned = PinnedDocuments[ location.Side ];
        var release = pinned.Remove( location.Path );
        if ( !release )
        {
            pinned.Add( location.Path );
        }

        OpenDocumentPathsFor( location.Side, book );
        return !release;
    }

    /// <summary>Follows a renamed resource in the open documents, the active and reading resources, its view state and bookmarks.</summary>
    public void RenameResource( BookSide side, string from, string to )
    {
        if ( OpenDocuments.GetValueOrDefault( side ) is { } open && open.IndexOf( from ) is var index and >= 0 )
        {
            open[ index ] = to;
        }
        if ( PinnedDocuments.GetValueOrDefault( side ) is { } pins && pins.IndexOf( from ) is var pin and >= 0 )
        {
            pins[ pin ] = to;
        }

        if ( SplitOf( side, from ) is { } split )
        {
            DocumentSplits[ DocumentSplits.IndexOf( split ) ] = split with
            {
                Path = to
            };
        }

        if ( FloatingDocument is { } floating && floating.Side == side && floating.Path == from )
        {
            FloatingDocument = floating with
            {
                Path = to
            };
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

        BookmarkStorage.Rename( Bookmarks, side, from, to );
        Annotations = ReadingAnnotations.Rename( Annotations, side, from, to );
        Ink = ReadingInk.Rename( Ink, side, from, to );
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
        PinnedDocuments.GetValueOrDefault( side )?.Remove( path );
        Unsplit( side, path );

        if ( FloatingDocument is { } floating && floating.Side == side && floating.Path == path )
        {
            FloatingDocument = null;
        }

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
    public BookViewScope ScopeFor( BookSide side, Book book ) => Mode == WorkMode.Compare && book.FindDocument( PeekResourceFor( side, book ) ) is not null
        ? BookViewScope.EntireEpub : Scope;

    /// <summary>
    /// The resource a side shows, resolved as <see cref="ResourceFor"/> resolves it but without remembering it, so availability
    /// checks and other readers never change the active document (TD-83/TD-82, #636/#635).
    /// </summary>
    public string? PeekResourceFor( BookSide side, Book book ) => ResolveResource( side, book ).Path;

    /// <summary>The resource a side shows, which becomes the side's remembered resource and, on the active side, the active path.</summary>
    public string? ResourceFor( BookSide side, Book book )
    {
        var ( path, closed ) = ResolveResource( side, book );
        if ( closed )
        {
            ActiveResources.Remove( side );
            if ( side == ActiveSide )
            {
                ActivePath = null;
            }

            return null;
        }
        if ( path is null )
            return null;
        ActiveResources[ side ] = path;
        if ( side == ActiveSide )
        {
            ActivePath = path;
        }

        return path;
    }

    /// <summary>The resource a side shows, or whether every document of the side is closed; nothing is written.</summary>
    private ( string? Path, bool Closed ) ResolveResource( BookSide side, Book book )
    {
        if ( OpenDocuments.GetValueOrDefault( side ) is { Count: 0 } && ( side != ActiveSide || !Available( ActivePath ) ) )
            return ( null, true );

        var path = side == ActiveSide && Available( ActivePath ) ? ActivePath :
            ActiveResources.TryGetValue( side, out var saved ) && Available( saved ) ? saved :
            OpenDocuments.GetValueOrDefault( side )?.FirstOrDefault( Available ) ?? ( Available( ActivePath ) ? ActivePath : book.Documents is [ var first, .. ] ? first.Path : null );
        return ( path, false );
        bool Available( string? candidate ) => Scope == BookViewScope.EntireEpub ? book.FindDocument( candidate ) is not null : IsTextResource( book, candidate );
    }

    public static bool IsTextResource( Book book, string? path ) => path is not null && book.Resources.ContainsKey( path ) &&
        ( book.FindDocument( path ) is not null || Path.GetExtension( path ).ToLowerInvariant() is var extension && ( extension is EpubFormat.CssExtension or EpubFormat.SvgExtension || EpubFormat.IsPackageDocument( extension ) ) ||
          book.FindResource( path )?.IsText == true );
}
