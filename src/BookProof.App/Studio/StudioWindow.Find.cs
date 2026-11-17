using Avalonia.Automation;
using Avalonia.Controls.Templates;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia;
using BookProof.Core;

namespace BookProof.App;

internal sealed record FindPanelResult(string Excerpt,string Location,object Target)
{
    public override string ToString()=>Location+" · "+Excerpt;
}

public sealed partial class StudioWindow
{
    private CancellationTokenSource? _findCancellation;
    private readonly SemaphoreSlim _renderedFindGate=new(1,1);
    private int _findGeneration;
    private bool _settingFindResults,_navigatingFind,_syncingChangeSearch;
    private string? _findContext;
    private string? _findAppliedChangeQuery;
    private EditingSession? _findSession;
    private readonly Dictionary<BookSide,Book> _findBooks=[];
    internal Task FindTask {get;private set;}=Task.CompletedTask;

    private void EnsureFindPaneSpace()
    {
        if(ToolDock!=null&&(ToolDock.IsFloating("find")||ToolDock.RegionFor("find")!=DockRegion.Bottom))return;
        if(DocumentHost.Content is Grid document&&document.RowDefinitions[4].Height.Value<240)
            document.RowDefinitions[4].Height=new GridLength(240);
    }

    private Control BuildFindPanel()
    {
        var scope=Named("StudioFindScope",new ComboBox {ItemsSource=new[]{"Current document","Revision EPUB","Changes"},SelectedIndex=0,Width=155});
        AutomationProperties.SetName(scope,"Search target");
        var representation=Named("StudioFindRepresentation",new ComboBox {ItemsSource=new[]{"Raw source","Rendered text"},SelectedIndex=0,Width=140});AutomationProperties.SetName(representation,"Search representation");ToolTip.SetTip(representation,"Raw source searches tags, attributes and exact source characters. Rendered text searches the visible proofreading projection, excluding hidden text, tags, scripts, page/ref labels; source navigation can include intervening markup.");
        var results=Named("StudioFindResults",new ListBox {ItemTemplate=new FuncDataTemplate<FindPanelResult>((hit,_)=>FindResultRow(hit))});
        AutomationProperties.SetName(results,"Find results");
        var layout=new Grid {RowDefinitions=new("Auto,Auto,*,Auto"),Margin=new Thickness(8)};
        layout.Children.Add(Wrap(Named("StudioFind",Field("Find…",170)),scope,representation,BuildFindOptions(),Cmd("find-run","Find","search"),IconCommand("find-previous","Previous result","previous"),IconCommand("find-next","Next result","next")));
        Place(layout,Named("StudioFindStatus",new TextBlock {Text="Select a search target and enter text.",TextWrapping=TextWrapping.Wrap,Classes={"studio-muted"}}),1);
        Place(layout,results,2);
        var replace=Named("StudioReplace",Field("Replace…",170));ToolTip.SetTip(replace,"Replacement is literal text. Regex capture/context substitutions are unsupported. Rendered replacement preserves inline structure and escapes inserted text; raw source must remain valid XHTML.");
        var replaceOne=Cmd("replace","Preview replace","replace");var replaceAll=Cmd("replace-all","Preview replace all");var undo=Cmd("undo-replacement","Undo replacement","undo");undo.IsEnabled=false;
        Place(layout,Named("StudioReplacementTools",new Expander {Header="Replacement tools",Content=Wrap(replace,replaceOne,replaceAll,undo)}),3);
        return layout;
    }

    private static Control FindResultRow(FindPanelResult? hit)
    {
        if(hit==null)return new TextBlock();var location=Text(hit.Location,"muted");location.TextTrimming=TextTrimming.CharacterEllipsis;ToolTip.SetTip(location,hit.Location);
        var row=new StackPanel {Spacing=2,Margin=new Thickness(6,3),Children={new TextBlock {Text=hit.Excerpt,TextTrimming=TextTrimming.CharacterEllipsis},location}};
        AutomationProperties.SetName(row,hit.ToString());ToolTip.SetTip(row,hit.ToString());return row;
    }

