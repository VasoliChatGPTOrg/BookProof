namespace Vipl.BookProof.References;

/// <summary>
/// Finds cited passages and the generated bibliography in the committed revision. The editor may use the source offsets of a citation
/// only while its document still displays that revision and the same library.
/// </summary>
internal sealed class ReferenceUsageNavigation( Func<EditingSession?> currentSession )
{
    /// <summary>Opens the text of a citation where the revision has it now, or its element when the text is not written there as it reads.</summary>
    public async Task<string?> OpenAsync( Guid citation,
        Func<( string Path, int Offset, int Length ), Func<bool>, Task<bool>> showText,
        Func<DocumentLocation, Func<bool>, Task> showElement,
        CancellationToken ct = default )
    {
        ct.ThrowIfCancellationRequested();
        if ( CitationEditTarget.Capture( currentSession() ) is not { } target )
            return null;
        var ( session, book, library ) = target;
        var version = session.ChangeVersion;
        if ( await Task.Run( () => Locate( library, book, citation, ct ), ct ) is not var ( anchor, range ) || !Current() || !RangeUnchanged( session, book, anchor.Path, range ) )
            return Stale();
        if ( range is { } cited )
        {
            if ( !await showText( cited, Current ) )
                return Current() ? null : Stale();
        }
        else
        {
            await showElement( new( BookSide.Revision, anchor.Path, anchor.ElementId ), Current );
        }

        return Current() ? ReferenceUiText.Format( ReferenceUiText.ReferenceUsageOpened, anchor.Path ) : Stale();

        bool Current()
        {
            ct.ThrowIfCancellationRequested();
            return IsCurrent( target ) && session.ChangeVersion == version && ReferenceEquals( library, session.Project.Citations );
        }

        string? Stale() => ReferenceEquals( currentSession(), session ) ? ReferenceUiText.ReferenceUsageContextChanged : null;
    }

    /// <summary>Opens the generated bibliography. Its section is found by its ID, so a pending edit before it does not move the place.</summary>
    public async Task<string?> OpenBibliographyAsync( Func<DocumentLocation, Func<bool>, Task> showElement, CancellationToken ct = default )
    {
        if ( CitationEditTarget.Capture( currentSession() ) is not { } target )
            return null;
        var place = await Task.Run( () => BibliographyGeneration.PlaceIn( target.Revision, ct ), ct );
        if ( !IsCurrent( target ) )
            return null;
        if ( place is not var ( path, elementId ) )
            return ReferenceUiText.ReferenceUsageNoBibliography;

        await showElement( new( BookSide.Revision, path, elementId ), () => IsCurrent( target ) );
        return IsCurrent( target ) ? ReferenceUiText.Format( ReferenceUiText.ReferenceUsageBibliographyOpened, path ) : null;
    }

    private bool IsCurrent( CitationEditTarget target ) => ReferenceEquals( currentSession(), target.Session ) && target.IsCurrent;

    /// <summary>Where the cited text is now; null when the library has no such citation or the book does not hold its text any more.</summary>
    private static ( CitationAnchor Anchor, ( string Path, int Offset, int Length )? Range )? Locate( CitationLibrary library, Book book, Guid citation, CancellationToken ct )
    {
        if ( library.Occurrences.FirstOrDefault( occurrence => occurrence.Id == citation )?.Anchor is not { } saved ||
            CitationAnchors.Resolve( book, saved ) is not { Status: CitationAnchorStatus.Resolved, Path: { } path, Start: { } start } )
            return null;

        var anchor = saved with
        {
            Path = path,
            Start = start
        };
        return ( anchor, CitationAnchors.SourceRange( book, anchor, ct ) );
    }

    /// <summary>
    /// A draft may already have existed when the place was listed. Edits after the citation
    /// leave the source range intact. Never apply saved offsets to a rewritten prefix.
    /// </summary>
    private static bool RangeUnchanged( EditingSession session, Book book, string path, ( string Path, int Offset, int Length )? range )
    {
        if ( session.FindBuffer( BookSide.Revision, range?.Path ?? path ) is not { Modified: true } buffer )
            return true;
        if ( range is not { } cited )
            return false;

        var source = book.GetDocumentSource( cited.Path );
        return buffer.Draft.AsSpan().StartsWith( source.AsSpan( 0, cited.Offset + cited.Length ), StringComparison.Ordinal );
    }
}
