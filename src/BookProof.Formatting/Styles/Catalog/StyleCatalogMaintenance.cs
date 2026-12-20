using Vipl.BookProof.StyleEngine.Localization;

namespace Vipl.BookProof.Formatting;

/// <summary>Owned user styles that nothing in the book references, and the resources whose references are uncertain.</summary>
public sealed record UnusedStyles( ImmutableArray<NamedStyle> Styles, ImmutableArray<string> UncertainResources );

/// <summary>
/// Maintenance of the book's style catalog: renaming a style, deleting an unused user style and finding and removing
/// the user styles nothing references. The named-styles stylesheet itself stays with <see cref="BookStyles"/>.
/// </summary>
public static class StyleCatalogMaintenance
{
    /// <summary>Removes an unused owned user style. Existing consumers must be reassigned explicitly first.</summary>
    public static void Delete( Book book, string id )
    {
        var style = BookStyles.SavedCatalog( book ).FirstOrDefault( style => style.Id == id );
        if ( style is null || !BookStyles.IsUserStyle( style ) )
        {
            throw new BookOperationRefusedException( FormattingText.OnlyUnusedUserStylesCanBeDeleted );
        }

        var usage = book.ReadClassUsage( CancellationToken.None );
        if ( !usage.UncertainResources.IsEmpty )
        {
            throw new BookOperationRefusedException( FormattingText.StyleUsageCannotBeVerified );
        }

        if ( usage.Counts.ContainsKey( style.ClassName ) )
        {
            throw new BookOperationRefusedException( FormattingText.StyleIsStillUsed );
        }

        BookStyles.RemoveDefinitions( book, [ id ] );
    }

    /// <summary>
    /// Gives a named style a new display name while its identity, class and selector stay the same, so no reference in the
    /// book changes. Names must stay unique, and classes of the book's own stylesheets are renamed in their source.
    /// </summary>
    public static NamedStyle Rename( Book book, string id, string name )
    {
        var catalog = BookStyles.Catalog( book );
        var style = catalog.FirstOrDefault( entry => entry.Id == id ) ?? throw new BookOperationRefusedException( StyleEngineErrors.TheNamedStyleNoLongerExists );
        if ( BookStyles.IsBookClassStyle( style ) )
        {
            throw new BookOperationRefusedException( ControlsText.Format( FormattingText.BookClassStylesCannotBeRenamed, style.ClassName ) );
        }

        var trimmed = name.Trim();
        BookStyles.RequireUniqueName( catalog, id, trimmed );
        var renamed = BookStyles.Validate( style with
        {
            Name = trimmed
        } );
        BookStyles.Save( book, renamed );
        return renamed;
    }

    /// <summary>
    /// The owned user styles that no XHTML, inline SVG or embedded stylesheet of the book references, and the resources
    /// whose references could not be read, which may still use them.
    /// </summary>
    public static UnusedStyles FindUnused( Book book )
    {
        var usage = book.ReadClassUsage( CancellationToken.None );
        var unused = BookStyles.SavedCatalog( book )
            .Where( style => BookStyles.IsUserStyle( style ) && !CharacterStyles.Owns( style ) && !usage.Counts.ContainsKey( style.ClassName ) );
        return new( [ .. unused ], usage.UncertainResources );
    }

    /// <summary>
    /// Removes the approved unused styles in one catalog write after finding the unused styles again. Uncertain references
    /// refuse the removal unless the caller accepted them explicitly.
    /// </summary>
    public static void RemoveUnused( Book book, IReadOnlyCollection<string> ids, bool acceptUncertain )
    {
        var current = FindUnused( book );
        if ( !current.UncertainResources.IsEmpty && !acceptUncertain )
        {
            throw new BookOperationRefusedException( FormattingText.StyleUsageCannotBeVerified );
        }

        if ( ids.Count == 0 || ids.Any( id => current.Styles.All( style => style.Id != id ) ) )
        {
            throw new BookOperationRefusedException( FormattingText.OnlyUnusedUserStylesCanBeDeleted );
        }

        BookStyles.RemoveDefinitions( book, ids );
    }
}