    private Control BuildFindOptions()
    {
        var menu=new ContextMenu();
        foreach(var (name,title) in new[]{("StudioFindMatchCase","Match case"),("StudioFindWholeWord","Whole word"),("StudioFindRegex","Regular expression (.NET)")})
        {
            var item=Named(name,new MenuItem {Header=title,ToggleType=MenuItemToggleType.CheckBox});item.PropertyChanged+=(_,e)=>{if(e.Property==MenuItem.IsCheckedProperty)QueueFind(true);};menu.Items.Add(item);
        }
        menu.Items.Add(new Separator());menu.Items.Add(new MenuItem {Header="Unicode · no accent stripping or normalization",IsEnabled=false});
        var button=Named("StudioFindOptions",new Button {Content="Options",ContextMenu=menu,MinHeight=27,Padding=new Thickness(6,3)});button.Click+=(_,_)=>menu.Open(button);
        var help="Literal matching preserves exact Unicode characters. Whole word uses Unicode letters, marks, numbers and underscore as word characters. Regex uses culture-invariant .NET UTF-16 matching with multiline anchors, no implicit single-line dot, and a 250 ms timeout. No accent stripping or normalization is performed. Changes uses its own case-insensitive excerpt filter.";
        AutomationProperties.SetName(button,"Find options");AutomationProperties.SetHelpText(button,help);ToolTip.SetTip(button,help);return button;
    }

    private void AttachFindActions()
    {
        this.FindControl<TextBox>("StudioFind")!.TextChanged+=(_,_)=>QueueFind(true);
        this.FindControl<ComboBox>("StudioFindScope")!.SelectionChanged+=(_,_)=>QueueFind(true);
        this.FindControl<ComboBox>("StudioFindRepresentation")!.SelectionChanged+=(_,_)=>QueueFind(true);
        var tabs=this.FindControl<TabControl>("StudioToolTabs")!;
        tabs.SelectionChanged+=(_,e)=>{if(ReferenceEquals(e.Source,tabs)&&ToolPaneSelected("find")){EnsureFindPaneSpace();QueueFind(true);}};
        this.FindControl<ComboBox>("StudioReviewFilter")!.SelectionChanged+=(_,_)=>{if(FindScope==2)QueueFind(true);};
        this.FindControl<TextBox>("StudioChangeSearch")!.TextChanged+=(_,_)=>
        {
            var text=this.FindControl<TextBox>("StudioChangeSearch")!.Text??"";
            if(FindScope!=2||_syncingChangeSearch||text==_findAppliedChangeQuery)return;
            _findAppliedChangeQuery=text;this.FindControl<TextBox>("StudioFind")!.Text=text;
        };
        this.FindControl<ListBox>("StudioFindResults")!.SelectionChanged+=async(_,_)=>{if(!_settingFindResults)await ExecuteAsync("find-selected");};
        this.FindControl<TextBox>("StudioFind")!.KeyDown+=async(_,e)=>{if(e.Key==Key.Enter){e.Handled=true;await ExecuteAsync("find-next");}};
        AddHandler(KeyDownEvent,async(_,e)=>
        {
            if(e.Key!=Key.F3||string.IsNullOrEmpty(this.FindControl<TextBox>("StudioFind")!.Text))return;
            e.Handled=true;await ExecuteAsync(e.KeyModifiers.HasFlag(KeyModifiers.Shift)?"find-previous":"find-next");
        },Avalonia.Interactivity.RoutingStrategies.Tunnel,true);
    }
    private int FindScope=>this.FindControl<ComboBox>("StudioFindScope")!.SelectedIndex;
    private SourceSearchOptions FindSettings=>new(this.FindControl<MenuItem>("StudioFindMatchCase")!.IsChecked==true,this.FindControl<MenuItem>("StudioFindWholeWord")!.IsChecked==true,this.FindControl<MenuItem>("StudioFindRegex")!.IsChecked==true);
    private bool FindRendered=>this.FindControl<ComboBox>("StudioFindRepresentation")!.SelectedIndex==1;
    private string FindContext=>Session.ChangeVersion+":"+State.ActiveSide+":"+State.ActivePath+":"+State.PdfFocused+":"+FindScope+":"+FindRendered+":"+FindSettings;
    private void CancelFind()
    {_findGeneration++;_findCancellation?.Cancel();_findCancellation?.Dispose();_findCancellation=null;}

