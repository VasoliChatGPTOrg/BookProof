using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Media;

namespace BookProof.App;

public sealed partial class StudioWindow
{
    private Expander? _pdfInspector;
    private PdfReferenceImage? _pdfInspectorImage;
    private Viewbox? _pdfInspectorPreview;
    private TextBlock? _pdfInspectorStatus;
    private Button? _pdfInspectorPrevious,_pdfInspectorNext,_pdfInspectorRetry;
    private Control BuildPdfInspector()
    {
        _pdfInspectorImage=Named("StudioInspectorPdfImage",new PdfReferenceImage {Stretch=Stretch.Uniform,IsVisible=false});
        _pdfInspectorImage.Bind(PdfReferenceImage.RegionBrushProperty,this.GetResourceObservable("Studio.Accent"));
        _pdfInspectorStatus=Named("StudioInspectorPdfStatus",new TextBlock {Text="No PDF loaded.",TextWrapping=TextWrapping.Wrap,TextTrimming=TextTrimming.CharacterEllipsis,MaxLines=4,Classes={"studio-muted"}});
        _pdfInspectorPrevious=Named("StudioInspectorPdfPrevious",PdfIconButton("pdf-previous","Previous PDF page","previous"));
        _pdfInspectorNext=Named("StudioInspectorPdfNext",PdfIconButton("pdf-next","Next PDF page","next"));
        _pdfInspectorRetry=Named("StudioInspectorPdfRetry",Cmd("pdf-retry","Retry page","redo"));_pdfInspectorRetry.IsVisible=false;
        _pdfInspectorPreview=new Viewbox {Height=230,Stretch=Stretch.Uniform,Child=_pdfInspectorImage,IsVisible=false};
        var controls=new WrapPanel {Orientation=Avalonia.Layout.Orientation.Horizontal,Children={_pdfInspectorPrevious,_pdfInspectorNext,Cmd("open-pdf","Open PDF","pdf-source"),Cmd("three-way","3-way","three-way")}};
        foreach(var control in controls.Children)control.Margin=new Thickness(2);
        var content=new StackPanel {Spacing=8,Margin=new Thickness(0,8),Children={
            _pdfInspectorStatus,_pdfInspectorPreview,controls,_pdfInspectorRetry}};
        _pdfInspector=Named("StudioInspectorPdf",new Expander {Header="PDF source",IsExpanded=false,Content=content});
        AutomationProperties.SetName(_pdfInspector,"PDF source preview");AutomationProperties.SetHelpText(_pdfInspector,"Optional read-only preview of the current physical PDF page. Expand for a compact reference or use 3-way for the full source column.");
        _pdfInspector.PropertyChanged+=(_,e)=>{if(e.Property==Expander.IsExpandedProperty)UpdatePdfInspector();};
        // Construction precedes the live EditingSession; initial controls deliberately remain empty.
        _pdfInspectorPrevious.IsEnabled=_pdfInspectorNext.IsEnabled=false;
        return _pdfInspector;
    }
    private void UpdatePdfInspector()
    {
        if(_pdfInspector==null||_pdfInspectorImage==null||_pdfInspectorStatus==null)return;
        var loaded=!_pdfRetired&&Session?.Project.PdfBytes!=null&&_livePdfCount>0;
        var ready=loaded&&!_livePdfRendering&&_livePdfRenderError==null&&_livePdfBitmap!=null&&_livePdfRenderedPage==Session!.Project.PdfPage;
        // Both views borrow one owned display bitmap. Collapse releases the binding, not the cache.
        var visible=ready&&_pdfInspector.IsExpanded;
        _pdfInspectorImage.Source=visible?_livePdfBitmap:null;_pdfInspectorImage.IsVisible=visible;
        _pdfInspectorPreview!.IsVisible=visible;
        if(visible){_pdfInspectorImage.Width=_livePdfBitmap!.Size.Width;_pdfInspectorImage.Height=_livePdfBitmap.Size.Height;}
        _pdfInspectorImage.Region=visible?Session!.Project.PdfRegions.LastOrDefault(r=>r.IsValid(_livePdfCount)&&r.Page==Session.Project.PdfPage&&string.Equals(r.SourceHash,_livePdfIdentity,StringComparison.OrdinalIgnoreCase)):null;
        var appearance=State.PdfView.NightColors?"Night colors (display only)":"Original scan colors";
        var status=!loaded?"No PDF loaded. Open the source scan for a read-only reference.":
            _livePdfRendering?$"Rendering PDF page {Session!.Project.PdfPage}…":_livePdfRenderError??$"{Session!.Project.PdfName} · PDF page {Session.Project.PdfPage} of {_livePdfCount} · {appearance}";
        _pdfInspectorStatus.Text=status;ToolTip.SetTip(_pdfInspectorStatus,status);AutomationProperties.SetName(_pdfInspectorStatus,status);
        var help=loaded?$"Read-only PDF preview · physical page {Session!.Project.PdfPage} of {_livePdfCount}. {appearance}. "+(_pdfInspectorImage.Region==null?"No reference rectangle.":"Manual reference rectangle; no review verification recorded."):"No PDF preview available.";
        AutomationProperties.SetName(_pdfInspectorImage,help);AutomationProperties.SetHelpText(_pdfInspectorImage,help);ToolTip.SetTip(_pdfInspectorImage,help);
        _pdfInspectorPrevious!.IsEnabled=loaded&&Session!.Project.PdfPage>1;_pdfInspectorNext!.IsEnabled=loaded&&Session!.Project.PdfPage<_livePdfCount;
        _pdfInspectorRetry!.IsVisible=loaded&&_livePdfRenderError!=null;
    }
}
