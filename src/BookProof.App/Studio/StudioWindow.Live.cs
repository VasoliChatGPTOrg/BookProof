using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using BookProof.Core;
using AngleSharp.Dom;
using NativeCodeEditor = AvaloniaEdit.TextEditor;
using AvaloniaEdit.Highlighting;

namespace BookProof.App;

public sealed partial class StudioWindow
{
    internal EditingSession Session = null!;
    private Comparison? _liveComparison;
    private TextChange? _liveChange;
    private List<PageMarker> _liveBaselinePages=[];
    private bool _rendering,_tripleLayout;
    private GridLength _inspectorBeforeTriple=new(230);
    private readonly List<DesignDocument> _designDocuments = [];
    private readonly List<Action> _viewCleanup=[];
    private SourceBuffer? _designChanging;
    private readonly Dictionary<string, ScrollViewer> _scrolls = [];
    private TextBox? _activeText;
    internal readonly Dictionary<string,NativeCodeEditor> CodeEditors=[];

    internal async Task LoadBookAsync(BookSide side, Book book)
    {
        if(FileWriteInProgress)throw new InvalidOperationException("Wait for the file write before replacing a book.");
        _saveFailure=_exportFailure=null;
        Session.SetBook(side, book);_pdfFocused=false;
        if (side == BookSide.Revision) State.ActiveSide = BookSide.Revision;
        SetWorkMode(State.Mode);
        await RefreshLiveAsync();
    }

