namespace Vipl.BookProof.References;

/// <summary>Previews project citation settings and commits only in the session and book that opened the dialog.</summary>
internal sealed class CitationSettingsWorkflow( Func<EditingSession?> currentSession )
{
    public async Task<string?> ChooseStyleAsync( Func<CitationStyleOptions, Task<CitationStyleChoice?>> choose, CancellationToken ct )
    {
        ct.ThrowIfCancellationRequested();
        if ( CitationEditTarget.Capture( currentSession() ) is not { } target )
            return null;
        var options = await Task.Run( () => CitationStyleOptions.Read( target.Library, target.Revision, ct ), ct );
        if ( !Current( target, ct ) || await choose( options ) is not { } choice || !Current( target, ct ) )
            return null;

        target.Session.ChangeCitations( target.Library, CitationStyleCatalog.Choose( target.Library, choice ) );
        return ReferenceUiText.Format( ReferenceUiText.CitationStyleChanged, choice.Option.Title );
    }

    public async Task<string?> EditBibliographyAsync(
        Func<BibliographySettings, CitationStyleResolution, ImmutableArray<BibliographicItem>, Task<BibliographySettings?>> choose, CancellationToken ct )
    {
        ct.ThrowIfCancellationRequested();
        if ( CitationEditTarget.Capture( currentSession() ) is not { } target )
            return null;
        var library = target.Library;
        var saved = BibliographyPreview.Settings( library );
        var style = await Task.Run( () => CitationStyleCatalog.Resolve( library, ct ), ct );
        if ( !Available() || await choose( saved, style, library.Items ) is not { } chosen || !Available() )
            return null;

        target.Session.ChangeCitations( library, library with
        {
            Bibliography = chosen
        } );
        return ReferenceUiText.BibliographySettingsChanged;

        bool Available() => Current( target, ct ) && ReferenceEquals( library, target.Session.Project.Citations );
    }

    private bool Current( CitationEditTarget target, CancellationToken ct )
    {
        ct.ThrowIfCancellationRequested();
        return ReferenceEquals( target.Session, currentSession() ) && target.IsCurrent;
    }
}
