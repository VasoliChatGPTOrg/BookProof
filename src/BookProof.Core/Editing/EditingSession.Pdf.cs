namespace BookProof.Core;

/// <summary>PDF alignment and manual review statements change only here, so each change advances the session version.</summary>
public sealed partial class EditingSession
{
    public void SetPdfRegion( PdfReferenceRegion region )
    {
        Project.SetPdfRegion( region );
        Touch();
    }

    public bool ClearPdfRegion( string sourceHash, int page ) => TouchIf( Project.RemovePdfRegion( sourceHash, page ) );

    public void RecordPdfVerification( PdfVerification verification )
    {
        Project.RecordPdfVerification( verification );
        Touch();
    }

    public bool ClearPdfVerification( string fingerprint ) => TouchIf( Project.RemovePdfVerification( fingerprint ) );

    public void CalibratePdfPage( PageMarker marker, int pdfPage )
    {
        Project.PageMapping.Calibrate( marker, pdfPage );
        Touch();
    }

    public bool SetPdfPageOffset( int offset )
    {
        if ( offset == Project.PageMapping.Offset )
            return false;
        Project.PageMapping.Offset = offset;
        Touch();
        return true;
    }

    public bool RemovePdfAnchor( PageCalibration anchor ) => TouchIf( Project.PageMapping.Anchors.Remove( anchor ) );

    public bool RemovePdfAnchors( string markerKey ) => TouchIf( Project.PageMapping.RemoveAnchors( markerKey ) );

    public bool ResetPdfAnchors()
    {
        var removed = Project.PageMapping.Anchors.Count > 0;
        Project.PageMapping.Anchors.Clear();
        return TouchIf( removed );
    }

    /// <summary>Drops calibration, rectangles and verifications of a replaced scan; the caller decides whether replacing it dirties the project.</summary>
    public void ResetPdfAlignment() => Project.ResetPdfAlignment();
}