    private void QueueFind(bool force=false)
    {
        if(Mockup||Session==null||_closed||_navigatingFind)return;
        if(!force&&(_findContext==FindContext||!ToolPaneSelected("find")))return;
        this.FindControl<ComboBox>("StudioFindRepresentation")!.IsEnabled=FindScope!=2;
        this.FindControl<Button>("StudioFindOptions")!.IsEnabled=FindScope!=2;
        _findContext=FindContext;CancelFind();
        _findCancellation=new();FindTask=RunFindAsync(_findGeneration,_findCancellation.Token);
    }

    private async Task RunFindAsync(int generation,CancellationToken ct)
    {
        try
        {
            _findReplacementComplete=false;SetFindResults([],"Searching… · local processing");
            var query=this.FindControl<TextBox>("StudioFind")!.Text??"";
            if(query.Length==0)
            {
                if(FindScope==2)
                {
                    _findAppliedChangeQuery="";
                    _syncingChangeSearch=true;
                    try{this.FindControl<TextBox>("StudioChangeSearch")!.Text="";FilterLiveChanges();}finally{_syncingChangeSearch=false;}
                }
                var targetCaption=FindScope==2?"Changes":FindScope==1?"Revision EPUB":"Current document · "+State.ActiveSide+" · "+(State.ActivePath??"no book selected");
                SetFindResults([],targetCaption+" · enter text. "+(FindScope==2?"Committed change excerpt":FindRendered?"Rendered proofreading text":"Raw-source")+" search · "+(FindScope==2?"Ignore case":FindSettings.Description));return;
            }
            await Task.Delay(180,ct);ct.ThrowIfCancellationRequested();
            var scope=FindScope;var rendered=FindRendered;var settings=FindSettings;_findSession=Session;_findBooks.Clear();
            if(scope==2)
            {
                if(_liveComparison==null){SetFindResults([],"Changes · open an original and revision to compare first.");return;}
                _findAppliedChangeQuery=query;_syncingChangeSearch=true;
                try{this.FindControl<TextBox>("StudioChangeSearch")!.Text=query;FilterLiveChanges();}finally{_syncingChangeSearch=false;}
                var changes=this.FindControl<ListBox>("StudioChanges")!.Items.OfType<TextChange>().Select(c=>
                    new FindPanelResult(c.BeforeText+" → "+c.AfterText,$"Change {c.Number} · {c.Kind} · {ContentScopeLabel(Session.Project.Options.Scope)}",c)).ToArray();
                var filter=this.FindControl<ComboBox>("StudioReviewFilter")!.SelectedItem;
                ct.ThrowIfCancellationRequested();
                SetFindResults(changes,$"Changes · {filter} filter · {changes.Length} results · excerpts from committed comparison");return;
            }
            var inputs=new List<SourceSearchInput>();var unreadable=new List<string>();var resources=new Dictionary<BookSide,IReadOnlyDictionary<string,byte[]>>();string target;
            void Add(BookSide side,Book book,string path)
            {
                try
                {
                    _findBooks[side]=book;
                    var buffer=Session.Buffers.FirstOrDefault(b=>b.Side==side&&b.Path==path);var document=book.AllDocuments.FirstOrDefault(d=>d.Path==path);
                    if(rendered&&(document==null||buffer?.Error!=null)){unreadable.Add(path+": "+(document==null?"Rendered search requires HTML/XHTML content.":"Invalid source draft; rendered search is unavailable."));return;}
                    if(rendered&&!resources.ContainsKey(side))resources[side]=new Dictionary<string,byte[]>(book.Resources,StringComparer.Ordinal);
                    inputs.Add(new(side,path,buffer?.Draft??document?.Serialize()??Book.Decode(book.Resources[path]),side==BookSide.Original||document==null) {RequireXhtml=book.IsEpub&&document!=null});
                }
                catch(Exception ex) when(ex is ArgumentException or System.Text.DecoderFallbackException or InvalidDataException){unreadable.Add(path+": "+ex.Message);}
            }
            if(scope==0)
            {
                var book=Session.BookFor(State.ActiveSide);
                if(State.PdfFocused||book==null||State.ActivePath==null){SetFindResults([],"Current document · select an original/revision book source first. PDF is not a text search target.");return;}
                target=$"Current document · {State.ActiveSide} · {State.ActivePath}";Add(State.ActiveSide,book,State.ActivePath);
            }
            else
            {
                var book=Session.Project.After;
                if(book==null){SetFindResults([],"Revision EPUB · open a revision first.");return;}
                target="Revision EPUB · "+book.Name;
                foreach(var resource in book.GetResourceCatalog().Where(r=>rendered?r.IsContent:r.IsText))Add(BookSide.Revision,book,resource.Path);
            }
            var result=rendered?await FindRenderedSnapshotAsync(inputs,query,resources,settings,ct):await Task.Run(()=>SourceSearch.Find(inputs,query,ct:ct,options:settings),ct);
            if(generation!=_findGeneration||_closed)return;
            unreadable.AddRange(result.SkippedResources);_findReplacementComplete=!result.Truncated&&result.Unmapped==0&&unreadable.Count==0;
            var rows=result.Matches.Select(m=>new FindPanelResult(m.Excerpt,$"{m.Document.Side} · {m.Document.Path} · {m.Line}:{m.Column} · {(m.Document.ReadOnly?"Read-only":"Revision source")}"+(m.Selection?.Anchor.BlockIndex is {} block?$" · block {block+1}, text {m.Selection.Anchor.TextOffset+1}":""),m)).ToArray();
            var status=target+$" · {rows.Length}"+(result.Truncated?"+":"")+" results · "+(rendered?"rendered proofreading text from valid sources/drafts · opens active editor (Code range may include markup)":"raw source including drafts · opens Code");
            if(result.Unmapped>0)status+=$" · {result.Unmapped} matches cross file/generated boundaries or lack reliable source ranges";
            if(unreadable.Count>0)status+=$" · {unreadable.Count} "+(rendered?"skipped resources":"unreadable resources");
            status+=" · "+settings.Description;
            SetFindResults(rows,status);ToolTip.SetTip(this.FindControl<TextBlock>("StudioFindStatus")!,status+(unreadable.Count>0?"\n"+string.Join("\n",unreadable):""));
        }
        catch(OperationCanceledException){ }
        catch(Exception ex){if(generation==_findGeneration&&!_closed)SetFindResults([],"Search failed: "+ex.Message);}
    }