    internal Task RefreshLiveAsync()
    {
        _rendering = true;
        try
        {
            UpdateWorkModeControls();
            CleanupLiveViews(); _scrolls.Clear(); CodeEditors.Clear();
            var triple=State.ThreeWay&&State.Mode==WorkMode.Compare;
            _pdfFocused &= triple;
            if(triple&&!_tripleLayout)_inspectorBeforeTriple=Body.ColumnDefinitions[4].Width;
            if(triple&&!State.InspectorPinned)Body.ColumnDefinitions[4].Width=new GridLength(0);
            else if(_tripleLayout||triple)Body.ColumnDefinitions[4].Width=_inspectorBeforeTriple;
            Body.ColumnDefinitions[3].Width=new GridLength(Body.ColumnDefinitions[4].Width.Value==0?0:5);InspectorHost.IsVisible=Body.ColumnDefinitions[4].Width.Value>0;_tripleLayout=triple;
            if(!triple){_livePdfImage=null;_livePdfPageInput=null;_livePdfViewport=null;_livePdfZoomLabel=null;}
            var after = Session.Project.After; var before = Session.Project.Before;
            ProjectLabel.Text = after?.Title ?? before?.Title ?? "Open an EPUB to begin";
            _liveComparison = before != null && after != null ? ComparisonEngine.Compare(before,after,Session.Project.Options) : null;
            _liveBaselinePages=before==null?[]:TextProjection.Build(before,new CompareOptions()).Pages;
            _liveChange=_liveComparison?.Changes.FirstOrDefault(c=>c.Fingerprint==_liveChange?.Fingerprint)
                ?? _liveComparison?.Changes.ElementAtOrDefault(Math.Clamp((_liveChange?.Number??1)-1,0,Math.Max(0,(_liveComparison?.Changes.Count??0)-1)));
            FilterLiveChanges();UpdateCompareScopeControls();
            var problems = this.FindControl<ListBox>("StudioProblems")!;
            var inspected=after==null?[]:Inspector.Inspect(after,Session.Project.Profile);
            _exportValidationBlocked=inspected.Any(i=>i.Severity=="Error")||(before!=null&&after!=null&&Inspector.CompareSemantics(before,after).Any(i=>i.Severity=="Error"));
            problems.ItemsSource=null; problems.Items.Clear(); problems.ItemsSource=inspected.Where(p=>p.Category=="Issues").ToArray();
            this.FindControl<TextBlock>("StudioInspectorValidation")!.Text=after==null?"Open a revision to validate it.":$"{inspected.Count(p=>p.Severity=="Error")} errors · {inspected.Count(p=>p.Severity=="Warning")} warnings";
            this.FindControl<TextBlock>("StudioValidationScope")!.Text=after==null?"No revision validated.":$"Committed revision · {inspected.Count(p=>p.Severity=="Error")} errors · {inspected.Count(p=>p.Severity=="Warning")} warnings";
            var tree = this.FindControl<TreeView>("StudioBookTree")!; tree.Items.Clear();
            foreach (var (side, book) in new[] { (BookSide.Revision,after), (BookSide.Original,before) })
            {
                if (book == null) continue;
                var parent = new TreeViewItem { Header = side + " · " + book.Name, IsExpanded = true };
                foreach (var doc in book.AllDocuments)
                {
                    var file=new TreeViewItem{Header=doc.Path,Tag=new DocumentLocation(side,doc.Path)};
                    var source=Session.Buffers.FirstOrDefault(b=>b.Side==side&&b.Path==doc.Path)?.ValidPreview??doc.Serialize();
                    foreach(var mark in Book.GetSourceOutline(source))
                        file.Items.Add(new TreeViewItem{Header=mark.Label,Tag=new DocumentLocation(side,doc.Path,mark.Id){SourceOffset=mark.Offset}});
                    parent.Items.Add(file);
                }
                tree.Items.Add(parent);
            }
            DocumentTabs.Items.Clear();
            var activeBook = Session.BookFor(State.ActiveSide) ?? after ?? before;
            if (State.ActivePath == null || activeBook?.Resources.ContainsKey(State.ActivePath) != true)
                State.ActivePath = activeBook?.Documents.FirstOrDefault()?.Path;
            if (activeBook == after) State.ActiveSide = BookSide.Revision;
            if (activeBook == before) State.ActiveSide = BookSide.Original;
            if(activeBook!=null)State.ActivePath=State.ResourceFor(State.ActiveSide,activeBook);
            State.Editor=State.ActivePath==null?EditorView.Design:State.ViewFor(State.ActiveSide,State.ActivePath).Editor??EditorView.Design;
            foreach (var doc in activeBook?.Documents ?? [])
                DocumentTabs.Items.Add(new TabItem { Header = System.IO.Path.GetFileName(doc.Path), Tag = new DocumentLocation(State.ActiveSide, doc.Path) });
            DocumentTabs.SelectedItem = DocumentTabs.Items.OfType<TabItem>().FirstOrDefault(t => ((DocumentLocation)t.Tag!).Path == State.ActivePath);
            var panes = new List<Control>();
            if(State.Mode==WorkMode.Compare&&State.ThreeWay)
            {
                panes.Add(LivePdfPane());
                panes.Add(before!=null?LivePane(BookSide.Original,before.IsEpub?"ORIGINAL EPUB":"ORIGINAL HTML"):SourcePane("ORIGINAL EPUB","No original loaded",Cmd("open-original","Open original","document")));
                panes.Add(after!=null?LivePane(BookSide.Revision,"REVISED EPUB"):SourcePane("REVISED EPUB","No revision loaded",Cmd("open-revision","Open revision","document")));
            }
            else
            {
                if (State.Mode == WorkMode.Compare && before != null) panes.Add(LivePane(BookSide.Original));
                if (after != null) panes.Add(LivePane(BookSide.Revision));
                else if (before != null && panes.Count == 0) panes.Add(LivePane(BookSide.Original));
            }
            EditorHost.Content = panes.Count == 0 ? new TextBlock { Text = "Open a revision EPUB to edit, or load an original and revision to compare.", Margin = new Thickness(30), TextWrapping = TextWrapping.Wrap } : Columns(panes.ToArray());
            UpdateDocumentStatus();
            UpdateLiveCorrection();UpdateEditorContext();UpdateStyleCatalog();
            GlobalStatus.Text = State.Mode==WorkMode.Edit?"Editing revision · local processing":$"{_liveComparison?.Changes.Count ?? 0} changes · local processing";
            UpdateLivePdfControls();
            UpdateFileCommands();
            return FollowLivePdfAsync();
        }
        finally { _rendering = false; }
    }

