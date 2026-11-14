using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using BookProof.Core;
using SkiaSharp;

namespace BookProof.App;

public sealed partial class StudioWindow
{
    private Bitmap? _livePdfBitmap;
    private Image? _livePdfImage;
    private ScrollViewer? _livePdfViewport;
    private NumericUpDown? _livePdfPageInput;
    private TextBlock? _livePdfZoomLabel;
    private readonly Dictionary<int,byte[]> _livePdfCache=[];
    private int _livePdfCount,_livePdfGeneration;
    private double _livePdfZoom=1;
    private bool _pdfFitWidth=true,_pdfFocused,_pdfRetired;
    internal int LivePdfCount=>_livePdfCount;

    internal async Task LoadLivePdfAsync(byte[] bytes,string name,bool preserveMapping=false,bool markDirty=true)
    {
        if(bytes.LongLength>768L*1024*1024)throw new InvalidDataException("PDF exceeds the 768 MiB limit.");
        var count=await Task.Run(()=>PDFtoImage.Conversion.GetPageCount(new MemoryStream(bytes)));
        if(count<1)throw new InvalidDataException("PDF has no readable pages.");
        if(_pdfRetired)return;
        _livePdfGeneration++;_livePdfCache.Clear();_livePdfCount=count;
        Session.Project.PdfBytes=bytes;Session.Project.PdfName=name;
        Session.Project.PdfPage=preserveMapping?Math.Clamp(Session.Project.PdfPage,1,count):1;
        if(!preserveMapping)Session.Project.PageMapping=new();
        if(markDirty)Session.Touch();
        await RenderLivePdfAsync();await RefreshLiveAsync();
    }
    private Control LivePdfPane()
    {
        var grid=new Grid{RowDefinitions=new("Auto,*")};
        if(Session.Project.PdfBytes==null)
            return SourcePane("ORIGINAL PDF","No PDF loaded",new StackPanel{Margin=new Thickness(20),Spacing=12,Children={new TextBlock{Text="Open the original scanned PDF to compare all three sources.",TextWrapping=TextWrapping.Wrap},Cmd("open-pdf","Open PDF","pdf-source")}});
        var toolbar=new WrapPanel{Orientation=Orientation.Horizontal,Margin=new Thickness(4)};
        _livePdfPageInput=new NumericUpDown{Minimum=1,Maximum=Math.Max(1,_livePdfCount),Value=Session.Project.PdfPage,Width=62,MinHeight=27,ShowButtonSpinner=false};
        Avalonia.Automation.AutomationProperties.SetName(_livePdfPageInput,"PDF page");
        _livePdfPageInput.ValueChanged+=async(_,_)=>
        {
            var page=Math.Clamp((int)(_livePdfPageInput.Value??1),1,Math.Max(1,_livePdfCount));
            if(page==Session.Project.PdfPage)return;
            Session.Project.PdfPage=page;Session.Touch();
            try{await RenderLivePdfAsync();}catch(Exception ex){GlobalStatus.Text=ex.Message;}
        };
        _livePdfZoomLabel=Text("Fit width","muted");
        foreach(var control in new Control[]{PdfIconButton("pdf-previous","Previous PDF page","previous"),_livePdfPageInput,Text($"/ {_livePdfCount}","muted"),PdfIconButton("pdf-next","Next PDF page","next"),PdfIconButton("pdf-fit","Fit width","fit-width"),PdfIconButton("pdf-zoom-out","Zoom out PDF","zoom-out"),PdfIconButton("pdf-zoom-in","Zoom in PDF","zoom-in"),_livePdfZoomLabel})
        {control.Margin=new Thickness(2);toolbar.Children.Add(control);}
        grid.Children.Add(toolbar);
        _livePdfImage=new Image{Source=_livePdfBitmap,Stretch=Stretch.Uniform,VerticalAlignment=VerticalAlignment.Top,HorizontalAlignment=HorizontalAlignment.Center,Margin=new Thickness(8)};
        var scroll=new ScrollViewer{Content=_livePdfImage,HorizontalScrollBarVisibility=Avalonia.Controls.Primitives.ScrollBarVisibility.Auto,VerticalScrollBarVisibility=Avalonia.Controls.Primitives.ScrollBarVisibility.Auto};
        _livePdfViewport=scroll;
        Place(grid,scroll,1);scroll.SizeChanged+=(_,_)=>ApplyLivePdfZoom();
        var pane=SourcePane("ORIGINAL PDF",Session.Project.PdfName??"PDF",grid);pane.Tag="pdf-reference";
        pane.PointerPressed+=(_,_)=>ActivatePdfSource();
        return pane;
    }
    private Button PdfIconButton(string id,string label,string icon)
    {
        var button=Cmd(id,label,icon);button.Content=Glyph(icon);button.Width=27;button.MinHeight=27;button.Padding=new Thickness(4);return button;
    }
    internal void ActivatePdfSource()
    {
        _pdfFocused=true;DocumentStatus.Text=$"PDF · {Session.Project.PdfName} · page {Session.Project.PdfPage} of {_livePdfCount}";UpdateEditorContext();
    }
    internal void ActivateBookSource(BookSide side,string path)
    {
        _pdfFocused=false;State.ActiveSide=side;State.ActivePath=path;
        State.Editor=State.ViewFor(side,path).Editor??EditorView.Design;
        DocumentStatus.Text=$"{side} · {path} · {State.Editor}";UpdateEditorContext();
    }
    private async Task RenderLivePdfAsync()
    {
        var bytes=Session.Project.PdfBytes;if(bytes==null||_livePdfCount==0)return;
        var page=Math.Clamp(Session.Project.PdfPage,1,_livePdfCount);var generation=++_livePdfGeneration;
        if(!_livePdfCache.TryGetValue(page,out var png))
        {
            png=await Task.Run(()=>
            {
                using var stream=new MemoryStream(bytes);
                using var bitmap=PDFtoImage.Conversion.ToImage(stream,page:page-1,options:new PDFtoImage.RenderOptions(Dpi:110));
                using var encoded=bitmap.Encode(SKEncodedImageFormat.Png,100);return encoded.ToArray();
            });
            if(generation!=_livePdfGeneration||_pdfRetired||!ReferenceEquals(bytes,Session.Project.PdfBytes))return;
            if(_livePdfCache.Count>=4)_livePdfCache.Clear();_livePdfCache[page]=png;
        }
        if(generation!=_livePdfGeneration||_pdfRetired)return;
        var image=new Bitmap(new MemoryStream(png));var old=_livePdfBitmap;_livePdfBitmap=image;
        if(_livePdfImage!=null)_livePdfImage.Source=image;old?.Dispose();
        if(_livePdfPageInput!=null)_livePdfPageInput.Value=page;
        ApplyLivePdfZoom();
        if(_pdfFocused)DocumentStatus.Text=$"PDF · {Session.Project.PdfName} · page {page} of {_livePdfCount}";
    }
    private void ApplyLivePdfZoom()
    {
        if(_livePdfImage==null||_livePdfBitmap==null)return;
        var available=_livePdfViewport?.Bounds.Width??300;
        if(_pdfFitWidth)_livePdfZoom=Math.Max(100,available-20)/_livePdfBitmap.Size.Width;
        _livePdfImage.Width=_livePdfBitmap.Size.Width*_livePdfZoom;
        if(_livePdfZoomLabel!=null)_livePdfZoomLabel.Text=_pdfFitWidth?"Fit width":$"{_livePdfZoom:P0}";
    }
    private async Task MoveLivePdfAsync(int delta)
    {
        if(_livePdfCount==0)return;
        var page=Math.Clamp(Session.Project.PdfPage+delta,1,_livePdfCount);
        if(page==Session.Project.PdfPage)return;
        Session.Project.PdfPage=page;Session.Touch();await RenderLivePdfAsync();
    }
    private void ClearLivePdfData()
    {
        _livePdfGeneration++;_livePdfCount=0;_livePdfCache.Clear();
        if(_livePdfImage!=null)_livePdfImage.Source=null;
        _livePdfBitmap?.Dispose();_livePdfBitmap=null;
    }
    private void DisposeLivePdf()
    {
        _pdfRetired=true;_livePdfGeneration++;_livePdfBitmap?.Dispose();_livePdfBitmap=null;_livePdfCache.Clear();
    }
}
