namespace Vipl.BookProof.Review;

/// <summary>Describes the compared sources and the state of PDF verification for the selected change.</summary>
public static class ChangeEvidenceText
{
    public static string Describe( TextChange change, Comparison comparison, DraftCoverage drafts, PdfVerification? verification, bool stale, string? navigation )
    {
        var header = drafts == DraftCoverage.Compared ? ReviewText.DraftedChangeHeader : ReviewText.CommittedChangeHeader;
        var text = ControlsText.Format( header, change.Number, ChangesPanel.KindLabel( change.Category ) )
                   + "\n" + Detail( comparison.Before, change.BeforeStart, ControlsText.Original )
                   + "\n" + Detail( comparison.After, change.AfterStart, ControlsText.Revision );
        if ( drafts == DraftCoverage.Waiting )
        {
            text += "\n" + ReviewText.CommittedChangeDraftsExcluded;
        }

        if ( verification is not null )
        {
            text += "\n" + ControlsText.Format( ReviewText.ChangePdfVerificationDetails, verification.Page, verification.RecordedAt );
        }
        else if ( stale )
        {
            text += "\n" + ReviewText.ChangePdfVerificationStale;
        }

        if ( navigation is not null )
        {
            text += "\n" + navigation;
        }

        return text;

        string Detail( TextProjection projection, int start, string role )
        {
            var block = projection.BlockAt( start );
            var page = projection.PageAt( start );
            var source = ControlsText.Format( ReviewText.ChangeSourceAnchor, role, block?.Document ?? ReviewText.NoChangeTextAnchor );
            return page is null ? source : ControlsText.Format( ControlsText.CombinedPositions, source, ControlsText.Format( ControlsText.PdfPositionLabel, page.Label ) );
        }
    }
}