    private Control LivePane(BookSide side,string? title=null)
    {
        var book = Session.BookFor(side)!;
        var path = State.ResourceFor(side,book)!;
        var buffers = State.Scope==BookViewScope.EntireEpub
            ? book.Documents.Select(d=>Session.Open(side,d.Path)).ToArray()
            : [Session.Open(side,path)];
        var presentation=State.ViewFor(side,path).Editor??EditorView.Design;
        Control view = presentation switch
        {
            EditorView.Code => LiveCodeDocuments(buffers),
            EditorView.Split => LiveSplit(buffers),
            _ => LiveDesignDocuments(buffers)
        };
        var pane=SourcePane(title??(side == BookSide.Original ? "ORIGINAL" : "REVISION"), book.Name, view);
        pane.AddHandler(PointerPressedEvent,(_,_)=>
        {
            ActivateBookSource(side,State.ActiveResources.GetValueOrDefault(side,path));
        },Avalonia.Interactivity.RoutingStrategies.Bubble,true);
        return pane;
    }

    private NativeCodeEditor LiveCode(SourceBuffer buffer)
    {
        var state = State.ViewFor(buffer.Side,buffer.Path);
        var source = new NativeCodeEditor { Text = buffer.Draft, IsReadOnly = buffer.ReadOnly, ShowLineNumbers=true, SyntaxHighlighting=HighlightingManager.Instance.GetDefinition(buffer.Path.EndsWith(".css",StringComparison.OrdinalIgnoreCase)?"CSS":"XML"), FontFamily = Mono, FontSize = state.SourceFontSize, Padding = new Thickness(8), WordWrap=false };
        source.Select(Math.Min(state.SelectionStart,buffer.Draft.Length), Math.Max(0,Math.Min(state.SelectionEnd,buffer.Draft.Length)-Math.Min(state.SelectionStart,buffer.Draft.Length)));
        CodeEditors[buffer.Side+":"+buffer.Path]=source;
        var syncing=false;
        source.GotFocus += (_, _) =>{if(_rendering)return;ActivateBookSource(buffer.Side,buffer.Path);SelectCodeParagraph(buffer,source.CaretOffset);};
        source.TextArea.SelectionChanged += (_, _) =>
        {
            state.SelectionStart=source.SelectionStart;state.SelectionEnd=source.SelectionStart+source.SelectionLength;
            if(syncing||_rendering||source.Text!=buffer.Draft)return;
            if(source.IsKeyboardFocusWithin)SelectCodeParagraph(buffer,source.CaretOffset);
            if(State.ActiveSide==buffer.Side&&State.ActivePath==buffer.Path)UpdateDocumentStatus();
        };
        source.TextArea.Caret.PositionChanged+=(_,_)=>
        {
            state.SelectionStart=source.SelectionStart;state.SelectionEnd=source.SelectionStart+source.SelectionLength;
            state.Position=new(buffer.Side,buffer.Path){SourceOffset=source.CaretOffset};
            if(syncing||_rendering||source.Text!=buffer.Draft)return;
            if(source.IsKeyboardFocusWithin)SelectCodeParagraph(buffer,source.CaretOffset);
            if(State.ActiveSide==buffer.Side&&State.ActivePath==buffer.Path)UpdateDocumentStatus();
        };
        void SyncSource(object? sender,EventArgs args)
        {
            if(source.Text==buffer.Draft)return;
            var start=source.SelectionStart;var length=source.SelectionLength;var caret=source.CaretOffset;
            syncing=true;
            try
            {
                source.Text=buffer.Draft;
                source.Select(Math.Min(start,source.Text.Length),Math.Min(length,Math.Max(0,source.Text.Length-start)));
                source.CaretOffset=Math.Min(caret,source.Text.Length);
            }
            finally { syncing=false; }
        }
        buffer.Changed+=SyncSource;_viewCleanup.Add(()=>buffer.Changed-=SyncSource);
        source.TextChanged += (_, _) =>
        {
            if (_rendering || buffer.ReadOnly || source.Text == buffer.Draft) return;
            Session.UpdateDraft(buffer,source.Text);
            if(source.IsKeyboardFocusWithin)SelectCodeParagraph(buffer,source.CaretOffset);
            if(State.ActiveSide==buffer.Side&&State.ActivePath==buffer.Path)UpdateDocumentStatus();
        };
        return source;
    }

