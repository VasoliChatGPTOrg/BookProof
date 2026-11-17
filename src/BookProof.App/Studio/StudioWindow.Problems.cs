using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Media;
using BookProof.Core;

namespace BookProof.App;

public sealed partial class StudioWindow
{
    private bool _settingProblems;
    internal Task ProblemNavigationTask {get;private set;}=Task.CompletedTask;
    private static string ProblemSeverity(InspectionRow row)=>row.Severity switch {"Error"=>"Error","Warning"=>"Warning",_=>"Suggestion"};
    private static string ProblemDescription(InspectionRow row)=>$"{ProblemSeverity(row)} · {row.Value} · Rule: {row.Name} · {row.Source?.Location??row.Location}";
    private Control BuildProblems()
    {
        var list=Named("StudioProblems",new ListBox {MinHeight=80,MaxHeight=260,ItemTemplate=new FuncDataTemplate<InspectionRow>((row,_)=>
        {
            if(row==null)return new TextBlock();
            var severity=ProblemSeverity(row);var panel=new StackPanel {Spacing=4,Margin=new Thickness(8),Children={
                Row(Glyph(severity=="Error"?"error":severity=="Warning"?"warning":"info",severity=="Error"?"danger":severity=="Warning"?"warning":null),Text(severity,"strong")),
                new TextBlock {Text=row.Value,TextWrapping=TextWrapping.Wrap},
                new TextBlock {Text="Rule: "+row.Name,TextWrapping=TextWrapping.Wrap},
                new TextBlock {Text=row.Source?.Location??row.Location+" · book-wide finding",TextWrapping=TextWrapping.Wrap,Classes={"studio-muted"}}}};
            if(row.Detail.Length>0)panel.Children.Add(new Expander {Header="Details",Content=new SelectableTextBlock {Text=row.Detail,TextWrapping=TextWrapping.Wrap}});
            AutomationProperties.SetName(panel,ProblemDescription(row));ToolTip.SetTip(panel,ProblemDescription(row));return panel;
        })});
        AutomationProperties.SetName(list,"Validation problems");AutomationProperties.SetHelpText(list,"Errors, warnings and suggestions from committed content. Press Enter or double-click to open the checked source. Pending drafts are retained.");
        void Navigate(){if(list.SelectedItem is InspectionRow row)ProblemNavigationTask=NavigateProblemAsync(row);}
        list.KeyDown+=(_,e)=>{if(e.Key==Key.Enter){e.Handled=true;Navigate();}};
        list.DoubleTapped+=(_,e)=>{e.Handled=true;Navigate();};
        var filter=Named("StudioProblemFilter",new ComboBox {ItemsSource=new[]{"All severities","Errors","Warnings","Suggestions"},SelectedIndex=0,Width=145});
        AutomationProperties.SetName(filter,"Filter validation problems by severity");filter.SelectionChanged+=(_,_)=>{if(!_settingProblems)UpdateProblems();};
        var open=Named("StudioProblemOpenSource",new Button {Content="Open source",IsEnabled=false});open.Click+=(_,_)=>Navigate();
        AutomationProperties.SetName(open,"Open selected problem source");
        list.SelectionChanged+=(_,_)=>{if(!_settingProblems)open.IsEnabled=list.SelectedItem is InspectionRow {Source:not null};};
        var toolbar=new WrapPanel {Orientation=Avalonia.Layout.Orientation.Horizontal,Margin=new Thickness(8,0,8,4),Children={filter,open,Named("StudioProblemCounts",new TextBlock {Margin=new Thickness(8,7,0,0),Classes={"studio-muted"}})}};
        return new Grid {RowDefinitions=new("Auto,*"),MinHeight=130,MaxHeight=320,Children={toolbar,At(list,1)}};
    }
    private void UpdateProblems()
    {
        var list=this.FindControl<ListBox>("StudioProblems")!;var selected=list.SelectedItem as InspectionRow;
        var filter=this.FindControl<ComboBox>("StudioProblemFilter")!;var severity=filter.SelectedIndex switch {1=>"Error",2=>"Warning",3=>"Suggestion",_=>null};
        _settingProblems=true;
        try
        {
            var rows=_analysis.Validation.Issues.Where(row=>severity==null||ProblemSeverity(row)==severity).OrderBy(row=>ProblemSeverity(row) switch {"Error"=>0,"Warning"=>1,_=>2}).ToArray();
            list.SelectedItem=null;list.ItemsSource=rows;list.SelectedItem=rows.FirstOrDefault(row=>row==selected);
            this.FindControl<Button>("StudioProblemOpenSource")!.IsEnabled=list.SelectedItem is InspectionRow {Source:not null};
            var counts=this.FindControl<TextBlock>("StudioProblemCounts")!;
            counts.Text=_analysis.Validation.Failure!=null?"Validation failed · results unavailable":Session.Project.After==null?"No revision validated":_analysis.Validation.Version<0?"Validation pending":
                $"{_analysis.Validation.Issues.Count(row=>ProblemSeverity(row)=="Error")} errors · {_analysis.Validation.Issues.Count(row=>ProblemSeverity(row)=="Warning")} warnings · {_analysis.Validation.Issues.Count(row=>ProblemSeverity(row)=="Suggestion")} suggestions";
            AutomationProperties.SetName(counts,counts.Text);
        }
        finally{_settingProblems=false;}
    }
    internal async Task NavigateProblemAsync(InspectionRow row)
    {
        if(FileWriteInProgress||_closed)return;var session=Session;
        try
        {
            if(!_analysis.Validation.Issues.Any(current=>ReferenceEquals(current,row))||!ReferenceEquals(_analysis.Validation.Revision,Session.Project.After)||!ReferenceEquals(_analysis.Validation.Original,Session.Project.Before)||_analysis.Validation.Profile!=ValidationProfileKey())
            {GlobalStatus.Text="Validation problem is stale; run Validation and select the current finding.";return;}
            if(row.Source is not {} source){GlobalStatus.Text="This is a book-wide finding without one source location. Review its rule and details.";return;}
            var book=Session.BookFor(source.Side);var document=book?.AllDocuments.FirstOrDefault(d=>d.Path==source.Path);
            var currentSource=document?.Serialize()??(book?.Resources.TryGetValue(source.Path,out var bytes)==true?Book.Decode(bytes):null);
            if(currentSource!=source.Text){GlobalStatus.Text="Validation source changed; run Validation before navigating this finding.";return;}
            var buffer=Session.Open(source.Side,source.Path);
            if(buffer.Draft!=source.Text){GlobalStatus.Text="This finding describes committed content; its source has a pending draft. Apply or discard that draft and run Validation, or use its current source syntax diagnostics.";return;}
            State.ViewFor(source.Side,source.Path).Editor=EditorView.Code;
            await OpenExplorerLocationAsync(new DocumentLocation(source.Side,source.Path){SourceOffset=source.Offset??0});
            if(_closed||!ReferenceEquals(session,Session)||!ReferenceEquals(book,Session.BookFor(source.Side))||buffer.Draft!=source.Text||!CodeEditors.TryGetValue(source.Side+":"+source.Path,out var editor))return;
            var offset=source.Offset??0;editor.Select(offset,source.Length);editor.CaretOffset=offset+source.Length;editor.TextArea.Focus();RevealCodeCaret(source.Side,editor);
            GlobalStatus.Text=source.Location+(source.Offset.HasValue?" · checked source selected":" · resource opened; no exact range reported");
        }
        catch(Exception ex){GlobalStatus.Text="Could not open validation problem: "+ex.Message;}
    }
}