    private async Task<SourceSearchResult> FindRenderedSnapshotAsync(IReadOnlyList<SourceSearchInput> inputs,string query,IReadOnlyDictionary<BookSide,IReadOnlyDictionary<string,byte[]>> resources,SourceSearchOptions settings,CancellationToken ct)
    {
        await _renderedFindGate.WaitAsync(ct);
        try{return await Task.Run(()=>SourceSearch.FindRendered(inputs,query,resources,ct:ct,options:settings),ct);}
        finally{_renderedFindGate.Release();}
    }

    private void SetFindResults(FindPanelResult[] results,string status)
    {
        _settingFindResults=true;
        try{var list=this.FindControl<ListBox>("StudioFindResults")!;list.ItemsSource=results;list.SelectedIndex=-1;}finally{_settingFindResults=false;}
        var label=this.FindControl<TextBlock>("StudioFindStatus")!;label.Text=status;AutomationProperties.SetName(label,status);ToolTip.SetTip(label,status);
        foreach(var id in new[]{"find-previous","find-next"})foreach(var control in Commands.GetValueOrDefault(id)??[])control.IsEnabled=results.Length>0;
    }

    private async Task MoveFindAsync(int direction)
    {
        await FindTask;var list=this.FindControl<ListBox>("StudioFindResults")!;
        if(list.ItemCount==0){QueueFind(true);await FindTask;if(list.ItemCount==0)return;}
        _settingFindResults=true;
        try{list.SelectedIndex=list.SelectedIndex<0?(direction<0?list.ItemCount-1:0):(list.SelectedIndex+direction+list.ItemCount)%list.ItemCount;}
        finally{_settingFindResults=false;}
        await NavigateFindResultAsync();
    }

