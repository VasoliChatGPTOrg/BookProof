using Vipl.BookProof.Projects.Localization;

namespace Vipl.BookProof.References;

/// <summary>The editor owns selection tracking and the final draft edit at its retained caret.</summary>
internal sealed record BibliographyCaret( string Path, Func<bool> IsCurrent );

/// <summary>Return a confirmed caret insertion or the outcome of a whole-book transaction.</summary>
internal readonly record struct BibliographyResult( string? Message, GeneratedBibliography? AtCaret = null, bool Placed = false );

/// <summary>Keep the preview, heading and destination tied to the invoking view and revision (#392, #393).</summary>
internal sealed class BibliographyWorkflow( Func<EditingSession?> currentSession, Func<BibliographyPreview, Task<string?>> chooseHeading )
{
    public async Task<BibliographyResult> RunAsync( BibliographyCaret? caret, CancellationToken ct = default )
    {
        ct.ThrowIfCancellationRequested();
        if ( currentSession() is not { } session )
            return default;
        if ( CitationEditTarget.Capture( session ) is not { } target )
            return new( ProjectsErrors.OpenARevisionEPUBFirst );

        var placement = BibliographyPreview.Settings( target.Library ).Placement;
        var needsCaret = placement == BibliographyPlacement.Caret;
        var hasCaret = caret is not null;
        if ( needsCaret != hasCaret )
            return new( ReferenceUiText.BibliographyContextChanged );

        var version = session.ChangeVersion;
        BibliographyPreview preview;
        try
        {
            preview = await BibliographyPreview.PrepareAsync( session, caret?.Path, ct );
        }
        catch ( BookOperationRefusedException refused )
        {
            return Active() && Current() ? new( refused.Message ) : default;
        }

        if ( !Active() || !Current() )
            return default;
        var heading = await chooseHeading( preview );
        if ( !Active() || heading is null )
            return default;
        if ( !Current() )
            return new( ReferenceUiText.BibliographyContextChanged );

        var bibliography = preview.Bibliography.WithHeading( heading );
        if ( caret is not null )
            return new( null, AtCaret: bibliography );

        var path = await session.PlaceBibliographyAsync( bibliography, placement, ct );
        if ( !Active() )
            return default;
        return new( ReferenceUiText.Format( ReferenceUiText.BibliographyPlaced, bibliography.Entries.Length, path ), Placed: true );

        bool Active() => !ct.IsCancellationRequested && ReferenceEquals( currentSession(), session );

        bool Current() => target.IsCurrent && session.ChangeVersion == version &&
            ReferenceEquals( session.Project.Citations, target.Library ) && ( caret?.IsCurrent() ?? true );
    }
}
