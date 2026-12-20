namespace Vipl.BookProof.Projects;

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

    public void RemovePdfAnchor( PageCalibration anchor ) => TouchIf( Project.PageMapping.Anchors.Remove( anchor ) );

    public bool RemovePdfAnchors( string markerKey ) => TouchIf( Project.PageMapping.RemoveAnchors( markerKey ) );

    public bool ResetPdfAnchors()
    {
        var removed = Project.PageMapping.Anchors.Count > 0;
        Project.PageMapping.Anchors.Clear();
        return TouchIf( removed );
    }

    /// <summary>
    /// Installs scan bytes. A new scan starts on page one without calibration, rectangles or verifications; a restored
    /// scan keeps them and clamps the saved page. Restoring a saved project leaves the session unchanged.
    /// </summary>
    public void ReplacePdf( ImmutableArray<byte> content, string? name, int pageCount, bool preserveAlignment, bool markChanged = true )
    {
        Project.ReplacePdf( content, name, preserveAlignment ? Math.Clamp( Project.PdfPage, 1, pageCount ) : 1 );
        if ( !preserveAlignment )
        {
            Project.ResetPdfAlignment();
        }

        if ( markChanged )
        {
            Touch();
        }
    }

    /// <summary>Detaches the scan with its calibration, rectangles and verifications; the books are not changed.</summary>
    public void RemovePdf()
    {
        Project.ReplacePdf( default, null, 1 );
        Project.ResetPdfAlignment();
        Touch();
    }

    /// <summary>Moves the saved scan page. Navigation is view state, so the session version stays unchanged.</summary>
    public void ShowPdfPage( int page ) => Project.ShowPdfPage( page );
}
