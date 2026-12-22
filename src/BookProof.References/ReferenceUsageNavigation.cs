namespace Vipl.BookProof.References;

/// <summary>
/// Finds cited passages in the committed revision. The editor may use its source offsets
/// only while the selected document still displays that revision and the same library.
/// </summary>
internal sealed class ReferenceUsageNavigation( Func<EditingSession?> currentSession )
{
    public async Task<string?> ShowAsync( Func<ReferenceUsage, Task<ReferenceLocation?>> choose,
        Func<( string Path, int Offset, int Length ), Func<bool>, Task<bool>> showText,
        Func<CitationAnchor, Func<bool>, Task> showElement,
        CancellationToken ct = default )
    {
        ct.ThrowIfCancellationRequested();
        if ( CitationEditTarget.Capture( currentSession() ) is not { } target )
            return null;
        var ( session, book, library ) = target;
        var version = session.ChangeVersion;
        var usage = await Task.Run( () => ReferenceUsage.Read( library, book, ct ), ct );
        if ( !Current() || await choose( usage ) is not { } location )
            return null;

        var anchor = location.Occurrence.Anchor;
        if ( !location.Found || !Current() )
            return Stale();

        var range = await Task.Run( () => CitationAnchors.SourceRange( book, anchor, ct ), ct );
        if ( !Current() || !RangeUnchanged( session, book, anchor.Path, range ) )
            return Stale();
        if ( range is { } cited )
        {
            if ( !await showText( cited, Current ) )
                return Current() ? null : Stale();
        }
        else
        {
            await showElement( anchor, Current );
        }

        return Current() ? ReferenceUiText.Format( ReferenceUiText.ReferenceUsageOpened, anchor.Path ) : Stale();

        bool Current()
        {
            ct.ThrowIfCancellationRequested();
            return ReferenceEquals( currentSession(), session ) && target.IsCurrent &&
                session.ChangeVersion == version && ReferenceEquals( library, session.Project.Citations );
        }

        string? Stale() => ReferenceEquals( currentSession(), session ) ? ReferenceUiText.ReferenceUsageContextChanged : null;
    }

    /// <summary>
    /// A draft may already have existed when the dialog opened. Edits after the citation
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