    private async Task NavigateFindResultAsync()
    {
        if(FileWriteInProgress||!ReferenceEquals(_findSession,Session))return;
        var result=this.FindControl<ListBox>("StudioFindResults")!.SelectedItem as FindPanelResult;if(result==null)return;
        _navigatingFind=true;
        try
        {
            if(result.Target is TextChange change)
            {
                var current=this.FindControl<ListBox>("StudioChanges")!.Items.OfType<TextChange>().FirstOrDefault(c=>c.Fingerprint==change.Fingerprint);
                if(current==null){QueueFind(true);GlobalStatus.Text="Search results changed; run Find again.";return;}
                await FocusToolAsync("focus-changes");this.FindControl<ListBox>("StudioChanges")!.SelectedItem=current;return;
            }
            if(result.Target is not SourceSearchMatch hit)return;
            var buffer=Session.Open(hit.Document.Side,hit.Document.Path);
            if(buffer.Draft!=hit.Document.Source){GlobalStatus.Text="The source changed since this search. Run Find again.";return;}
            if(hit.Selection!=null)
            {
                if(!ReferenceEquals(_findBooks.GetValueOrDefault(hit.Document.Side),Session.BookFor(hit.Document.Side))){GlobalStatus.Text="The book changed since rendered search. Run Find again.";return;}
                await NavigateRenderedFindAsync(hit,buffer);return;
            }
            State.ViewFor(hit.Document.Side,hit.Document.Path).Editor=EditorView.Code;
            await OpenExplorerLocationAsync(new DocumentLocation(hit.Document.Side,hit.Document.Path){SourceOffset=hit.Offset});
            var editor=CodeEditors[hit.Document.Side+":"+hit.Document.Path];editor.Select(hit.Offset,hit.Length);editor.TextArea.Focus();RevealCodeCaret(hit.Document.Side,editor);
            GlobalStatus.Text=$"{hit.Document.Side} · {hit.Document.Path} · source match {hit.Line}:{hit.Column}";
        }
        finally{_navigatingFind=false;_findContext=FindContext;}
    }

    private async Task NavigateRenderedFindAsync(SourceSearchMatch hit,SourceBuffer buffer)
    {
        var selection=hit.Selection!;var side=hit.Document.Side;var path=hit.Document.Path;var view=State.ViewFor(side,path);
        if(view.Editor==null)
        {
            var previous=State.ActiveResources.GetValueOrDefault(side);var prior=previous==null?null:State.ViewFor(side,previous);
            view.Editor=prior?.Editor??(State.ActiveSide==side?State.Editor:EditorView.Design);view.ActiveSubview=prior?.ActiveSubview??EditorView.Design;
        }
        var renderer=view.Editor==EditorView.Code?EditorView.Code:view.Editor==EditorView.Design?EditorView.Design:view.ActiveSubview;
        await OpenExplorerLocationAsync(selection.Anchor);
        if(buffer.Draft!=hit.Document.Source)return;
        var restoring=_restoringLocations;_restoringLocations=true;
        try
        {
            view.Selection=selection;view.Position=selection.Active;view.SelectionStart=hit.Offset;view.SelectionEnd=hit.Offset+hit.Length;view.ActiveSubview=renderer;
            if(CodeEditors.TryGetValue(side+":"+path,out var code))
            {
                RestoreCodeSelection(buffer,code,view);RevealCodeCaret(side,code);
                if(renderer==EditorView.Code)code.TextArea.Focus();
            }
            HighlightDesignSelection(buffer,true,expandCaretElement:false);
            if(renderer==EditorView.Design&&selection.Active.BlockIndex is {} active&&_designAnchors.TryGetValue((side,path,active),out var target))
            {
                var display=target as SelectableTextBlock??(target as Grid)?.Children.OfType<SelectableTextBlock>().FirstOrDefault();display?.Focus();
            }
        }
        finally{_restoringLocations=restoring;}
        if(selection.Active.BlockIndex is {} block){StyleSelection=new(side,path,block,buffer.Revision);UpdateStyleInspector();}
        StoreReading(new(selection.Active));SuppressBookRevealReads(side);NavigationChanged(side,false,true);UpdateDocumentStatus();
        GlobalStatus.Text=$"{side} · {path} · rendered text match · {view.Editor} · source {hit.Line}:{hit.Column}";
    }

    private bool _findReplacementComplete;
    private DraftReplacementPlan? _replacementUndo;