    private Control LiveCodeDocuments(SourceBuffer[] buffers)
    {
        if(buffers.Length==1)return LiveCode(buffers[0]);
        var stack=new StackPanel{Spacing=10};
        foreach(var buffer in buffers)
        {
            stack.Children.Add(Text(buffer.Path+" · Source document", "muted"));
            stack.Children.Add(LiveCode(buffer));
        }
        return new ScrollViewer{Content=stack};
    }
    private Control LiveDesignDocuments(SourceBuffer[] buffers)
    {
        var paperVariant=State.DarkPaper?"Dark":"Light";
        var paperInk=(IBrush)this.FindResource("Studio.Document."+paperVariant+"Ink")!;
        var flow = new DocumentFlowPanel { Flow=State.Flow, Paper=(IBrush)this.FindResource("Studio.Document."+paperVariant+"Paper")!, Edge=(IBrush)this.FindResource("Studio.Document."+paperVariant+"Edge")!, Ink=paperInk };
        var ownedModels=new List<DesignDocument>();
        flow.DetachedFromVisualTree+=(_,_)=>{foreach(var model in ownedModels)if(_designDocuments.Remove(model))model.Dispose();};
        foreach(var buffer in buffers)
        {
        var model = new DesignDocument(buffer.ValidPreview,Session.BookFor(buffer.Side),buffer.Path); _designDocuments.Add(model);ownedModels.Add(model);
        var renderedRevision=buffer.Revision;
        if(buffer.Error!=null)flow.Children.Add(new TextBlock{Text="Preview shows last valid XHTML. Fix source errors to resume Design editing.",TextWrapping=TextWrapping.Wrap,Classes={"studio-muted"}});
        var positions=MapProjectionPositions(buffer,model);
        if(State.Scope==BookViewScope.EntireEpub)
            flow.Children.Add(new TextBlock{Text=buffer.Path+" · Chapter boundary",Classes={"studio-muted"},Margin=new Thickness(0,12,0,4),Tag=new DocumentLocation(buffer.Side,buffer.Path)});
        for(var index=0;index<model.Blocks.Count;index++)
        {
            var blockIndex=index;var element=model.Blocks[index];
            var formatting=model.Formatting(element);
            if(formatting.GetValueOrDefault("display")=="none"||formatting.GetValueOrDefault("visibility") is "hidden" or "collapse")continue;
            var fontSize=StylePresentation.Length(formatting.GetValueOrDefault("font-size"),16);
            var display = new SelectableTextBlock { FontFamily=StylePresentation.Font(formatting.GetValueOrDefault("font-family")), FontSize=Math.Max(1,fontSize), LineHeight=StylePresentation.LineHeight(formatting.GetValueOrDefault("line-height"),fontSize), TextWrapping=TextWrapping.Wrap,
                Foreground=State.DarkPaper?paperInk:StylePresentation.Brush(formatting.GetValueOrDefault("color"))??paperInk, Background=State.DarkPaper?Brushes.Transparent:StylePresentation.Brush(formatting.GetValueOrDefault("background-color")), TextAlignment=StylePresentation.Alignment(formatting.GetValueOrDefault("text-align")), TextDecorations=StylePresentation.Decorations(formatting.GetValueOrDefault("text-decoration")),
                FontWeight=formatting.GetValueOrDefault("font-weight") is "bold" or "600" or "700" or "800" or "900"?FontWeight.Bold:FontWeight.Normal,
                FontStyle=formatting.GetValueOrDefault("font-style") is "italic" or "oblique"?FontStyle.Italic:FontStyle.Normal };
            AddInlines(display.Inlines!, element, positions:positions,side:buffer.Side);
            display.AddHandler(Avalonia.Input.InputElement.PointerPressedEvent,(_,_)=>SelectParagraph(buffer,blockIndex),Avalonia.Interactivity.RoutingStrategies.Tunnel,true);
            if (buffer.ReadOnly||buffer.Error!=null) { flow.Children.Add(display); continue; }
            var edit = new TextBox { Text=element.TextContent, FontFamily=display.FontFamily, FontSize=display.FontSize, FontWeight=display.FontWeight, FontStyle=display.FontStyle, Foreground=display.Foreground, CaretBrush=display.Foreground, TextAlignment=display.TextAlignment, TextWrapping=TextWrapping.Wrap, AcceptsReturn=true, BorderThickness=new Thickness(0), Background=Brushes.Transparent, Padding=new Thickness(0), IsVisible=false };
            var cell = new Grid { Children={display,edit} };
            display.AddHandler(Avalonia.Input.InputElement.PointerPressedEvent,(_,e)=>{if(e.ClickCount==2){display.IsVisible=false;edit.IsVisible=true;edit.Focus();edit.CaretIndex=edit.Text?.Length??0;e.Handled=true;}},Avalonia.Interactivity.RoutingStrategies.Tunnel,true);
            edit.GotFocus += (_, _) => { _activeText=edit;SelectParagraph(buffer,blockIndex);State.ViewFor(buffer.Side,buffer.Path).Position=new(buffer.Side,buffer.Path,element.Id,edit.CaretIndex); };
            edit.TextChanged += (_, _) =>
            {
                if(_rendering || (edit.Text??"")==element.TextContent)return;
                if(renderedRevision!=buffer.Revision){edit.IsReadOnly=true;DocumentStatus.Text="Document changed in another view; reopen this paragraph before editing.";return;}
                model.ReplaceBlockText(element,edit.Text??"");
                _designChanging=buffer;
                try{Session.UpdateDraft(buffer,model.Source);renderedRevision=buffer.Revision;SelectParagraph(buffer,blockIndex);}
                finally{_designChanging=null;}
            };
            edit.LostFocus += (_, _) => { display.Inlines!.Clear();AddInlines(display.Inlines,element,positions:buffer.Modified?null:positions,side:buffer.Side);display.IsVisible=true;edit.IsVisible=false; };
            ToolTip.SetTip(cell,"Double-click to edit this paragraph");flow.Children.Add(cell);
        }
        }
        var scroll = new ScrollViewer { Content=flow };
        foreach(var buffer in buffers)_scrolls[buffer.Side+":"+buffer.Path]=scroll;
        if(!State.ShowRuler)return scroll;
        var ruled=new Grid { RowDefinitions=new("20,*") };
        ruled.Children.Add(new DocumentRuler(flow){Height=20,IsHitTestVisible=false,ClipToBounds=true});Place(ruled,scroll,1);return ruled;
    }
    private Control LiveSplit(SourceBuffer[] buffers)
    {
        var code=LiveCodeDocuments(buffers);
        var preview=new ContentControl{Content=LiveDesignDocuments(buffers)};
        var generation=0;var retired=false;
        async void RefreshPreview(object? sender,EventArgs args)
        {
            if(ReferenceEquals(sender,_designChanging))return;
            var current=++generation;
            await Task.Delay(250);
            if(retired||current!=generation)return;
            await Dispatcher.UIThread.InvokeAsync(()=>{if(!retired&&current==generation)preview.Content=LiveDesignDocuments(buffers);});
        }
        foreach(var buffer in buffers)buffer.Changed+=RefreshPreview;
        _viewCleanup.Add(()=>{retired=true;generation++;foreach(var buffer in buffers)buffer.Changed-=RefreshPreview;});
        return Columns(SourcePane("HTML SOURCE",buffers[0].Path,code),SourcePane("DESIGN","Linked preview",preview));
    }
    private void CleanupLiveViews()
    {
        foreach(var cleanup in _viewCleanup)cleanup();_viewCleanup.Clear();
        foreach(var cached in _codeStyleModels.Values)cached.Model.Dispose();_codeStyleModels.Clear();
        foreach(var model in _designDocuments.ToArray())if(_designDocuments.Remove(model))model.Dispose();
    }

