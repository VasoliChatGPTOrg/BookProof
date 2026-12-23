namespace Vipl.BookProof.References;

/// <summary>Which citations an unlink removes: those at the selection, those of the active document or all of the book's.</summary>
public enum CitationUnlinkScope
{
    Selection, Document, Book
}

/// <summary>
/// Removes citation management associations only. The book's citation text, bibliography, notes, IDs and the library's records stay as
/// they are, so unlinking works offline and Undo restores the associations exactly.
/// </summary>
public static class CitationUnlinking
{
    /// <summary>
    /// The occurrences in a scope. A selection includes every occurrence whose anchored element overlaps it or holds the caret; a
    /// document includes those anchored in it, wherever their saved anchor now resolves.
    /// </summary>
    public static ImmutableArray<CitationOccurrence> Select( CitationLibrary library, Book revision, CitationUnlinkScope scope, string path, string source,
        int anchor, int active, CancellationToken ct = default )
    {
        ct.ThrowIfCancellationRequested();
        if ( scope == CitationUnlinkScope.Book )
            return library.Occurrences;
        if ( scope is not ( CitationUnlinkScope.Document or CitationUnlinkScope.Selection ) )
            return [];

        var selection = scope == CitationUnlinkScope.Selection ? new CitationAnchorSelection( source, anchor, active, ct ) : null;
        return [ .. CitationTargets.InDocument( library, revision, path, selection, ct ).Select( target => target.Occurrence ) ];
    }

    /// <summary>Lists all available scopes in priority order, resolving each citation only once.</summary>
    internal static Dictionary<CitationUnlinkScope, ImmutableArray<CitationOccurrence>> Choices( CitationLibrary library, Book revision, CitationSourceRange? input, CancellationToken ct )
    {
        ct.ThrowIfCancellationRequested();
        if ( input is null )
        {
            return new()
            {
                [ CitationUnlinkScope.Book ] = library.Occurrences
            };
        }

        var selection = new CitationAnchorSelection( input.Text, input.Anchor, input.Active, ct );
        var selected = ImmutableArray.CreateBuilder<CitationOccurrence>();
        var document = ImmutableArray.CreateBuilder<CitationOccurrence>();
        foreach ( var target in CitationTargets.InDocument( library, revision, input.Buffer.Path, null, ct ) )
        {
            document.Add( target.Occurrence );
            if ( target.Overlaps( selection ) )
            {
                selected.Add( target.Occurrence );
            }
        }

        ct.ThrowIfCancellationRequested();
        return new()
        {
            [ CitationUnlinkScope.Selection ] = selected.ToImmutable(),
            [ CitationUnlinkScope.Document ] = document.ToImmutable(),
            [ CitationUnlinkScope.Book ] = library.Occurrences
        };
    }

    /// <summary>The library without the chosen occurrences; every record and every other occurrence stays.</summary>
    public static CitationLibrary Without( CitationLibrary library, IReadOnlyCollection<CitationOccurrence> occurrences )
    {
        var removed = occurrences.Select( occurrence => occurrence.Id ).ToHashSet();
        return library with
        {
            Occurrences = [ .. library.Occurrences.Where( occurrence => !removed.Contains( occurrence.Id ) ) ]
        };
    }
}
