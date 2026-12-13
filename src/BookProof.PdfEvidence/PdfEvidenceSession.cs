using Vipl.BookProof.Core;
using Vipl.BookProof.Modules;

namespace Vipl.BookProof.PdfEvidence;

/// <summary>Scan identity is the immutable buffer installed in this view, even when a replacement has the same name and bytes.</summary>
public sealed class PdfEvidenceSession : ISessionParticipant<EditingSession>
{
    private EditingSession? _session;

    internal bool Loaded => _session is { Project.PdfContent.IsDefault: false };

    internal bool HasRevisionDraft => _session?.Buffers.Any( b => b is { Side: BookSide.Revision, Modified: true } ) == true;

    internal bool HasAnchors => _session?.Project.PageMapping.Anchors.Count > 0;

    void ISessionParticipant<EditingSession>.Activate( EditingSession session ) => _session = session;

    void ISessionParticipant<EditingSession>.OnChanged()
    {
        // Page selection, anchors and drafts are read at dispatch. No raster is retained here.
    }

    public void Dispose() => _session = null;

    internal bool HasAnchor( string key ) => _session?.Project.PageMapping.Anchors.Any( a => a.MarkerKey == key ) == true;

    internal bool Continuous => _session?.Workspace.PdfView.Continuous == true;

    internal bool ThreeWay => _session?.Workspace is { Mode: WorkMode.Compare, ThreeWay: true };

    internal Task AlignAsync( PdfAlignmentActions alignment, PdfAnchorAction action, Func<string, string> text )
    {
        if ( _session is not { } session || !Loaded )
            return Task.CompletedTask;
        alignment.CancelSync();
        switch ( action )
        {
            case PdfAnchorAction.Reset:
                session.ResetPdfAnchors();
                break;
            case PdfAnchorAction.Remove when alignment.Selected() is { } selected:
                session.RemovePdfAnchor( selected );
                alignment.ClearSelection();
                break;
            case PdfAnchorAction.Set when alignment.Marker() is { } marker:
                session.CalibratePdfPage( marker, session.Project.PdfPage );
                break;
            case PdfAnchorAction.Remove when alignment.Marker() is { } marker:
                session.RemovePdfAnchors( marker.Key );
                break;
            default:
                throw new BookOperationRefusedException( text( "SelectAnOriginalPageMarkerOrAChangeWith" ) );
        }

        return alignment.Follow();
    }

    internal void Fit( bool page, Action update )
    {
        if ( _session is not { Workspace.PdfView: { } view } )
            return;
        view.FitPage = page;
        view.FitWidth = !page;
        update();
    }

    internal async Task RemoveAsync( PdfRemoval removal, Func<bool> writing, Func<string, string> text )
    {
        if ( _session is not { } session )
            return;
        var bytes = session.Project.PdfContent;
        var name = session.Project.PdfName;
        if ( bytes.IsDefault || !await removal.Confirm( name ) || !ReferenceEquals( session, _session )
            || bytes != session.Project.PdfContent || name != session.Project.PdfName )
            return;
        if ( writing() )
        {
            throw new BookOperationRefusedException( text( "WaitForTheFileWriteBeforeReplacingTheSource" ) );
        }

        removal.Release();
        var state = session.Workspace;
        state.PdfFocused = false;
        state.ThreeWay = false;
        state.OriginalReferenceHidden = false;
        state.PdfView = new();
        session.RemovePdf();
        await removal.Refresh();
    }
}
