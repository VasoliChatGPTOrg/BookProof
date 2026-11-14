using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Media;
using BookProof.Core;

namespace BookProof.App;

internal sealed record FindPanelResult(string Excerpt,string Location,object Target);

public sealed partial class StudioWindow
{
    private CancellationTokenSource? _findCancellation;
    private int _findGeneration;
    private bool _settingFindResults,_navigatingFind,_syncingChangeSearch;
    private string? _findContext;
    private string? _findAppliedChangeQuery;
    private EditingSession? _findSession;
    internal Task FindTask {get;private set;}=Task.CompletedTask;

    private void EnsureFindPaneSpace()
    {
        if(DocumentHost.Content is Grid document&&document.RowDefinitions[4].Height.Value<240)
            document.RowDefinitions[4].Height=new GridLength(240);
    }

    private Control BuildFindPanel()
    {
        var scope=Named("StudioFindScope",new ComboBox {ItemsSource=new[]{"Current document","Revision EPUB","Changes"},SelectedIndex=0,Width=155});
        AutomationProperties.SetName(scope,"Search target");
        var results=Named("StudioFindResults",new ListBox {ItemTemplate=new FuncDataTemplate<FindPanelResult>((hit,_)=>hit==null?new TextBlock():
            new StackPanel {Spacing=2,Margin=new Thickness(6,3),Children={new TextBlock {Text=hit.Excerpt,TextTrimming=TextTrimming.CharacterEllipsis},Text(hit.Location,"muted")} })});
        AutomationProperties.SetName(results,"Find results");
        var layout=new Grid {RowDefinitions=new("Auto,Auto,*,Auto"),Margin=new Thickness(8)};
        layout.Children.Add(Wrap(Named("StudioFind",Field("Find…",170)),scope,Cmd("find-run","Find","search"),IconCommand("find-previous","Previous result","previous"),IconCommand("find-next","Next result","next")));
        Place(layout,Named("StudioFindStatus",new TextBlock {Text="Select a search target and enter text.",TextWrapping=TextWrapping.Wrap,Classes={"studio-muted"}}),1);
        Place(layout,results,2);
        var replace=Named("StudioReplace",Field("Replace…",170));replace.IsEnabled=false;
        var replaceOne=Cmd("replace","Replace","replace");var replaceAll=Cmd("replace-all","Replace all");replaceOne.IsEnabled=replaceAll.IsEnabled=false;
        Place(layout,new Expander {Header="Replacement tools",Content=Wrap(replace,replaceOne,replaceAll),IsEnabled=false},3);
        return layout;
    }

    private void AttachFindActions()
    {
        this.FindControl<TextBox>("StudioFind")!.TextChanged+=(_,_)=>QueueFind(true);
        this.FindControl<ComboBox>("StudioFindScope")!.SelectionChanged+=(_,_)=>QueueFind(true);
        var tabs=this.FindControl<TabControl>("StudioToolTabs")!;
        tabs.SelectionChanged+=(_,e)=>{if(ReferenceEquals(e.Source,tabs)&&tabs.SelectedIndex==2){EnsureFindPaneSpace();QueueFind(true);}};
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
    private string FindContext=>State.ActiveSide+":"+State.ActivePath+":"+State.PdfFocused+":"+FindScope;
    private void CancelFind()
    {_findGeneration++;_findCancellation?.Cancel();_findCancellation?.Dispose();_findCancellation=null;}

    private void QueueFind(bool force=false)
    {
        if(Mockup||Session==null||_closed||_navigatingFind)return;
        if(!force&&(_findContext==FindContext||this.FindControl<TabControl>("StudioToolTabs")!.SelectedIndex!=2))return;
        _findContext=FindContext;CancelFind();
        _findCancellation=new();FindTask=RunFindAsync(_findGeneration,_findCancellation.Token);
    }

    private async Task RunFindAsync(int generation,CancellationToken ct)
    {
        try
        {
            SetFindResults([],"Searching… · local processing");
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
                SetFindResults([],targetCaption+" · enter text. Raw-source search ignores case.");return;
            }
            await Task.Delay(180,ct);ct.ThrowIfCancellationRequested();
            var scope=FindScope;_findSession=Session;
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
            var inputs=new List<SourceSearchInput>();var unreadable=new List<string>();string target;
            void Add(BookSide side,Book book,string path)
            {
                try
                {
                    var buffer=Session.Buffers.FirstOrDefault(b=>b.Side==side&&b.Path==path);var document=book.AllDocuments.FirstOrDefault(d=>d.Path==path);
                    inputs.Add(new(side,path,buffer?.Draft??document?.Serialize()??Book.Decode(book.Resources[path]),side==BookSide.Original||document==null));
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
                foreach(var resource in book.GetResourceCatalog().Where(r=>r.IsText))Add(BookSide.Revision,book,resource.Path);
            }
            var result=await Task.Run(()=>SourceSearch.Find(inputs,query,ct:ct),ct);
            if(generation!=_findGeneration||_closed)return;
            var rows=result.Matches.Select(m=>new FindPanelResult(m.Excerpt,$"{m.Document.Side} · {m.Document.Path} · {m.Line}:{m.Column} · {(m.Document.ReadOnly?"Read-only":"Revision source")}",m)).ToArray();
            var status=target+$" · {rows.Length}"+(result.Truncated?"+":"")+" results · raw source including drafts · opens Code";
            if(unreadable.Count>0)status+=$" · {unreadable.Count} unreadable resources";
            SetFindResults(rows,status);ToolTip.SetTip(this.FindControl<TextBlock>("StudioFindStatus")!,status+(unreadable.Count>0?"\n"+string.Join("\n",unreadable):""));
        }
        catch(OperationCanceledException){ }
        catch(Exception ex){if(generation==_findGeneration&&!_closed)SetFindResults([],"Search failed: "+ex.Message);}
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
            State.Scope=BookViewScope.CurrentHtml;State.ViewFor(hit.Document.Side,hit.Document.Path).Editor=EditorView.Code;
            await OpenExplorerLocationAsync(new DocumentLocation(hit.Document.Side,hit.Document.Path){SourceOffset=hit.Offset});
            var editor=CodeEditors[hit.Document.Side+":"+hit.Document.Path];editor.Select(hit.Offset,hit.Length);editor.ScrollToLine(hit.Line);editor.TextArea.Focus();
            GlobalStatus.Text=$"{hit.Document.Side} · {hit.Document.Path} · source match {hit.Line}:{hit.Column}";
        }
        finally{_navigatingFind=false;_findContext=FindContext;}
    }
}
