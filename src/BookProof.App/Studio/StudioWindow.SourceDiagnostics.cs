using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Media;
using BookProof.Core;

namespace BookProof.App;

internal sealed record SourceDiagnosticRow(SourceBuffer Buffer,string Source,SourceDiagnostic Diagnostic,bool IsDraft)
{
    public BookSide Side=>Buffer.Side;
    public string Path=>Buffer.Path;
    public override string ToString()=>$"{(IsDraft?"Draft":"Committed source")} · {Side} · {Path} · {Diagnostic.Line}:{Diagnostic.Column} · {Diagnostic.Rule} · {Diagnostic.Message}";
}
public sealed partial class StudioWindow
{
    private bool _settingSourceDiagnostics;
    internal Task DiagnosticNavigationTask {get;private set;}=Task.CompletedTask;
    private Control BuildSourceDiagnostics()
    {
        var list=Named("StudioSourceDiagnostics",new ListBox {MaxHeight=150,MinHeight=48,ItemTemplate=new FuncDataTemplate<SourceDiagnosticRow>((row,_)=>
        {
            if(row==null)return new TextBlock();
            var text=new TextBlock {Text=row.ToString(),TextWrapping=TextWrapping.Wrap,Margin=new Thickness(6,3)};AutomationProperties.SetName(text,row.ToString());ToolTip.SetTip(text,row.ToString());return text;
        })});AutomationProperties.SetName(list,"Source syntax diagnostics");
        list.SelectionChanged+=(_,_)=>{if(!_settingSourceDiagnostics&&list.SelectedItem is SourceDiagnosticRow row)DiagnosticNavigationTask=NavigateSourceDiagnosticAsync(row);};
        return Named("StudioSourceDiagnosticsPanel",new StackPanel {IsVisible=false,Children={new TextBlock {Text="Source syntax errors · select to open the exact range. Draft/committed labels identify the checked text; profile checks remain separate.",TextWrapping=TextWrapping.Wrap,Margin=new Thickness(8,0)},list}});
    }
    private void UpdateSourceDiagnostics()
    {
        var list=this.FindControl<ListBox>("StudioSourceDiagnostics")!;var old=list.SelectedItem as SourceDiagnosticRow;
        var rows=Session.Buffers.Where(b=>b.Diagnostic!=null).OrderBy(b=>b.Path,StringComparer.Ordinal).Select(b=>new SourceDiagnosticRow(b,b.Draft,b.Diagnostic!,b.Modified)).ToArray();
        _settingSourceDiagnostics=true;
        try{list.ItemsSource=rows;list.SelectedItem=rows.FirstOrDefault(r=>r==old);}finally{_settingSourceDiagnostics=false;}
        this.FindControl<StackPanel>("StudioSourceDiagnosticsPanel")!.IsVisible=rows.Length>0;
    }
    internal async Task NavigateSourceDiagnosticAsync(SourceDiagnosticRow row)
    {
        if(FileWriteInProgress||_closed)return;var session=Session;
        try
        {
            var buffer=Session.Buffers.FirstOrDefault(b=>b.Side==row.Side&&b.Path==row.Path);
            if(buffer==null||!ReferenceEquals(buffer,row.Buffer)||buffer.Draft!=row.Source||buffer.Diagnostic!=row.Diagnostic){GlobalStatus.Text="Source diagnostic is stale; select the current error.";return;}
            State.ViewFor(row.Side,row.Path).Editor=EditorView.Code;
            await OpenExplorerLocationAsync(new DocumentLocation(row.Side,row.Path){SourceOffset=row.Diagnostic.Offset});
            if(!ReferenceEquals(session,Session)||buffer.Draft!=row.Source||!CodeEditors.TryGetValue(row.Side+":"+row.Path,out var editor))return;
            editor.Select(row.Diagnostic.Offset,row.Diagnostic.Length);editor.CaretOffset=row.Diagnostic.Offset+row.Diagnostic.Length;editor.TextArea.Focus();RevealCodeCaret(row.Side,editor);
            GlobalStatus.Text=$"{row.Side} · {row.Path} · source error {row.Diagnostic.Line}:{row.Diagnostic.Column}";
        }
        catch(Exception ex){GlobalStatus.Text="Could not open source diagnostic: "+ex.Message;}
    }
}