    private async Task PreviewFindReplacementAsync(bool all)
    {
        await FindTask;
        if(!ReferenceEquals(_findSession,Session))throw new InvalidOperationException("Run Find in the current session before replacing.");
        if(all&&!_findReplacementComplete)throw new InvalidOperationException("Replace all requires complete results without truncation, skipped resources or cross-file/unmapped matches. Narrow the search and retry.");
        var list=this.FindControl<ListBox>("StudioFindResults")!;
        var hits=(all?list.Items.OfType<FindPanelResult>():list.SelectedItem is FindPanelResult selected?[selected]:Array.Empty<FindPanelResult>()).Select(row=>row.Target).OfType<SourceSearchMatch>().ToArray();
        var plan=Session.PreviewReplacement(hits,this.FindControl<TextBox>("StudioReplace")!.Text??"");
        var dialog=new Window {Name="StudioReplacementPreview",Title="Preview replacement",Width=900,Height=620,MinWidth=600,MinHeight=400,WindowStartupLocation=WindowStartupLocation.CenterOwner,Classes={"studio"}};
        var names=new NameScope();NameScope.SetNameScope(dialog,names);var pages=new TabControl();
        foreach(var edit in plan.Edits)
        {
            var grid=new Grid {ColumnDefinitions=new("*,*"),Margin=new Thickness(8)};
            var before=new TextBox {Text=edit.Before,IsReadOnly=true,AcceptsReturn=true,TextWrapping=TextWrapping.Wrap,PlaceholderText="Before",Margin=new Thickness(0,0,4,0)};AutomationProperties.SetName(before,"Before · "+edit.Path);grid.Children.Add(before);
            var after=new TextBox {Text=edit.After,IsReadOnly=true,AcceptsReturn=true,TextWrapping=TextWrapping.Wrap,PlaceholderText="After",Margin=new Thickness(4,0,0,0)};AutomationProperties.SetName(after,"After · "+edit.Path);Grid.SetColumn(after,1);grid.Children.Add(after);
            var first=0;while(first<edit.Before.Length&&first<edit.After.Length&&edit.Before[first]==edit.After[first])first++;before.CaretIndex=Math.Min(first,edit.Before.Length);after.CaretIndex=Math.Min(first,edit.After.Length);
            pages.Items.Add(new TabItem {Header=edit.Path+$" · {edit.Matches}",Content=grid});
        }
        var apply=new Button {Name="StudioConfirmReplacement",Content="Apply to drafts",IsDefault=true};var cancel=new Button {Name="StudioCancelReplacement",Content="Cancel",IsCancel=true};
        names.Register(apply.Name!,apply);names.Register(cancel.Name!,cancel);apply.Click+=(_,_)=>dialog.Close(true);cancel.Click+=(_,_)=>dialog.Close(false);
        var layout=new Grid {RowDefinitions=new("Auto,*,Auto"),Margin=new Thickness(12)};
        layout.Children.Add(new TextBlock {Text=$"{plan.Matches} matches · {plan.Edits.Count} files · Before / After · literal replacement text (no regex substitution)\nChanges remain source drafts. Undo replacement restores this entire batch; Apply drafts commits it.",TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,0,0,8)});
        Grid.SetRow(pages,1);layout.Children.Add(pages);var buttons=new StackPanel {Orientation=Avalonia.Layout.Orientation.Horizontal,Spacing=8,HorizontalAlignment=Avalonia.Layout.HorizontalAlignment.Right,Children={cancel,apply}};Grid.SetRow(buttons,2);layout.Children.Add(buttons);dialog.Content=layout;
        if(!await dialog.ShowDialog<bool>(this))return;
        _replacementUndo=Session.ApplyReplacement(plan);UpdateReplacementUndo();await RefreshLiveAsync();QueueFind(true);
        GlobalStatus.Text=$"Replaced {plan.Matches} matches in {plan.Edits.Count} revision draft files · Undo replacement restores the batch";
    }

    private async Task UndoFindReplacementAsync()
    {
        if(_replacementUndo==null)return;
        Session.ApplyReplacement(_replacementUndo);_replacementUndo=null;UpdateReplacementUndo();await RefreshLiveAsync();QueueFind(true);GlobalStatus.Text="Replacement batch undone · other drafts retained";
    }
    private void UpdateReplacementUndo()
    {foreach(var control in Commands.GetValueOrDefault("undo-replacement")??[])control.IsEnabled=_replacementUndo!=null;}
}