    private Dictionary<IText,int> MapProjectionPositions(SourceBuffer buffer,DesignDocument model)
    {
        var result=new Dictionary<IText,int>();
        if(State.Mode!=WorkMode.Compare||buffer.Modified||_liveComparison==null)return result;
        var projection=buffer.Side==BookSide.Original?_liveComparison.Before:_liveComparison.After;
        var segments=projection.Segments.Where(s=>s.Document.Path==buffer.Path).ToDictionary(s=>s.Node,s=>s.Start);
        var original=Session.BookFor(buffer.Side)?.AllDocuments.FirstOrDefault(d=>d.Path==buffer.Path)?.Dom.Body;
        var copy=model.Blocks.FirstOrDefault()?.Owner?.Body;
        if(original==null||copy==null)return result;
        void Map(INode left,INode right)
        {
            if(left is IText lt&&right is IText rt&&lt.Data==rt.Data&&segments.TryGetValue(lt,out var position))result[rt]=position;
            if(left.ChildNodes.Length!=right.ChildNodes.Length)return;
            for(var i=0;i<left.ChildNodes.Length;i++)Map(left.ChildNodes[i],right.ChildNodes[i]);
        }
        Map(original,copy);return result;
    }
    private void AddInlines(InlineCollection target, INode node, bool bold=false, bool italic=false, Dictionary<IText,int>? positions=null,BookSide side=BookSide.Revision)
    {
        if(node is IText text)
        {
            var start=0;var mapped=positions?.TryGetValue(text,out start)==true;
            var changes=mapped?_liveComparison!.Changes.Where(c=>start<(side==BookSide.Original?c.BeforeStart+c.BeforeLength:c.AfterStart+c.AfterLength)&&start+text.Data.Length>(side==BookSide.Original?c.BeforeStart:c.AfterStart)).ToArray():[];
            var cuts=new SortedSet<int>{0,text.Data.Length};
            foreach(var change in changes)
            {
                var a=(side==BookSide.Original?change.BeforeStart:change.AfterStart)-start;
                var b=a+(side==BookSide.Original?change.BeforeLength:change.AfterLength);
                cuts.Add(Math.Clamp(a,0,text.Data.Length));cuts.Add(Math.Clamp(b,0,text.Data.Length));
            }
            var points=cuts.ToArray();
            for(var i=0;i<points.Length-1;i++)
            {
                var a=points[i];var b=points[i+1];
                var changed=changes.Any(c=>start+a<(side==BookSide.Original?c.BeforeStart+c.BeforeLength:c.AfterStart+c.AfterLength)&&start+b>(side==BookSide.Original?c.BeforeStart:c.AfterStart));
                var run=new Run(text.Data[a..b]);
                if(bold)run.FontWeight=FontWeight.Bold;if(italic)run.FontStyle=FontStyle.Italic;
                if(changed)
                {
                    var token=side==BookSide.Original?"Delete":"Insert";
                    run.Bind(Run.BackgroundProperty,this.GetResourceObservable("Studio.Diff."+token+"Background"));
                    run.Bind(Run.ForegroundProperty,this.GetResourceObservable("Studio.Diff."+token+"Text"));
                    run.TextDecorations=side==BookSide.Original?TextDecorations.Strikethrough:TextDecorations.Underline;
                }
                target.Add(run);
            }
            return;
        }
        if(node is IElement el)
        {
            if(el.LocalName is "script" or "style" or "template")return;
            bold |= el.LocalName is "b" or "strong";italic |= el.LocalName is "i" or "em" or "cite";
            if(el.LocalName=="br")target.Add(new LineBreak());
        }
        foreach(var child in node.ChildNodes)AddInlines(target,child,bold,italic,positions,side);
    }
}
