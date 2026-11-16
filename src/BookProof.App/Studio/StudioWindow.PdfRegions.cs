using Avalonia.Automation;
using BookProof.Core;

namespace BookProof.App;

public sealed partial class StudioWindow
{
    private string? _livePdfIdentity;
    private int _livePdfRenderedPage;
    internal Func<PdfReferenceRegion,Task<PdfReferenceRegion?>>? PdfRegionDialogOverride;
    private string? PdfRegionUnavailable()=>!State.ThreeWay||State.Mode!=WorkMode.Compare||Session.Project.PdfBytes==null?"Show the original PDF in three-way Compare first.":
        _livePdfRendering||_livePdfRenderError!=null||_livePdfBitmap==null||_livePdfRenderedPage!=Session.Project.PdfPage||_livePdfIdentity==null?"Wait for the selected PDF page to render successfully.":null;
    private void UpdatePdfReferenceRegion()
    {
        UpdatePdfInspector();
        if(_livePdfImage is not PdfReferenceImage image)return;
        image.Region=Session.Project.PdfRegions.LastOrDefault(r=>r.IsValid(_livePdfCount)&&r.Page==Session.Project.PdfPage&&string.Equals(r.SourceHash,_livePdfIdentity,StringComparison.OrdinalIgnoreCase));
        var help=$"Read-only PDF page {Session.Project.PdfPage}. "+(image.Region==null?"No coordinate-backed reference region.":"Manual reference rectangle. This does not mark any change verified.");
        help+=State.PdfView.NightColors?" Night colors (display only; turn off to inspect original scan colors).":" Original scan colors.";
        AutomationProperties.SetName(image,help);AutomationProperties.SetHelpText(image,help);Avalonia.Controls.ToolTip.SetTip(image,help);
    }
    private async Task EditPdfRegionAsync(bool clear)
    {
        if(PdfRegionUnavailable() is {} reason){GlobalStatus.Text=reason;return;}
        ActivatePdfSource();var hash=_livePdfIdentity!;var page=Session.Project.PdfPage;
        if(clear)
        {if(Session.Project.PdfRegions.RemoveAll(r=>r.Page==page&&r.SourceHash==hash)>0)Session.Touch();UpdatePdfReferenceRegion();return;}
        var current=Session.Project.PdfRegions.LastOrDefault(r=>r.Page==page&&r.SourceHash==hash&&r.IsValid(_livePdfCount))??new(hash,page,.1,.1,.2,.2);
        var candidate=PdfRegionDialogOverride!=null?await PdfRegionDialogOverride(current):await new PdfRegionDialog(current,_livePdfCount).ShowDialog<PdfReferenceRegion?>(this);
        if(candidate==null||_closed)return;
        if(_livePdfIdentity!=hash||Session.Project.PdfPage!=page||candidate.SourceHash!=hash||candidate.Page!=page||!candidate.IsValid(_livePdfCount))
        {GlobalStatus.Text="The PDF changed or the rectangle is invalid. Select the reference region again.";return;}
        Session.Project.PdfRegions.RemoveAll(r=>r.Page==page&&r.SourceHash==hash);Session.Project.PdfRegions.Add(candidate);Session.Touch();UpdatePdfReferenceRegion();GlobalStatus.Text="Manual PDF reference rectangle set · no review verification recorded";
    }
}
