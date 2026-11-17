using System.Reflection;
using System.Runtime.Versioning;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Interactivity;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Avalonia.Controls.Documents;
using BookProof.App;
using BookProof.Core;

[assembly: SupportedOSPlatform("linux")]
[assembly: SupportedOSPlatform("windows")]
[assembly: SupportedOSPlatform("macos")]

if(args.Length==4&&args[0]=="--crash-probe")return CrashReportChecks.Probe(args);

var failed = 0;
var passed = 0;
var temp = Path.Combine(Path.GetTempPath(), "bookproof-ui-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(temp);
Environment.SetEnvironmentVariable("XDG_DATA_HOME", temp);
BookProof.App.App.ConfigureFonts(AppBuilder.Configure<BookProof.App.App>().UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false }).UseSkia()).SetupWithoutStarting();
var root = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../"));
if(args.Length==2&&args[0]=="--capture-dark-workspaces")
{
    try{WorkspaceCapture.Run(args[1]);return 0;}
    finally{Directory.Delete(temp,true);}
}
var project = new ReviewProject
{
    Before = Task.Run(() => Book.LoadAsync(Path.Combine(root, "samples/original.html"))).GetAwaiter().GetResult(),
    After = Task.Run(() => Book.LoadAsync(Path.Combine(root, "samples/revision.epub"))).GetAwaiter().GetResult(),
};
var window = (StudioWindow)BookProof.App.App.CreateMainWindow([]);
window.Show();
Pump(window.LoadBookAsync(BookSide.Original,project.Before!));
Pump(window.LoadBookAsync(BookSide.Revision,project.After!));

foreach(var scenario in new[]{"startup","ui","thread","task"})
    Test("Crash report captures "+scenario+" failures in a child process",()=>CrashReportChecks.Check(scenario,temp));
Test("Crash report falls back when the application folder is not writable",()=>CrashReportChecks.Check("startup",temp,true));

Test("Application assembly no longer contains the legacy GUI", () =>
{
    Check(typeof(StudioWindow).Assembly.GetType("BookProof.App.MainWindow")==null);
    Check(!Avalonia.Platform.AssetLoader.Exists(new Uri("avares://BookProof/MainWindow.axaml")));
    Check(BookProof.App.App.CreateMainWindow([]) is StudioWindow {Mockup:false});
});
Test("Long titles and resource paths remain bounded accessible and nonoverlapping across themes widths and three sources", () =>
{
    var title=string.Join(" — ",Enumerable.Repeat("A very long editorial project title",60))+"\nA second metadata line";var name=new string('b',220)+".epub";var path=new string('d',100)+"/"+new string('f',190)+".xhtml";
    var book=Task.Run(async()=>
    {
        var input=NavigationBook();var package=Book.ReadXml(input.Resources[input.PackagePath!]);var ns=package.Root!.Name.Namespace;package.Descendants().First(e=>e.Name.LocalName=="title").Value=title;
        package.Descendants(ns+"manifest").Single().Add(new System.Xml.Linq.XElement(ns+"item",new System.Xml.Linq.XAttribute("id","long-chrome"),new System.Xml.Linq.XAttribute("href",path),new System.Xml.Linq.XAttribute("media-type","application/xhtml+xml")));
        package.Descendants(ns+"spine").Single().Add(new System.Xml.Linq.XElement(ns+"itemref",new System.Xml.Linq.XAttribute("idref","long-chrome")));
        input.Resources[input.PackagePath!]=System.Text.Encoding.UTF8.GetBytes(package.ToString());input.Resources[path]=System.Text.Encoding.UTF8.GetBytes("<html xmlns='http://www.w3.org/1999/xhtml'><head><title>Long path</title></head><body><p>Keep this draft intact.</p></body></html>");
        return await Book.LoadBytesAsync(name,await input.ExportBytesAsync());
    }).GetAwaiter().GetResult();
    var studio=new StudioWindow("edit",false);studio.Show();Pump(studio.LoadBookAsync(BookSide.Original,Task.Run(()=>Book.LoadBytesAsync("original-"+name,book.OriginalBytes)).GetAwaiter().GetResult()));Pump(studio.LoadBookAsync(BookSide.Revision,book));Pump(studio.ExecuteAsync("mode-edit"));
    studio.ActivateBookSource(BookSide.Revision,path);Pump(studio.ExecuteAsync("view-code"));var buffer=studio.Session.Open(BookSide.Revision,path);studio.Session.UpdateDraft(buffer,buffer.Draft+"<!-- retained long-path draft -->");var draft=buffer.Draft;var baseline=book.Resources.ToDictionary(r=>r.Key,r=>r.Value.ToArray());
    Rect Bounds(Control control)=>new(control.TranslatePoint(default,studio)!.Value,control.Bounds.Size);
    foreach(var theme in new[]{"theme-light","theme-dark"})foreach(var width in new[]{980,1480})
    {
        Pump(studio.ExecuteAsync(theme));studio.Width=width;studio.Height=800;Dispatcher.UIThread.RunJobs();studio.UpdateLayout();
        var search=studio.Commands["command-search"].OfType<Button>().Single();
        Check(studio.ProjectLabel.Text==title&&studio.ProjectLabel.Bounds.Width>20&&studio.ProjectLabel.Bounds.Width<studio.Bounds.Width-450&&Bounds(studio.ProjectLabel).Right<=Bounds(studio.SaveLabel).X+.1&&Bounds(studio.SaveLabel).Right<=Bounds(search).X+.1&&Bounds(search).Right<=studio.Bounds.Width,$"Title/search overlap at {theme} {width}");
        Check(ToolTip.GetTip(studio.ProjectLabel) as string==title&&Avalonia.Automation.AutomationProperties.GetName(studio.ProjectLabel)==title);
        var tab=studio.DocumentTabs.Items.OfType<TabItem>().Single(item=>item.Tag is DocumentLocation location&&location.Path==path);Check(tab.Bounds.Width<=230.1&&tab.Header is TextBlock tabLabel&&tabLabel.TextTrimming==Avalonia.Media.TextTrimming.CharacterEllipsis&&ToolTip.GetTip(tab) as string=="Revision · "+path&&Avalonia.Automation.AutomationProperties.GetName(tab)=="Revision · "+path);
        studio.GlobalStatus.Text=title+path;Check(ToolTip.GetTip(studio.GlobalStatus) as string==title+path&&Avalonia.Automation.AutomationProperties.GetName(studio.GlobalStatus)==title+path);
        var tree=studio.FindControl<TreeView>("StudioBookTree")!;if(tree.IsEffectivelyVisible)
        {
            foreach(var branch in TreeNodes(tree).Where(item=>item.Tag is string key&&(key=="Revision:root"||key=="Revision:group:Text")))branch.IsExpanded=true;
            studio.UpdateLayout();
            var nodes=TreeNodes(tree).Where(item=>item.Tag is DocumentLocation location&&location.Side==BookSide.Revision&&location.Path==path).ToArray();Check(nodes.Length==1,"Long resource node missing from Book tree");var node=nodes[0];
            node.BringIntoView();Dispatcher.UIThread.RunJobs();studio.UpdateLayout();var headerLabels=node.GetVisualDescendants().OfType<TextBlock>().Where(text=>text.Text==node.Header as string).ToArray();
            Check(headerLabels.Length==1,"Long resource header not realized: "+string.Join(" | ",node.GetVisualDescendants().OfType<TextBlock>().Select(text=>text.Text)));var label=headerLabels[0];
            Check(label.Bounds.Width<=tree.Bounds.Width&&label.TextTrimming==Avalonia.Media.TextTrimming.CharacterEllipsis&&ToolTip.GetTip(node)!.ToString()!.Contains(path));
        }
        Check(buffer.Draft==draft&&baseline.All(r=>book.Resources[r.Key].SequenceEqual(r.Value)));
        if(width==1480&&Environment.GetEnvironmentVariable("BOOKPROOF_CAPTURE_DIR") is {Length:>0} captures)
        {Directory.CreateDirectory(captures);studio.CaptureRenderedFrame()?.Save(Path.Combine(captures,"long-chrome-"+theme+".png"),Avalonia.Media.Imaging.PngBitmapEncoderOptions.Default);}
    }
    var pdfName=new string('s',220)+"-scan.pdf";studio.PdfRenderer=new PdfPageCache((_,_)=>PdfPng(80));Pump(studio.LoadLivePdfAsync(File.ReadAllBytes(Path.Combine(root,"samples/source.pdf")),pdfName));
    studio.State.ActiveResources[BookSide.Original]=path;studio.State.ViewFor(BookSide.Original,path).Editor=EditorView.Code;
    Pump(studio.ExecuteAsync("three-way"));studio.Width=980;studio.UpdateLayout();
    var labels=studio.EditorHost.GetVisualDescendants().OfType<TextBlock>().Where(text=>text.Classes.Contains("studio-source-filename")).ToArray();Check(labels.Length==3&&labels.Any(text=>text.Text==pdfName));
    foreach(var label in labels)Check(label.TextTrimming==Avalonia.Media.TextTrimming.CharacterEllipsis&&ToolTip.GetTip(label) as string==label.Text&&Avalonia.Automation.AutomationProperties.GetName(label)==label.Text&&Bounds(label).Right<=Bounds(studio.EditorHost).Right+.1);
    studio.CodeEditors["Original:"+path].TextArea.Focus();Dispatcher.UIThread.RunJobs();studio.UpdateLayout();
    var activeTab=studio.DocumentTabs.Items.OfType<TabItem>().Single(item=>item.Tag is DocumentLocation location&&location.Side==BookSide.Original&&location.Path==path);
    Check(activeTab.Header is TextBlock activeLabel&&activeLabel.TextTrimming==Avalonia.Media.TextTrimming.CharacterEllipsis&&ToolTip.GetTip(activeTab) as string=="Original · "+path&&activeTab.Bounds.Width<=230.1);
    Check(buffer.Draft==draft&&baseline.All(r=>book.Resources[r.Key].SequenceEqual(r.Value)));studio.CloseTestSession();
});
Test("Compact ribbon collapses and expands", () =>
{
    Check(window.Ribbon.SelectedIndex==3,"Compare must be the initial ribbon tab");
    window.UpdateLayout();
    var expanded=window.Ribbon.Bounds.Height;
    Pump(window.ExecuteAsync("collapse-ribbon"));Check(window.Ribbon.Classes.Contains("collapsed"));
    window.UpdateLayout();Check(window.Ribbon.Bounds.Height<expanded-40);
    Pump(window.ExecuteAsync("collapse-ribbon"));Check(!window.Ribbon.Classes.Contains("collapsed"));
    foreach(var id in new[]{"save","export"})
        Check(window.Commands[id].OfType<Button>().Any(b=>b.IsEffectivelyVisible&&b.TranslatePoint(default,window)?.Y<80),id+" is missing from the permanent command row");
});
Test("Ribbon shortcut and header expansion retain the pending editor context", () =>
{
    var studio=new StudioWindow("edit",false);studio.Show();
    Pump(studio.LoadBookAsync(BookSide.Revision,Task.Run(()=>Book.LoadAsync(Path.Combine(root,"samples/revision.epub"))).GetAwaiter().GetResult()));
    Pump(studio.ExecuteAsync("view-code"));
    var buffer=studio.Session.Open(BookSide.Revision,"book.xhtml");studio.Session.UpdateDraft(buffer,buffer.Draft.Replace("OCR error","Pending ribbon edit"));
    var editor=studio.CodeEditors["Revision:book.xhtml"];editor.Select(10,5);editor.CaretOffset=15;editor.Focus();
    var location=studio.State.ActivePath;var revision=buffer.Revision;var tab=studio.Ribbon.SelectedIndex;
    studio.KeyPress(Key.F1,RawInputModifiers.Control,PhysicalKey.F1,null);studio.KeyRelease(Key.F1,RawInputModifiers.Control,PhysicalKey.F1,null);Dispatcher.UIThread.RunJobs();
    Check(studio.State.RibbonCollapsed&&studio.Ribbon.Classes.Contains("collapsed"));
    studio.UpdateLayout();var header=(TabItem)studio.Ribbon.SelectedItem!;var point=header.TranslatePoint(new Point(header.Bounds.Width/2,16),studio)!.Value;
    studio.MouseDown(point,MouseButton.Left);studio.MouseUp(point,MouseButton.Left);Dispatcher.UIThread.RunJobs();
    Check(!studio.State.RibbonCollapsed,"Clicking the already selected header did not expand the ribbon");
    Check(ReferenceEquals(editor,studio.CodeEditors["Revision:book.xhtml"])&&editor.SelectionLength==5&&editor.CaretOffset==15);
    Check(buffer.Modified&&buffer.Draft.Contains("Pending ribbon edit")&&buffer.Revision==revision&&studio.State.ActivePath==location&&studio.Ribbon.SelectedIndex==tab);
    Pump(studio.ExecuteAsync("collapse-ribbon"));
    studio.Commands["collapse-ribbon"].OfType<Button>().Single(b=>b.Classes.Contains("studio-ribbon-toggle")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Dispatcher.UIThread.RunJobs();
    Check(!studio.State.RibbonCollapsed);
    studio.CloseTestSession();
});
Test("Task ribbon exposes its selected tab and stable content geometry", () =>
{
    window.Ribbon.SelectedIndex=3;window.UpdateLayout();
    var selected=(TabItem)window.Ribbon.SelectedItem!;
    var line=selected.GetVisualDescendants().OfType<Border>().Single(b=>b.Name=="SelectionLine");
    Check(line.IsVisible&&line.Bounds.Width>40,"The selected ribbon tab has no visible underline");
    Check(line.TranslatePoint(default,window)!.Value.Y<74,"The ribbon surface covers the selected tab underline");
    var compareHeight=window.Ribbon.Bounds.Height;
    foreach(var tab in new[]{0,1,2,4,5,6})
    {
        window.Ribbon.SelectedIndex=tab;window.UpdateLayout();
        Check(Math.Abs(window.Ribbon.Bounds.Height-compareHeight)<1,"Ribbon height changes between tasks");
    }
    window.Ribbon.SelectedIndex=3;

});
Test("EPUB tree opens a heading at its source offset", () =>
{
    Pump(window.ExecuteAsync("view-code"));
    var tree=Find<TreeView>("StudioBookTree");
    var file=TreeNodes(tree).Single(n=>n.Tag is DocumentLocation {Side:BookSide.Revision,Path:"book.xhtml",SourceOffset:null});
    var heading=(TreeViewItem)file.Items[0]!;tree.SelectedItem=heading;Dispatcher.UIThread.RunJobs();
    var editor=window.CodeEditors["Revision:book.xhtml"];
    Check(!editor.IsReadOnly&&editor.Text[editor.SelectionStart..].StartsWith("<h1"),"Heading navigation missed source tag");
});
Test("Source buffers keep drafts while navigating and apply with Undo", () =>
{
    var buffer=window.Session.Open(BookSide.Revision,"book.xhtml");
    window.Session.UpdateDraft(buffer,buffer.Draft.Replace("OCR error","OCR correction"));
    var nav=window.Session.Open(BookSide.Revision,"nav.xhtml");
    window.ActivateBookSource(BookSide.Revision,nav.Path);Pump(window.ExecuteAsync("view-code"));
    window.ActivateBookSource(BookSide.Revision,buffer.Path);Pump(window.RefreshLiveAsync());
    Check(window.CodeEditors["Revision:book.xhtml"].Text.Contains("OCR correction"));
    var previous=window.Session.Project.After;
    Pump(window.ExecuteAsync("apply-drafts"));
    Check(!ReferenceEquals(previous,window.Session.Project.After)&&window.Session.CanUndo);
    Check(window.Session.Project.After!.GetDocumentSource("book.xhtml").Contains("OCR correction"));
    Pump(window.ExecuteAsync("undo"));
    Check(window.Session.Project.After.GetDocumentSource("book.xhtml").Contains("OCR error"));
});
Test("An invalid draft leaves every document unchanged and keeps drafts open", () =>
{
    var before=window.Session.Project.After!;var source=before.GetDocumentSource("book.xhtml");
    var main=window.Session.Open(BookSide.Revision,"book.xhtml");var nav=window.Session.Open(BookSide.Revision,"nav.xhtml");
    window.Session.UpdateDraft(main,source.Replace("OCR error","Pending correction"));
    window.Session.UpdateDraft(nav,"<html><broken>");
    var rejected=false;try{Pump(window.Session.ApplyDraftsAsync());}catch(InvalidDataException){rejected=true;}
    Check(rejected&&ReferenceEquals(before,window.Session.Project.After));
    Check(before.GetDocumentSource("book.xhtml")==source&&main.Draft.Contains("Pending correction"));
    nav.Discard();main.Discard();
});
Test("Original and non-content resources open read only", () =>
{
    Check(window.Session.Open(BookSide.Original,"original.html").ReadOnly);
    Check(window.Session.Open(BookSide.Revision,"book.opf").ReadOnly);
});
Test("Docking component preserves editor content and forwards shortcuts", () =>
{
    var host=new Window{Width=800,Height=600};var container=new Grid();host.Content=container;
    var source=new TextBox{Text="Pending source",AcceptsReturn=true};var panel=new Border{Child=source};
    var workspace=new DockWorkspace(host,container,("html","HTML editor",panel,DockRegion.Center));
    var shortcut=false;workspace.FloatingKeyDown+=(_,e)=>shortcut=e.Key==Key.F1;
    host.Show();Dispatcher.UIThread.RunJobs();
    var panes=(System.Collections.IDictionary)typeof(DockWorkspace).GetField("_panes",BindingFlags.Instance|BindingFlags.NonPublic)!.GetValue(workspace)!;
    var pane=panes["html"]!;
    typeof(DockWorkspace).GetMethod("Dock",BindingFlags.Instance|BindingFlags.NonPublic)!.Invoke(workspace,[pane,DockRegion.Right,null]);
    Check(panel.Parent is TabItem&&source.Text=="Pending source");
    typeof(DockWorkspace).GetMethod("Float",BindingFlags.Instance|BindingFlags.NonPublic)!.Invoke(workspace,[pane]);
    Dispatcher.UIThread.RunJobs();
    var floating=(Window)pane.GetType().GetProperty("Floating")!.GetValue(pane)!;
    Check(floating.IsVisible&&source.Text=="Pending source");
    floating.RaiseEvent(new KeyEventArgs{RoutedEvent=InputElement.KeyDownEvent,Key=Key.F1,KeyModifiers=KeyModifiers.Control});Check(shortcut);
    floating.Close();Dispatcher.UIThread.RunJobs();
    Check(pane.GetType().GetProperty("Floating")!.GetValue(pane)==null&&panel.Parent is TabItem);
    host.Close();
});

foreach (var screen in new[] { "compare", "edit", "split", "code", "pdf" })
{
    Test("Native mockup route constructs without book actions: " + screen, () =>
    {
        var preview = new StudioWindow(screen);
        preview.Show();
        Dispatcher.UIThread.RunJobs();
        Check(preview.FindControl<Control>("StudioEditorContent") != null);
        Check(preview.FindControl<TextBlock>("StudioDocumentStatus") != null);
        Check(preview.FindControl<TextBlock>("StudioStatus")!.Text!.Contains("no book actions"));
        if (Environment.GetEnvironmentVariable("BOOKPROOF_CAPTURE_DIR") is { Length: > 0 } captures)
        {
            Directory.CreateDirectory(captures);
            preview.CaptureRenderedFrame()?.Save(Path.Combine(captures, screen + ".png"), Avalonia.Media.Imaging.PngBitmapEncoderOptions.Default);
        }
        preview.Close();
    });
}

Test("Edit-only workspace opens a single revision without a baseline", () =>
{
    var studio = new StudioWindow("edit", false);
    studio.Show();
    var book = Task.Run(() => Book.LoadAsync(Path.Combine(root, "samples/revision.epub"))).GetAwaiter().GetResult();
    Pump(studio.LoadBookAsync(BookSide.Revision, book));
    Check(studio.Session.Project.Before == null);
    Check(studio.State.Mode == WorkMode.Edit);
    Check(studio.FindControl<TextBlock>("StudioProjectTitle")!.Text == book.Title);
    Check(studio.Session.Buffers.Any(b => b.Side == BookSide.Revision && !b.ReadOnly));
    studio.CloseTestSession();
});

Test("Edit and Compare switches retain the same pending revision draft", () =>
{
    var studio = new StudioWindow("compare", false);
    studio.Show();
    Pump(studio.LoadBookAsync(BookSide.Original, Task.Run(() => Book.LoadAsync(Path.Combine(root,"samples/original.html"))).GetAwaiter().GetResult()));
    Pump(studio.LoadBookAsync(BookSide.Revision, Task.Run(() => Book.LoadAsync(Path.Combine(root,"samples/revision.epub"))).GetAwaiter().GetResult()));
    var buffer=studio.Session.Open(BookSide.Revision,"book.xhtml");
    studio.Session.UpdateDraft(buffer,buffer.Draft.Replace("OCR error","Pending draft"));
    Pump(studio.ExecuteAsync("mode-edit"));
    Pump(studio.ExecuteAsync("mode-compare"));
    Check(studio.State.Mode==WorkMode.Compare);
    Check(ReferenceEquals(buffer,studio.Session.Open(BookSide.Revision,"book.xhtml")));
    Check(buffer.Modified && buffer.Draft.Contains("Pending draft"));
    Check(studio.Session.Project.After!.GetDocumentSource("book.xhtml").Contains("OCR error"));
    Check(studio.FindControl<ListBox>("StudioChanges")!.ItemCount>0);
    studio.CloseTestSession();
});

Test("Contextual editor switch changes one source and original stays read only", () =>
{
    var studio=new StudioWindow("compare",false);studio.Show();
    Pump(studio.LoadBookAsync(BookSide.Original,Task.Run(()=>Book.LoadAsync(Path.Combine(root,"samples/original.html"))).GetAwaiter().GetResult()));
    Pump(studio.LoadBookAsync(BookSide.Revision,Task.Run(()=>Book.LoadAsync(Path.Combine(root,"samples/revision.epub"))).GetAwaiter().GetResult()));
    var before=studio.Session.Project.Before!;
    studio.State.ActiveSide=BookSide.Original;studio.State.ActivePath=before.Documents[0].Path;
    Pump(studio.ExecuteAsync("view-code"));
    Check(studio.State.ViewFor(BookSide.Original,before.Documents[0].Path).Editor==EditorView.Code);
    Check(studio.State.ViewFor(BookSide.Revision,"book.xhtml").Editor==null);
    var buffer=studio.Session.Open(BookSide.Original,before.Documents[0].Path);
    var rejected=false;try{studio.Session.UpdateDraft(buffer,"altered");}catch(InvalidOperationException){rejected=true;}
    Check(rejected&&buffer.ReadOnly);
    studio.CloseTestSession();
});

Test("Edit chrome hides review tools and contextual editor actions remain below the document", () =>
{
    var studio=(StudioWindow)BookProof.App.App.CreateMainWindow(["--demo"]);studio.Show();Dispatcher.UIThread.RunJobs();Pump(studio.StartupTask);
    var flow=studio.State.Flow;var scope=studio.State.Scope;var original=studio.Session.Project.Before!.GetDocumentSource("original.html");
    Pump(studio.ExecuteAsync("mode-edit"));studio.UpdateLayout();
    Check(studio.Ribbon.SelectedIndex==1&&studio.FindControl<TabControl>("StudioNavigator")!.SelectedIndex==1);
    Check(!studio.FindControl<TabItem>("StudioCorrectionTab")!.IsVisible&&studio.FindControl<TabControl>("StudioToolTabs")!.SelectedIndex!=0);
    Check(studio.EditorHost.GetVisualDescendants().OfType<SelectableTextBlock>().SelectMany(t=>t.Inlines??[]).OfType<Run>().All(r=>r.Background==null),"Compare decoration leaked into Edit mode");
    var contentBottom=studio.EditorHost.TranslatePoint(default,studio)!.Value.Y+studio.EditorHost.Bounds.Height;
    var toolsTop=studio.BottomHost.TranslatePoint(default,studio)!.Value.Y;
    foreach(var id in new[]{"view-code","view-split","view-design"})
    {
        var button=studio.Commands[id].OfType<Button>().Single();var y=button.TranslatePoint(default,studio)!.Value.Y;
        Check(y>=contentBottom&&y<toolsTop&&button.Bounds.Height<=24,"Editor switch escaped the discreet document status line");
    }
    var buffer=studio.Session.Open(BookSide.Revision,"book.xhtml");studio.Session.UpdateDraft(buffer,buffer.Draft.Replace("OCR error","Pending edit"));
    Pump(studio.ExecuteAsync("mode-compare"));
    Check(studio.Ribbon.SelectedIndex==3&&studio.FindControl<TabControl>("StudioNavigator")!.SelectedIndex==0&&studio.FindControl<TabItem>("StudioCorrectionTab")!.IsVisible);
    Check(buffer.Modified&&buffer.Draft.Contains("Pending edit")&&studio.State.Flow==flow&&studio.State.Scope==scope);
    Check(studio.Session.Project.Before.GetDocumentSource("original.html")==original);
    studio.CloseTestSession();
});

Test("Source focus keeps independent files and background synchronization cannot steal context", () =>
{
    var studio=new StudioWindow("compare",false);studio.Show();
    Pump(studio.LoadBookAsync(BookSide.Original,Task.Run(()=>Book.LoadAsync(Path.Combine(root,"samples/original.html"))).GetAwaiter().GetResult()));
    Pump(studio.LoadBookAsync(BookSide.Revision,Task.Run(()=>Book.LoadAsync(Path.Combine(root,"samples/revision.epub"))).GetAwaiter().GetResult()));
    studio.ActivateBookSource(BookSide.Revision,"nav.xhtml");Pump(studio.ExecuteAsync("view-code"));
    var buffer=studio.Session.Open(BookSide.Revision,"nav.xhtml");studio.Session.UpdateDraft(buffer,buffer.Draft.Replace("</title>"," pending</title>"));
    studio.ActivateBookSource(BookSide.Original,"original.html");Pump(studio.ExecuteAsync("view-code"));
    Check(studio.CodeEditors.ContainsKey("Revision:nav.xhtml")&&studio.CodeEditors.ContainsKey("Original:original.html"),"Changing source replaced another pane's file");
    var original=studio.CodeEditors["Original:original.html"];original.Focus();Dispatcher.UIThread.RunJobs();
    studio.Session.UpdateDraft(buffer,buffer.Draft.Replace(" pending</title>"," background</title>"));Dispatcher.UIThread.RunJobs();
    Check(studio.State.ActiveSide==BookSide.Original&&studio.State.ActivePath=="original.html");
    Check(studio.DocumentStatus.Text!.Contains("Original · original.html · Read-only")&&ToolTip.GetTip(studio.DocumentStatus)?.ToString()==studio.DocumentStatus.Text);
    Check(buffer.Modified&&studio.State.ActiveResources[BookSide.Revision]=="nav.xhtml");
    studio.ActivateBookSource(BookSide.Revision,"nav.xhtml");Check(studio.DocumentStatus.Text!.Contains("Revision · nav.xhtml · Draft"));
    studio.CodeEditors["Revision:nav.xhtml"].Focus();studio.CodeEditors["Revision:nav.xhtml"].Text="<html><broken>";Dispatcher.UIThread.RunJobs();
    Check(studio.DocumentStatus.Text!.Contains("nav.xhtml")&&studio.DocumentStatus.Text.Contains("Invalid draft"));
    studio.CloseTestSession();
});
Test("PDF toolbar focus identifies the read-only scan and scopes editor actions", () =>
{
    var studio=(StudioWindow)BookProof.App.App.CreateMainWindow(["--demo"]);studio.Show();Dispatcher.UIThread.RunJobs();Pump(studio.StartupTask);
    Pump(studio.ExecuteAsync("three-way"));studio.UpdateLayout();
    var zoom=studio.Commands["pdf-zoom-in"].OfType<Button>().Single();var point=zoom.TranslatePoint(new Point(10,10),studio)!.Value;
    studio.MouseDown(point,MouseButton.Left);studio.MouseUp(point,MouseButton.Left);Dispatcher.UIThread.RunJobs();
    Check(studio.State.PdfFocused&&studio.DocumentStatus.Text!.Contains("PDF · source.pdf · Read-only · PDF page"));
    Check(studio.Commands["view-code"].All(c=>!c.IsVisible));
    studio.ActivateBookSource(BookSide.Revision,"book.xhtml");Check(studio.DocumentStatus.Text!.StartsWith("Revision · book.xhtml")&&studio.Commands["view-code"].All(c=>c.IsVisible));
    studio.CloseTestSession();
});

Test("Pages and Continuous are view-only layouts of the same document", () =>
{
    var studio=new StudioWindow("edit",false);studio.Show();
    var book=Task.Run(()=>Book.LoadAsync(Path.Combine(root,"samples/revision.epub"))).GetAwaiter().GetResult();
    Pump(studio.LoadBookAsync(BookSide.Revision,book));
    var before=book.GetDocumentSource("book.xhtml");
    Pump(studio.ExecuteAsync("pages"));Dispatcher.UIThread.RunJobs();
    Check(studio.State.Flow==DocumentFlow.Pages);
    Pump(studio.ExecuteAsync("continuous"));Dispatcher.UIThread.RunJobs();
    Check(studio.State.Flow==DocumentFlow.Continuous);
    Check(book.GetDocumentSource("book.xhtml")==before && !studio.Session.HasDrafts);
    studio.CloseTestSession();
});

Test("Entire EPUB renders two spine documents and retains separate source buffers", () =>
{
    var book=Task.Run(()=>Book.LoadAsync(Path.Combine(root,"samples/revision.epub"))).GetAwaiter().GetResult();
    var package=Book.ReadXml(book.Resources[book.PackagePath!]);
    var ns=package.Root!.Name.Namespace;
    package.Descendants(ns+"manifest").Single().Add(new System.Xml.Linq.XElement(ns+"item",new System.Xml.Linq.XAttribute("id","second"),new System.Xml.Linq.XAttribute("href","second.xhtml"),new System.Xml.Linq.XAttribute("media-type","application/xhtml+xml")));
    package.Descendants(ns+"spine").Single().Add(new System.Xml.Linq.XElement(ns+"itemref",new System.Xml.Linq.XAttribute("idref","second")));
    book.Resources[book.PackagePath!]=System.Text.Encoding.UTF8.GetBytes(package.ToString());
    book.Resources["second.xhtml"]=System.Text.Encoding.UTF8.GetBytes("<html xmlns='http://www.w3.org/1999/xhtml'><head><title>Second</title></head><body><h1>Second chapter</h1><p>Independent source.</p></body></html>");
    book=Task.Run(async()=>await Book.LoadBytesAsync(book.Name,await book.ExportBytesAsync())).GetAwaiter().GetResult();
    var studio=new StudioWindow("edit",false);studio.Show();Pump(studio.LoadBookAsync(BookSide.Revision,book));
    Pump(studio.ExecuteAsync("continuous"));Pump(studio.ExecuteAsync("entire-epub"));
    Check(studio.Session.Buffers.Any(b=>b.Path=="book.xhtml")&&studio.Session.Buffers.Any(b=>b.Path=="second.xhtml"));
    var second=studio.Session.Open(BookSide.Revision,"second.xhtml");
    Check(second.Draft.Contains("Second chapter")&&!second.Draft.Contains("OCR error"));
    Pump(studio.ExecuteAsync("pages"));studio.UpdateLayout();Check(!studio.Session.HasDrafts);
    var paper=studio.EditorHost.GetVisualDescendants().OfType<DocumentFlowPanel>().Single();
    Check(paper.PageCount>0);
    var boundaries=paper.Children.OfType<TextBlock>().Where(t=>t.Tag is DocumentLocation).Select(t=>((DocumentLocation)t.Tag!).Path).ToArray();
    Check(boundaries.SequenceEqual(new[]{"book.xhtml","second.xhtml"}));
    Pump(studio.ExecuteAsync("view-code"));
    Check(studio.CodeEditors.Count==2);
    Check(!ReferenceEquals(studio.CodeEditors["Revision:book.xhtml"].Document,studio.CodeEditors["Revision:second.xhtml"].Document));
    foreach(var editor in studio.CodeEditors.Values)System.Xml.Linq.XDocument.Parse(editor.Text);
    Check(!studio.CodeEditors["Revision:second.xhtml"].Text.Contains("Chapter boundary"));
    Check(!studio.CodeEditors["Revision:second.xhtml"].Text.Contains("OCR error"));
    Pump(studio.ExecuteAsync("current-html"));Check(studio.State.Scope==BookViewScope.CurrentHtml);
    Check(book.GetDocumentSource("second.xhtml")==second.Baseline);
    studio.CloseTestSession();
});

Test("Native code editor highlights XHTML, numbers lines and updates the shared draft", () =>
{
    var studio=new StudioWindow("edit",false);studio.Show();
    Pump(studio.LoadBookAsync(BookSide.Revision,Task.Run(()=>Book.LoadAsync(Path.Combine(root,"samples/revision.epub"))).GetAwaiter().GetResult()));
    Pump(studio.ExecuteAsync("view-code"));
    var editor=studio.CodeEditors["Revision:book.xhtml"];
    Check(editor.ShowLineNumbers&&editor.SyntaxHighlighting!=null&&!editor.IsReadOnly);
    editor.Text=editor.Text.Replace("OCR error","Native editor draft");
    Dispatcher.UIThread.RunJobs();
    Check(studio.Session.Open(BookSide.Revision,"book.xhtml").Draft.Contains("Native editor draft"));
    Check(studio.Session.Project.After!.GetDocumentSource("book.xhtml").Contains("OCR error"));
    studio.Session.Project.After.Resources["test.css"]=System.Text.Encoding.UTF8.GetBytes("p { font-weight: bold; }");
    studio.State.ActiveSide=BookSide.Revision;studio.State.ActivePath="test.css";studio.State.Scope=BookViewScope.CurrentHtml;
    Pump(studio.ExecuteAsync("view-code"));
    Check(studio.CodeEditors["Revision:test.css"].SyntaxHighlighting.Name=="CSS");
    studio.CloseTestSession();
});

Test("Visual differences decorate precise text without serializing review markup", () =>
{
    var studio=new StudioWindow("compare",false);studio.Show();
    Pump(studio.LoadBookAsync(BookSide.Original,Task.Run(()=>Book.LoadAsync(Path.Combine(root,"samples/original.html"))).GetAwaiter().GetResult()));
    Pump(studio.LoadBookAsync(BookSide.Revision,Task.Run(()=>Book.LoadAsync(Path.Combine(root,"samples/revision.epub"))).GetAwaiter().GetResult()));
    var source=studio.Session.Project.After!.GetDocumentSource("book.xhtml");
    var runs=studio.EditorHost.GetVisualDescendants().OfType<SelectableTextBlock>().SelectMany(t=>t.Inlines!.OfType<Run>()).ToArray();
    Check(runs.Any(r=>r.Text?.Contains("eror")==true&&r.TextDecorations==Avalonia.Media.TextDecorations.Strikethrough));
    Check(runs.Any(r=>r.Text?.Contains("error")==true&&r.TextDecorations==Avalonia.Media.TextDecorations.Underline));
    Check(studio.Session.Project.After.GetDocumentSource("book.xhtml")==source&&!studio.Session.HasDrafts);
    studio.CloseTestSession();
});

Test("Correction fields always refer to the same selected change", () =>
{
    var studio=new StudioWindow("compare",false);studio.Show();
    Pump(studio.LoadBookAsync(BookSide.Original,Task.Run(()=>Book.LoadAsync(Path.Combine(root,"samples/original.html"))).GetAwaiter().GetResult()));
    Pump(studio.LoadBookAsync(BookSide.Revision,Task.Run(()=>Book.LoadAsync(Path.Combine(root,"samples/revision.epub"))).GetAwaiter().GetResult()));
    var list=studio.FindControl<ListBox>("StudioChanges")!;
    foreach(var change in list.Items.OfType<TextChange>().ToArray())
    {
        list.SelectedItem=change;Dispatcher.UIThread.RunJobs();
        var before=studio.FindControl<TextBox>("StudioBeforeChange")!;
        var after=studio.FindControl<TextBox>("StudioAfterChange")!;
        Check(before.IsReadOnly&&before.Text==change.BeforeText&&!after.IsReadOnly&&after.Text==change.AfterText);
    }
    studio.CloseTestSession();
});

Test("Reviewed toggles back to pending without editing either book", () =>
{
    var studio=new StudioWindow("compare",false);studio.Show();
    Pump(studio.LoadBookAsync(BookSide.Original,Task.Run(()=>Book.LoadAsync(Path.Combine(root,"samples/original.html"))).GetAwaiter().GetResult()));
    Pump(studio.LoadBookAsync(BookSide.Revision,Task.Run(()=>Book.LoadAsync(Path.Combine(root,"samples/revision.epub"))).GetAwaiter().GetResult()));
    var allCount=studio.FindControl<ListBox>("StudioChanges")!.ItemCount;
    var selected=(TextChange)studio.FindControl<ListBox>("StudioChanges")!.SelectedItem!;
    var before=studio.Session.Project.Before!.GetDocumentSource("original.html");
    var after=studio.Session.Project.After!.GetDocumentSource("book.xhtml");
    Pump(studio.ExecuteAsync("reviewed"));
    Check(studio.Session.Project.Reviewed.Contains(selected.Fingerprint));
    Check(studio.FindControl<TextBlock>("StudioReviewProgressLabel")!.Text==$"1 of {allCount} reviewed");
    studio.FindControl<ComboBox>("StudioReviewFilter")!.SelectedIndex=1;Dispatcher.UIThread.RunJobs();
    Check(studio.FindControl<ListBox>("StudioChanges")!.ItemCount==allCount-1);
    Check(studio.FindControl<TextBlock>("StudioChangeCount")!.Text==$"{allCount-1} of {allCount} changes");
    studio.FindControl<ComboBox>("StudioReviewFilter")!.SelectedIndex=2;Dispatcher.UIThread.RunJobs();
    Check(studio.FindControl<ListBox>("StudioChanges")!.ItemCount==1);
    Pump(studio.ExecuteAsync("reviewed"));
    Check(!studio.Session.Project.Reviewed.Contains(selected.Fingerprint));
    Check(studio.Session.Project.Before.GetDocumentSource("original.html")==before);
    Check(studio.Session.Project.After.GetDocumentSource("book.xhtml")==after&&!studio.Session.HasDrafts);
    studio.CloseTestSession();
});

Test("Apply and next is atomic and a blocked draft keeps the current change", () =>
{
    var studio=new StudioWindow("compare",false);studio.Show();
    Pump(studio.LoadBookAsync(BookSide.Original,Task.Run(()=>Book.LoadAsync(Path.Combine(root,"samples/original.html"))).GetAwaiter().GetResult()));
    Pump(studio.LoadBookAsync(BookSide.Revision,Task.Run(()=>Book.LoadAsync(Path.Combine(root,"samples/revision.epub"))).GetAwaiter().GetResult()));
    var list=studio.FindControl<ListBox>("StudioChanges")!;var count=list.ItemCount;
    var selected=(TextChange)list.SelectedItem!;
    studio.FindControl<TextBox>("StudioAfterChange")!.Text=selected.BeforeText;
    Pump(studio.ExecuteAsync("apply-next"));
    Check(list.ItemCount==count-1&&list.SelectedIndex==0&&studio.Session.CanUndo);
    var next=(TextChange)list.SelectedItem!;
    var book=studio.Session.Project.After!;
    var draft=studio.Session.Open(BookSide.Revision,"book.xhtml");studio.Session.UpdateDraft(draft,draft.Draft+"<!--pending-->");
    studio.FindControl<TextBox>("StudioAfterChange")!.Text="should not be applied";
    Pump(studio.ExecuteAsync("apply-next"));
    Check(ReferenceEquals(book,studio.Session.Project.After)&&ReferenceEquals(list.SelectedItem,next));
    Check(studio.FindControl<TextBlock>("StudioStatus")!.Text!.Contains("draft",StringComparison.OrdinalIgnoreCase));
    studio.CloseTestSession();
});

Test("Split refreshes valid source and keeps caret and invalid drafts intact", () =>
{
    var studio=new StudioWindow("edit",false);studio.Show();
    Pump(studio.LoadBookAsync(BookSide.Revision,Task.Run(()=>Book.LoadAsync(Path.Combine(root,"samples/revision.epub"))).GetAwaiter().GetResult()));
    Pump(studio.ExecuteAsync("view-split"));
    var source=studio.CodeEditors["Revision:book.xhtml"];
    source.CaretOffset=7;
    var offset=source.Text.IndexOf("OCR error",StringComparison.Ordinal);
    source.Document.Replace(offset,"OCR error".Length,"linked preview");
    Pump(Task.Delay(400));studio.UpdateLayout();
    Check(ReferenceEquals(source,studio.CodeEditors["Revision:book.xhtml"])&&source.CaretOffset==7);
    var visible=string.Concat(studio.EditorHost.GetVisualDescendants().OfType<SelectableTextBlock>().SelectMany(t=>t.Inlines!.OfType<Run>()).Select(r=>r.Text));
    Check(visible.Contains("linked preview"));
    var buffer=studio.Session.Open(BookSide.Revision,"book.xhtml");var lastValid=buffer.ValidPreview;
    source.Text="<html><broken>";Pump(Task.Delay(400));studio.UpdateLayout();
    Check(buffer.Draft=="<html><broken>"&&buffer.Error!=null&&buffer.ValidPreview==lastValid);
    Check(studio.EditorHost.GetVisualDescendants().OfType<TextBlock>().Any(t=>t.Text?.Contains("last valid XHTML")==true));
    Check(studio.Session.Project.After!.GetDocumentSource("book.xhtml").Contains("OCR error"));
    studio.CloseTestSession();
});

Test("Linked Split resizes by keyboard and mouse without replacing its shared editor or draft", () =>
{
    var studio=new StudioWindow("edit",false);studio.Show();
    Pump(studio.LoadBookAsync(BookSide.Revision,Task.Run(()=>Book.LoadAsync(Path.Combine(root,"samples/revision.epub"))).GetAwaiter().GetResult()));
    Pump(studio.ExecuteAsync("view-split"));studio.UpdateLayout();
    var split=studio.EditorHost.GetVisualDescendants().OfType<Grid>().Single(g=>g.Classes.Contains("studio-linked-split"));
    var divider=split.Children.OfType<GridSplitter>().Single();var source=studio.CodeEditors["Revision:book.xhtml"];
    var buffer=studio.Session.Open(BookSide.Revision,"book.xhtml");source.Text=source.Text.Replace("OCR error","Resize draft");source.Select(12,7);source.CaretOffset=19;
    var draft=buffer.Draft;var start=split.ColumnDefinitions[0].ActualWidth;divider.Focus();
    studio.KeyPress(Key.Right,RawInputModifiers.None,PhysicalKey.ArrowRight,null);studio.KeyRelease(Key.Right,RawInputModifiers.None,PhysicalKey.ArrowRight,null);Dispatcher.UIThread.RunJobs();studio.UpdateLayout();
    Check(split.ColumnDefinitions[0].ActualWidth>start+10&&studio.State.ViewFor(BookSide.Revision,"book.xhtml").SplitRatio>.5);
    var point=divider.TranslatePoint(new Point(2,divider.Bounds.Height/2),studio)!.Value;
    studio.MouseDown(point,MouseButton.Left);studio.MouseMove(point+new Vector(-36,0));studio.MouseUp(point+new Vector(-36,0),MouseButton.Left);Dispatcher.UIThread.RunJobs();studio.UpdateLayout();
    Check(split.ColumnDefinitions[0].ActualWidth<start&&buffer.Draft==draft&&source.SelectionLength==7&&source.CaretOffset==19);
    Check(ReferenceEquals(source,studio.CodeEditors["Revision:book.xhtml"])&&ReferenceEquals(buffer,studio.Session.Open(BookSide.Revision,"book.xhtml")));
    divider.Focus();studio.KeyPress(Key.Home,RawInputModifiers.None,PhysicalKey.Home,null);studio.KeyRelease(Key.Home,RawInputModifiers.None,PhysicalKey.Home,null);Dispatcher.UIThread.RunJobs();studio.UpdateLayout();
    Check(Math.Abs(split.ColumnDefinitions[0].ActualWidth-split.ColumnDefinitions[2].ActualWidth)<2&&studio.State.ViewFor(BookSide.Revision,"book.xhtml").SplitRatio==.5);
    Check(Avalonia.Automation.AutomationProperties.GetHelpText(divider)?.Contains("Left/Right")==true);
    studio.CloseTestSession();
});
Test("Linked Split edits both views in one buffer and restores its divider from the project", () =>
{
    var studio=new StudioWindow("edit",false);studio.Show();
    Pump(studio.LoadBookAsync(BookSide.Revision,Task.Run(()=>Book.LoadAsync(Path.Combine(root,"samples/revision.epub"))).GetAwaiter().GetResult()));
    studio.State.ViewFor(BookSide.Revision,"book.xhtml").SplitRatio=.64;Pump(studio.ExecuteAsync("view-split"));studio.UpdateLayout();
    var split=studio.EditorHost.GetVisualDescendants().OfType<Grid>().Single(g=>g.Classes.Contains("studio-linked-split"));var source=studio.CodeEditors["Revision:book.xhtml"];
    var buffer=studio.Session.Open(BookSide.Revision,"book.xhtml");var original=buffer.Draft;
    var designEdit=split.GetVisualDescendants().OfType<TextBox>().First(t=>t.Text?.Contains("OCR error")==true);
    var paragraph=((Grid)designEdit.Parent!).Children.OfType<SelectableTextBlock>().Single();
    var point=paragraph.TranslatePoint(new Point(8,8),studio)!.Value;
    for(var click=0;click<2;click++){studio.MouseDown(point,MouseButton.Left);studio.MouseUp(point,MouseButton.Left);}Dispatcher.UIThread.RunJobs();
    Check(designEdit.IsVisible&&designEdit.IsKeyboardFocusWithin,"Double-click did not activate the Split Design editor");
    designEdit.Text=designEdit.Text!.Replace("OCR error","Design in Split");Dispatcher.UIThread.RunJobs();
    Check(buffer.Modified&&source.Text==buffer.Draft&&source.Text.Contains("Design in Split")&&studio.Session.Buffers.Count(b=>b.Side==BookSide.Revision&&b.Path=="book.xhtml")==1);
    source.Text=source.Text.Replace("Design in Split","Source in Split");Pump(Task.Delay(400));studio.UpdateLayout();
    Check(split.GetVisualDescendants().OfType<TextBox>().Any(t=>t.Text?.Contains("Source in Split")==true)&&buffer.Draft==source.Text);
    var path=Path.Combine(temp,"linked-split.bookproof");Pump(studio.SaveProjectToAsync(path));
    Pump(studio.ExecuteAsync("undo"));Check(buffer.Draft==original&&!buffer.Modified);Pump(studio.ExecuteAsync("redo"));Check(buffer.Draft.Contains("Source in Split"));
    Pump(studio.LoadProjectLiveAsync(path));studio.UpdateLayout();
    split=studio.EditorHost.GetVisualDescendants().OfType<Grid>().Single(g=>g.Classes.Contains("studio-linked-split"));
    Check(studio.State.Editor==EditorView.Split&&Math.Abs(split.ColumnDefinitions[0].ActualWidth/(split.ColumnDefinitions[0].ActualWidth+split.ColumnDefinitions[2].ActualWidth)-.64)<.01);
    Check(studio.CodeEditors["Revision:book.xhtml"].Text.Contains("Source in Split"));
    if(Environment.GetEnvironmentVariable("BOOKPROOF_CAPTURE_DIR") is {Length:>0} captures)
    {Directory.CreateDirectory(captures);studio.CaptureRenderedFrame()?.Save(Path.Combine(captures,"linked-split.png"),Avalonia.Media.Imaging.PngBitmapEncoderOptions.Default);}
    Pump(studio.LoadBookAsync(BookSide.Original,Task.Run(()=>Book.LoadAsync(Path.Combine(root,"samples/revision.epub"))).GetAwaiter().GetResult()));
    Pump(studio.ExecuteAsync("view-split"));studio.UpdateLayout();
    var originalSplit=studio.EditorHost.GetVisualDescendants().OfType<Grid>().Single(g=>g.Classes.Contains("studio-linked-split")&&g.Tag is DocumentLocation {Side:BookSide.Original});
    Check(studio.CodeEditors["Original:book.xhtml"].IsReadOnly&&!originalSplit.GetVisualDescendants().OfType<TextBox>().Any(t=>t.AcceptsReturn));
    studio.CloseTestSession();
});

Test("Responsive workspace gives documents room without recreating the editor or losing pane sizes", () =>
{
    var studio=new StudioWindow("compare",false);studio.Show();
    Pump(studio.LoadBookAsync(BookSide.Original,Task.Run(()=>Book.LoadAsync(Path.Combine(root,"samples/original.html"))).GetAwaiter().GetResult()));
    Pump(studio.LoadBookAsync(BookSide.Revision,Task.Run(()=>Book.LoadAsync(Path.Combine(root,"samples/revision.epub"))).GetAwaiter().GetResult()));
    Pump(studio.ExecuteAsync("view-code"));studio.Body.ColumnDefinitions[0].Width=new(286);studio.Body.ColumnDefinitions[4].Width=new(230);studio.UpdateLayout();
    var editor=studio.CodeEditors["Revision:book.xhtml"];var buffer=studio.Session.Open(BookSide.Revision,"book.xhtml");
    editor.Text=editor.Text.Replace("OCR error","Narrow draft");editor.Select(10,8);editor.CaretOffset=18;
    var draft=buffer.Draft;var version=studio.Session.ChangeVersion;
    studio.Width=1220;Dispatcher.UIThread.RunJobs();studio.UpdateLayout();
    Check(studio.LeftHost.IsVisible&&!studio.InspectorHost.IsVisible&&studio.DocumentHost.Bounds.Width>900);
    studio.Width=980;Dispatcher.UIThread.RunJobs();studio.UpdateLayout();
    Check(!studio.LeftHost.IsVisible&&!studio.InspectorHost.IsVisible&&studio.DocumentHost.Bounds.Width>950);
    Check(studio.Body.ColumnDefinitions[1].Width.Value==0&&studio.Body.ColumnDefinitions[3].Width.Value==0);
    Check(ReferenceEquals(editor,studio.CodeEditors["Revision:book.xhtml"])&&editor.SelectionLength==8&&editor.CaretOffset==18&&buffer.Draft==draft&&studio.Session.ChangeVersion==version);
    studio.Width=1480;Dispatcher.UIThread.RunJobs();studio.UpdateLayout();
    Check(studio.LeftHost.IsVisible&&studio.InspectorHost.IsVisible&&studio.Body.ColumnDefinitions[0].Width.Value==286&&studio.Body.ColumnDefinitions[4].Width.Value==230);
    Check(studio.Session.Project.After!.GetDocumentSource("book.xhtml").Contains("OCR error")&&buffer.Modified);
    studio.CloseTestSession();
});
Test("Responsive workspace panels remain reachable from menus and retain explicit visibility in the project", () =>
{
    var studio=new StudioWindow("edit",false);studio.Show();
    Pump(studio.LoadBookAsync(BookSide.Revision,Task.Run(()=>Book.LoadAsync(Path.Combine(root,"samples/revision.epub"))).GetAwaiter().GetResult()));
    studio.Width=980;Dispatcher.UIThread.RunJobs();studio.UpdateLayout();Check(!studio.LeftHost.IsVisible&&!studio.InspectorHost.IsVisible);
    studio.Commands["focus-book"].OfType<MenuItem>().First().RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));Dispatcher.UIThread.RunJobs();
    Check(studio.LeftHost.IsVisible&&studio.State.NavigatorPinned&&studio.FindControl<TabControl>("StudioNavigator")!.SelectedIndex==1);
    var path=Path.Combine(temp,"responsive-panels.bookproof");Pump(studio.SaveProjectToAsync(path));
    studio.Commands["focus-inspector"].OfType<MenuItem>().First().RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));Dispatcher.UIThread.RunJobs();
    Check(studio.InspectorHost.IsVisible&&studio.State.InspectorPinned);
    studio.Commands["auto-panels"].OfType<MenuItem>().First().RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));Dispatcher.UIThread.RunJobs();studio.UpdateLayout();
    Check(!studio.LeftHost.IsVisible&&!studio.InspectorHost.IsVisible&&!studio.State.NavigatorPinned&&!studio.State.InspectorPinned&&studio.DocumentHost.Bounds.Width>950);
    Pump(studio.LoadProjectLiveAsync(path));studio.UpdateLayout();
    Check(studio.LeftHost.IsVisible&&studio.State.NavigatorPinned&&!studio.InspectorHost.IsVisible);
    Pump(studio.ExecuteAsync("auto-panels"));studio.CloseTestSession();
});
Test("Responsive workspace keeps three full sources usable at the minimum window width", () =>
{
    var studio=(StudioWindow)BookProof.App.App.CreateMainWindow(["--demo"]);studio.Show();Dispatcher.UIThread.RunJobs();Pump(studio.StartupTask);
    Pump(studio.ExecuteAsync("three-way"));var pdf=studio.Session.Project.PdfBytes!.ToArray();
    studio.Width=980;Dispatcher.UIThread.RunJobs();studio.UpdateLayout();
    var sources=(Grid)studio.EditorHost.Content!;
    Check(!studio.LeftHost.IsVisible&&!studio.InspectorHost.IsVisible&&sources.ColumnDefinitions.Count==5);
    Check(new[]{0,2,4}.All(i=>sources.ColumnDefinitions[i].ActualWidth>300));
    Check(studio.Session.Project.PdfBytes.SequenceEqual(pdf)&&!studio.Session.HasDrafts);
    if(Environment.GetEnvironmentVariable("BOOKPROOF_CAPTURE_DIR") is {Length:>0} captures)
    {Directory.CreateDirectory(captures);studio.CaptureRenderedFrame()?.Save(Path.Combine(captures,"narrow-three-way.png"),Avalonia.Media.Imaging.PngBitmapEncoderOptions.Default);}
    studio.CloseTestSession();
});

Test("Normal startup selects the new workspace and demo populates that same UI", () =>
{
    var normal=BookProof.App.App.CreateMainWindow([]);
    Check(normal is StudioWindow {Mockup:false});
    ((StudioWindow)normal).CloseTestSession();
    var demo=(StudioWindow)BookProof.App.App.CreateMainWindow(["--demo"]);
    demo.Show();Dispatcher.UIThread.RunJobs();Pump(demo.StartupTask);
    Check(!demo.Mockup&&demo.Session.Project.Before!=null&&demo.Session.Project.After!=null);
    Check(demo.Session.Project.PdfBytes?.Length>0);
    Check(demo.FindControl<ListBox>("StudioChanges")!.ItemCount>0);
    demo.CloseTestSession();
});
Test("New workspace Cancel preserves a dirty document and Discard closes it", () =>
{
    var studio=new StudioWindow("edit",false);studio.Show();
    Pump(studio.LoadBookAsync(BookSide.Revision,Task.Run(()=>Book.LoadAsync(Path.Combine(root,"samples/revision.epub"))).GetAwaiter().GetResult()));
    var draft=studio.Session.Open(BookSide.Revision,"book.xhtml");studio.Session.UpdateDraft(draft,draft.Draft+"<!--unsaved-->");
    studio.ConfirmChoiceOverride=()=>Task.FromResult("cancel");studio.Close();Dispatcher.UIThread.RunJobs();
    Check(studio.IsVisible&&draft.Modified);
    studio.ConfirmChoiceOverride=()=>Task.FromResult("discard");studio.Close();Dispatcher.UIThread.RunJobs();
    Check(!studio.IsVisible&&!studio.Session.HasDrafts);
});

Test("Code context disables page and ruler commands without altering the document", () =>
{
    var studio=new StudioWindow("edit",false);studio.Show();
    Pump(studio.LoadBookAsync(BookSide.Revision,Task.Run(()=>Book.LoadAsync(Path.Combine(root,"samples/revision.epub"))).GetAwaiter().GetResult()));
    Pump(studio.ExecuteAsync("view-code"));
    Check(studio.Commands["pages"].All(c=>!c.IsEnabled)&&studio.Commands["ruler"].All(c=>!c.IsEnabled));
    var flow=studio.State.Flow;Pump(studio.ExecuteAsync("pages"));
    Check(studio.State.Flow==flow&&studio.FindControl<TextBlock>("StudioStatus")!.Text!.Contains("continuous"));
    Pump(studio.ExecuteAsync("view-design"));
    Check(studio.Commands["pages"].All(c=>c.IsEnabled)&&studio.Commands["ruler"].All(c=>c.IsEnabled));
    Check(!studio.Session.HasDrafts);studio.CloseTestSession();
});

Test("Three-way workspace renders a full PDF pane with independent controls", () =>
{
    var studio=(StudioWindow)BookProof.App.App.CreateMainWindow(["--demo"]);studio.Show();Dispatcher.UIThread.RunJobs();Pump(studio.StartupTask);
    Check(studio.LivePdfCount>0);
    if(Environment.GetEnvironmentVariable("BOOKPROOF_CAPTURE_DIR") is {Length:>0} compareCaptures)
    {
        Directory.CreateDirectory(compareCaptures);studio.UpdateLayout();
        studio.CaptureRenderedFrame()?.Save(Path.Combine(compareCaptures,"live-compare.png"),Avalonia.Media.Imaging.PngBitmapEncoderOptions.Default);
    }
    var pdf=studio.Session.Project.PdfBytes!.ToArray();
    Pump(studio.ExecuteAsync("three-way"));studio.UpdateLayout();
    Check(studio.State.ThreeWay&&((Grid)studio.EditorHost.Content!).ColumnDefinitions.Count==5&&!studio.InspectorHost.IsVisible);
    Check(studio.EditorHost.GetVisualDescendants().OfType<Image>().Any(i=>i.Source!=null&&i.Bounds.Width>100));
    var headers=studio.EditorHost.GetVisualDescendants().OfType<TextBlock>().Select(t=>t.Text).ToArray();
    Check(headers.Contains("ORIGINAL PDF")&&headers.Contains(studio.Session.Project.Before!.IsEpub?"ORIGINAL EPUB":"ORIGINAL HTML")&&headers.Contains("REVISED EPUB"));
    if(Environment.GetEnvironmentVariable("BOOKPROOF_CAPTURE_DIR") is {Length:>0} captures)
    {
        Directory.CreateDirectory(captures);
        studio.CaptureRenderedFrame()?.Save(Path.Combine(captures,"live-three-way.png"),Avalonia.Media.Imaging.PngBitmapEncoderOptions.Default);
    }
    var currentPage=studio.Session.Project.PdfPage;
    studio.Commands["pdf-zoom-in"].OfType<Button>().Single().RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Dispatcher.UIThread.RunJobs();
    Check(studio.Session.Project.PdfPage==currentPage&&studio.Session.Project.PdfBytes.SequenceEqual(pdf));
    studio.ActivatePdfSource();var editor=studio.State.Editor;Pump(studio.ExecuteAsync("view-code"));
    Check(studio.State.Editor==editor&&studio.Commands["view-code"].All(c=>!c.IsVisible));
    studio.ActivateBookSource(BookSide.Revision,"book.xhtml");Check(studio.Commands["view-code"].All(c=>c.IsVisible));
    Pump(studio.ExecuteAsync("two-way"));Check(((Grid)studio.EditorHost.Content!).ColumnDefinitions.Count==3&&studio.InspectorHost.IsVisible);
    studio.CloseTestSession();
});

Test("PDF alignment follows page markers, offsets and calibrated anchors", () =>
{
    var studio=(StudioWindow)BookProof.App.App.CreateMainWindow(["--demo"]);studio.Show();Dispatcher.UIThread.RunJobs();Pump(studio.StartupTask);
    Check(studio.Session.Project.PdfPage==2);
    studio.Session.Project.PageMapping.Offset=1;Pump(studio.FollowLivePdfAsync());Check(studio.Session.Project.PdfPage==3);
    studio.State.FollowPdf=false;
    studio.FindControl<NumericUpDown>("StudioPdfAlignmentPage")!.Value=1;Dispatcher.UIThread.RunJobs();
    Pump(studio.ExecuteAsync("set-anchor"));
    Check(studio.Session.Project.PageMapping.Anchors.Count==1&&studio.Session.Project.PdfPage==1);
    studio.State.FollowPdf=true;Pump(studio.FollowLivePdfAsync());Check(studio.Session.Project.PdfPage==1);
    Pump(studio.ExecuteAsync("reset-anchors"));
    Check(studio.Session.Project.PageMapping.Offset==1&&studio.Session.Project.PdfPage==3);
    studio.CloseTestSession();
});
Test("Nonnumeric source pages remain unresolved until explicit calibration", () =>
{
    var studio=new StudioWindow("compare",false);studio.Show();
    var original=File.ReadAllText(Path.Combine(root,"samples/original.html")).Replace("aria-label=\"2\"","aria-label=\"ii\"");
    Pump(studio.LoadBookAsync(BookSide.Original,Task.Run(()=>Book.LoadBytesAsync("roman.html",System.Text.Encoding.UTF8.GetBytes(original))).GetAwaiter().GetResult()));
    Pump(studio.LoadBookAsync(BookSide.Revision,Task.Run(()=>Book.LoadAsync(Path.Combine(root,"samples/revision.epub"))).GetAwaiter().GetResult()));
    Pump(studio.LoadLivePdfAsync(File.ReadAllBytes(Path.Combine(root,"samples/source.pdf")),"source.pdf"));
    Check(studio.FindControl<TextBlock>("StudioPdfMapping")!.Text!.Contains("calibration required"));
    studio.FindControl<NumericUpDown>("StudioPdfAlignmentPage")!.Value=2;Dispatcher.UIThread.RunJobs();
    Pump(studio.ExecuteAsync("set-anchor"));
    Check(studio.Session.Project.PdfPage==2&&studio.FindControl<TextBlock>("StudioPdfMapping")!.Text!.Contains("calibrated"));
    studio.CloseTestSession();
});

Test("PDF page controls navigate and fit the source without changing its bytes", () =>
{
    var studio=(StudioWindow)BookProof.App.App.CreateMainWindow(["--demo"]);studio.Show();Dispatcher.UIThread.RunJobs();Pump(studio.StartupTask);
    Pump(studio.ExecuteAsync("three-way"));studio.UpdateLayout();
    var bytes=studio.Session.Project.PdfBytes!.ToArray();var page=studio.Session.Project.PdfPage;
    Pump(studio.ExecuteAsync("pdf-next"));Check(studio.Session.Project.PdfPage==Math.Min(page+1,studio.LivePdfCount));
    Pump(studio.ExecuteAsync("pdf-previous"));Check(studio.Session.Project.PdfPage==page);
    Pump(studio.ExecuteAsync("pdf-fit-page"));studio.UpdateLayout();
    var image=studio.EditorHost.GetVisualDescendants().OfType<Image>().Single(i=>i.Source!=null);
    var viewport=image.GetVisualAncestors().OfType<ScrollViewer>().First();
    Check(image.Bounds.Width<=viewport.Bounds.Width&&image.Bounds.Height<=viewport.Bounds.Height);
    Check(bytes.SequenceEqual(studio.Session.Project.PdfBytes));studio.CloseTestSession();
});

Test("PDF follow is optional and invalid mappings do not move to an invented page", () =>
{
    var studio=(StudioWindow)BookProof.App.App.CreateMainWindow(["--demo"]);studio.Show();Dispatcher.UIThread.RunJobs();Pump(studio.StartupTask);
    var originalPage=studio.Session.Project.PdfPage;
    studio.FindControl<CheckBox>("StudioPdfFollow")!.IsChecked=false;Dispatcher.UIThread.RunJobs();
    var changes=studio.FindControl<ListBox>("StudioChanges")!;changes.SelectedIndex=changes.ItemCount-1;Dispatcher.UIThread.RunJobs();
    Check(studio.Session.Project.PdfPage==originalPage&&!studio.State.FollowPdf);
    studio.FindControl<NumericUpDown>("StudioPdfOffset")!.Value=-99;Dispatcher.UIThread.RunJobs();
    studio.FindControl<CheckBox>("StudioPdfFollow")!.IsChecked=true;Dispatcher.UIThread.RunJobs();
    Check(studio.Session.Project.PdfPage==originalPage);
    Check(studio.FindControl<TextBlock>("StudioPdfMapping")!.Text!.Contains("calibration required"));
    studio.CloseTestSession();
});

Test("Word-style dialog validates CSS, previews it and commits through the actual ribbon", () =>
{
    var style=BookStyles.Copy(BookStyles.Defaults[0]);
    var dialog=new StyleEditorDialog(style);dialog.Show();Dispatcher.UIThread.RunJobs();
    dialog.FindControl<TextBox>("Style-font-size")!.Text="18pt";Dispatcher.UIThread.RunJobs();
    Check(dialog.Candidate?.Properties["font-size"]=="18pt");
    Check(dialog.FindControl<TextBox>("StyleCssPreview")!.Text!.Contains("font-size: 18pt;"));
    dialog.FindControl<TextBox>("Style-color")!.Text="red; background:url(x)";Dispatcher.UIThread.RunJobs();
    Check(dialog.Candidate==null&&!dialog.FindControl<Button>("StyleApply")!.IsEnabled);
    dialog.FindControl<TextBox>("Style-color")!.Text="#33445580";Dispatcher.UIThread.RunJobs();
    Check(((Avalonia.Media.ISolidColorBrush)dialog.FindControl<TextBlock>("StyleVisualPreview")!.Foreground!).Color==Avalonia.Media.Color.FromArgb(128,51,68,85),"CSS RGBA color preview used native ARGB ordering");
    dialog.FindControl<TextBox>("Style-color")!.Text="#445566";Dispatcher.UIThread.RunJobs();
    Check(dialog.Candidate!=null);
    if(Environment.GetEnvironmentVariable("BOOKPROOF_CAPTURE_DIR") is {Length:>0} captures)
    {
        Directory.CreateDirectory(captures);dialog.UpdateLayout();
        dialog.CaptureRenderedFrame()?.Save(Path.Combine(captures,"modify-style.png"),Avalonia.Media.Imaging.PngBitmapEncoderOptions.Default);
    }
    var chosen=dialog.Candidate;dialog.Close();
    var studio=new StudioWindow("edit",false);studio.Show();
    Pump(studio.LoadBookAsync(BookSide.Revision,Task.Run(()=>Book.LoadAsync(Path.Combine(root,"samples/revision.epub"))).GetAwaiter().GetResult()));
    studio.StyleDialogOverride=_=>Task.FromResult(chosen);
    studio.Ribbon.SelectedIndex=1;
    studio.Commands["modify-style"].OfType<Button>().Last().RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Dispatcher.UIThread.RunJobs();
    Pump(Task.Run(async()=>{while(!studio.Session.CanUndo)await Task.Delay(5);}));
    Check(BookStyles.Catalog(studio.Session.Project.After!).Single(s=>s.Id=="body").Properties["font-size"]=="18pt");
    studio.UpdateLayout();
    if(Environment.GetEnvironmentVariable("BOOKPROOF_CAPTURE_DIR") is {Length:>0} homeCaptures)
        studio.CaptureRenderedFrame()?.Save(Path.Combine(homeCaptures,"home-styles.png"),Avalonia.Media.Imaging.PngBitmapEncoderOptions.Default);
    studio.CloseTestSession();
});

Test("Design and Code paragraph selection apply semantic styles through the Home gallery", () =>
{
    var studio=new StudioWindow("edit",false);studio.Show();
    Pump(studio.LoadBookAsync(BookSide.Revision,Task.Run(()=>Book.LoadAsync(Path.Combine(root,"samples/revision.epub"))).GetAwaiter().GetResult()));
    studio.UpdateLayout();
    var paragraph=studio.EditorHost.GetVisualDescendants().OfType<SelectableTextBlock>().ElementAt(1);
    var point=paragraph.TranslatePoint(new Point(8,8),studio)!.Value;
    studio.MouseDown(point,MouseButton.Left);studio.MouseUp(point,MouseButton.Left);Dispatcher.UIThread.RunJobs();
    Check(studio.StyleSelection is { Side:BookSide.Revision,Index:1 },"Design click did not select its paragraph: "+studio.StyleSelection+" at "+point+" bounds "+paragraph.Bounds);
    var gallery=(ComboBox)studio.Commands["apply-style-choice"].Last();Check(gallery.IsEnabled);
    gallery.SelectedItem=gallery.Items.OfType<NamedStyle>().Single(s=>s.Id=="heading-2");
    Pump(Task.Run(async()=>{while(!studio.Session.CanUndo)await Task.Delay(5);}));
    var buffer=studio.Session.Open(BookSide.Revision,"book.xhtml");
    Check(buffer.Draft.Contains("bp-heading-2"));
    Check(studio.FindControl<TextBlock>("StudioParagraphTag")!.Text=="h2");
    var styled=studio.EditorHost.GetVisualDescendants().OfType<SelectableTextBlock>().ElementAt(1);
    Check(styled.FontSize>18&&styled.FontWeight==Avalonia.Media.FontWeight.Bold,"Design did not render the saved CSS style");
    if(Environment.GetEnvironmentVariable("BOOKPROOF_CAPTURE_DIR") is {Length:>0} captures)
    {
        Directory.CreateDirectory(captures);studio.UpdateLayout();
        studio.CaptureRenderedFrame()?.Save(Path.Combine(captures,"live-home.png"),Avalonia.Media.Imaging.PngBitmapEncoderOptions.Default);
    }
    Pump(studio.ExecuteAsync("view-code"));
    var editor=studio.CodeEditors["Revision:book.xhtml"];editor.Focus();editor.CaretOffset=editor.Text.IndexOf("judgement",StringComparison.Ordinal)+3;Dispatcher.UIThread.RunJobs();
    Check(studio.StyleSelection is {Index:1},"Code caret did not select its containing paragraph");
    Pump(studio.ExecuteAsync("select-style:quote"));
    Check(buffer.Draft.Contains("<blockquote")&&buffer.Draft.Contains("bp-quote"));
    Check(!buffer.Draft.Contains("bp-heading-2"));
    var after=studio.Session.Project.After;
    studio.ActivatePdfSource();Pump(studio.ExecuteAsync("select-style:body"));Check(ReferenceEquals(after,studio.Session.Project.After));
    studio.CloseTestSession();
});

Test("Document paper and ink switch independently of the app theme without changing EPUB or PDF", () =>
{
    var studio=(StudioWindow)BookProof.App.App.CreateMainWindow(["--demo"]);studio.Show();Dispatcher.UIThread.RunJobs();Pump(studio.StartupTask);
    Pump(studio.ExecuteAsync("mode-edit"));
    var style=BookStyles.Copy(BookStyles.Defaults[0]);style.Properties["color"]="#334455";style.Properties["background-color"]="#fff3cc";
    Pump(studio.Session.ModifyStyleAsync(style));
    var buffer=studio.Session.Open(BookSide.Revision,"book.xhtml");studio.SelectParagraph(buffer,1);Pump(studio.ExecuteAsync("select-style:body"));
    var resources=studio.Session.Project.After!.Resources.ToDictionary(p=>p.Key,p=>p.Value.ToArray());
    var original=studio.Session.Project.Before!.OriginalBytes.ToArray();var pdf=studio.Session.Project.PdfBytes!.ToArray();
    var source=buffer.Draft;var dirty=studio.Session.Dirty;var canUndo=studio.Session.CanUndo;
    Pump(studio.ExecuteAsync("theme-dark"));studio.UpdateLayout();
    Check(studio.FindControl<TextBlock>("StudioAppearanceStatus")!.Text=="Dark");
    Check(((Avalonia.Media.ISolidColorBrush)studio.EditorHost.GetVisualDescendants().OfType<DocumentFlowPanel>().Single().Paper!).Color==Avalonia.Media.Colors.White);
    Check(((Avalonia.Media.ISolidColorBrush)studio.EditorHost.GetVisualDescendants().OfType<SelectableTextBlock>().ElementAt(1).Foreground!).Color==Avalonia.Media.Color.Parse("#334455"));
    Capture("dark-light-paper.png");
    Pump(studio.ExecuteAsync("paper-theme"));studio.UpdateLayout();
    Check(studio.State.DarkPaper);
    Check(((Avalonia.Media.ISolidColorBrush)studio.EditorHost.GetVisualDescendants().OfType<DocumentFlowPanel>().Single().Paper!).Color==Avalonia.Media.Color.Parse("#1F242C"));
    Check(((Avalonia.Media.ISolidColorBrush)studio.EditorHost.GetVisualDescendants().OfType<SelectableTextBlock>().ElementAt(1).Foreground!).Color==Avalonia.Media.Color.Parse("#E4E8EF"));
    Capture("dark-dark-paper.png");
    Pump(studio.ExecuteAsync("theme-light"));Check(studio.State.DarkPaper);
    Pump(studio.ExecuteAsync("paper-theme"));Check(!studio.State.DarkPaper);
    Check(source==buffer.Draft&&studio.Session.Dirty==dirty&&studio.Session.CanUndo==canUndo);
    Check(resources.All(p=>studio.Session.Project.After.Resources[p.Key].SequenceEqual(p.Value))&&resources.Count==studio.Session.Project.After.Resources.Count);
    Check(studio.Session.Project.Before.OriginalBytes.SequenceEqual(original)&&studio.Session.Project.PdfBytes.SequenceEqual(pdf));
    studio.CloseTestSession();
    void Capture(string name)
    {
        if(Environment.GetEnvironmentVariable("BOOKPROOF_CAPTURE_DIR") is not {Length:>0} captures)return;
        Directory.CreateDirectory(captures);studio.CaptureRenderedFrame()?.Save(Path.Combine(captures,name),Avalonia.Media.Imaging.PngBitmapEncoderOptions.Default);
    }
});

Test("Opening a project restores editor mode, context, selection and ribbon preferences", () =>
{
    var studio=new StudioWindow("edit",false);studio.Show();
    Pump(studio.LoadBookAsync(BookSide.Revision,Task.Run(()=>Book.LoadAsync(Path.Combine(root,"samples/revision.epub"))).GetAwaiter().GetResult()));
    studio.State.Flow=DocumentFlow.Continuous;studio.State.Scope=BookViewScope.CurrentHtml;studio.State.DarkPaper=true;
    studio.State.ViewFor(BookSide.Revision,"book.xhtml").SourceFontSize=19;
    Pump(studio.ExecuteAsync("view-code"));var editor=studio.CodeEditors["Revision:book.xhtml"];editor.Select(30,7);
    studio.Ribbon.SelectedIndex=5;Pump(studio.ExecuteAsync("collapse-ribbon"));
    var path=Path.Combine(temp,"workspace.bookproof");Pump(studio.Session.Project.SaveAsync(path));
    var restored=new StudioWindow("compare",false);restored.Show();Pump(restored.LoadProjectLiveAsync(path));
    Check(restored.State.Mode==WorkMode.Edit&&restored.State.Editor==EditorView.Code&&restored.State.Flow==DocumentFlow.Continuous&&restored.State.Scope==BookViewScope.CurrentHtml&&restored.State.DarkPaper);
    Check(restored.State.ActiveSide==BookSide.Revision&&restored.State.ActivePath=="book.xhtml"&&restored.Ribbon.SelectedIndex==5&&restored.State.RibbonCollapsed);
    var opened=restored.CodeEditors["Revision:book.xhtml"];Check(opened.FontSize==19&&opened.SelectionStart==30&&opened.SelectionLength==7);
    Check(ReferenceEquals(restored.State,restored.Session.Workspace)&&ReferenceEquals(restored.State,restored.Session.Project.Workspace)&&!restored.Session.Dirty);
    studio.CloseTestSession();restored.CloseTestSession();
});
Test("Project restores PDF focus and physical page without an initial follow jump", () =>
{
    var studio=(StudioWindow)BookProof.App.App.CreateMainWindow(["--demo"]);studio.Show();Dispatcher.UIThread.RunJobs();Pump(studio.StartupTask);
    Pump(studio.ExecuteAsync("three-way"));studio.State.FollowPdf=false;Pump(studio.ExecuteAsync("pdf-next"));
    var savedPage=studio.Session.Project.PdfPage;studio.State.FollowPdf=true;studio.ActivatePdfSource();
    var path=Path.Combine(temp,"pdf-focus.bookproof");Pump(studio.Session.Project.SaveAsync(path));
    var restored=new StudioWindow("compare",false);restored.Show();Pump(restored.LoadProjectLiveAsync(path));
    Check(restored.State.ThreeWay&&restored.State.PdfFocused&&restored.State.FollowPdf&&restored.Session.Project.PdfPage==savedPage);
    Check(restored.DocumentStatus.Text!.StartsWith("PDF ·")&&restored.Commands["view-code"].All(c=>!c.IsVisible));
    Check(restored.LivePdfCount==studio.LivePdfCount&&!restored.Session.Dirty);
    studio.CloseTestSession();restored.CloseTestSession();
});

Test("Optional ruler stays hidden by default, preserves drafts and returns with the saved project", () =>
{
    var studio=new StudioWindow("edit",false);studio.Show();
    Pump(studio.LoadBookAsync(BookSide.Revision,Task.Run(()=>Book.LoadAsync(Path.Combine(root,"samples/revision.epub"))).GetAwaiter().GetResult()));
    Check(!studio.State.ShowRuler&&!studio.EditorHost.GetVisualDescendants().OfType<DocumentRuler>().Any());
    var buffer=studio.Session.Open(BookSide.Revision,"book.xhtml");var committed=studio.Session.Project.After!.GetDocumentSource(buffer.Path);
    studio.Session.UpdateDraft(buffer,buffer.Draft.Replace("OCR error","Ruler draft"));var pending=buffer.Draft;
    Pump(studio.ExecuteAsync("ruler"));studio.UpdateLayout();
    var ruler=studio.EditorHost.GetVisualDescendants().OfType<DocumentRuler>().Single();Check(ruler.Bounds.Width>100&&ruler.Bounds.Height==20);
    Check(studio.State.ShowRuler&&buffer.Modified&&buffer.Draft==pending&&studio.Session.Project.After.GetDocumentSource(buffer.Path)==committed);
    if(Environment.GetEnvironmentVariable("BOOKPROOF_CAPTURE_DIR") is {Length:>0} captures)
    {Directory.CreateDirectory(captures);studio.CaptureRenderedFrame()?.Save(Path.Combine(captures,"optional-ruler.png"),Avalonia.Media.Imaging.PngBitmapEncoderOptions.Default);}
    Pump(studio.ExecuteAsync("view-code"));Check(studio.State.ShowRuler&&!studio.EditorHost.GetVisualDescendants().OfType<DocumentRuler>().Any()&&studio.Commands["ruler"].All(c=>!c.IsEnabled));
    Pump(studio.ExecuteAsync("view-split"));Check(studio.EditorHost.GetVisualDescendants().OfType<DocumentRuler>().Count()==1);
    Pump(studio.Session.ApplyDraftsAsync());var path=Path.Combine(temp,"ruler.bookproof");Pump(studio.Session.Project.SaveAsync(path));
    var restored=new StudioWindow("compare",false);restored.Show();Pump(restored.LoadProjectLiveAsync(path));
    Check(restored.State.ShowRuler&&restored.EditorHost.GetVisualDescendants().OfType<DocumentRuler>().Count()==1);
    Check(!restored.Session.Project.After!.GetDocumentSource(buffer.Path).Contains("Document view ruler"));
    studio.CloseTestSession();restored.CloseTestSession();
});

Test("Comparison content scope is independent of visible book scope and pending drafts", () =>
{
    string Source(string main,string note)=>"<html xmlns='http://www.w3.org/1999/xhtml'><head><title>Scope fixture</title></head><body><p>"+main+"<a id='r' role='doc-noteref' href='#n'>1</a></p><aside id='n' role='doc-footnote'><p>"+note+" <a role='doc-backlink' href='#r'>back</a></p></aside></body></html>";
    var before=Task.Run(()=>Book.LoadBytesAsync("original.html",System.Text.Encoding.UTF8.GetBytes(Source("Alpha main.","Old note.")))).GetAwaiter().GetResult();
    var after=Task.Run(()=>Book.LoadAsync(Path.Combine(root,"samples/revision.epub"))).GetAwaiter().GetResult();
    Pump(after.ReplaceDocumentSourceAsync("book.xhtml",Source("Beta main.","New note.")));
    var studio=new StudioWindow("compare",false);studio.Show();Pump(studio.LoadBookAsync(BookSide.Original,before));Pump(studio.LoadBookAsync(BookSide.Revision,after));
    Pump(studio.ExecuteAsync("view-code"));Pump(studio.ExecuteAsync("entire-epub"));
    var changes=studio.FindControl<ListBox>("StudioChanges")!;Check(changes.Items.OfType<TextChange>().All(c=>(c.BeforeText+c.AfterText).Contains("main",StringComparison.OrdinalIgnoreCase)||(c.BeforeText+c.AfterText).Contains("Alpha")));
    var mainChanges=changes.Items.OfType<TextChange>().ToArray();Check(mainChanges.Length>0);
    var buffer=studio.Session.Open(BookSide.Revision,"book.xhtml");studio.Session.UpdateDraft(buffer,buffer.Draft.Replace("Beta main.","Pending main draft."));var draft=buffer.Draft;
    Pump(studio.ExecuteAsync("compare-notes"));
    Check(studio.State.Scope==BookViewScope.EntireEpub&&studio.State.Editor==EditorView.Code&&buffer.Modified&&buffer.Draft==draft);
    var notes=changes.Items.OfType<TextChange>().ToArray();Check(notes.Length>0&&notes.All(c=>!(c.BeforeText+c.AfterText).Contains("Alpha")));
    Check(studio.FindControl<MenuItem>("StudioComparisonOptions")!.Header!.ToString()!.Contains("Notes")&&studio.FindControl<TextBlock>("StudioCorrectionCaption")!.Text!.Contains("Footnotes"));
    Pump(studio.ExecuteAsync("compare-all"));Check(changes.Items.OfType<TextChange>().Count()>=2&&studio.State.Scope==BookViewScope.EntireEpub);
    Pump(studio.ExecuteAsync("current-html"));Check(studio.Session.Project.Options.Scope==TextScope.All&&studio.State.Scope==BookViewScope.CurrentHtml&&buffer.Draft==draft);
    Pump(studio.ExecuteAsync("compare-main"));Check(changes.Items.OfType<TextChange>().Select(c=>c.Fingerprint).SequenceEqual(mainChanges.Select(c=>c.Fingerprint)));
    buffer.Discard();Pump(studio.ExecuteAsync("compare-notes"));
    var path=Path.Combine(temp,"comparison-scope.bookproof");Pump(studio.Session.Project.SaveAsync(path));
    var restored=new StudioWindow("compare",false);restored.Show();Pump(restored.LoadProjectLiveAsync(path));
    Check(restored.Session.Project.Options.Scope==TextScope.Footnotes&&restored.State.Scope==BookViewScope.CurrentHtml);
    studio.CloseTestSession();restored.CloseTestSession();
});

Test("Code status reports actual caret, source type, encoding and pending UTF8 export", () =>
{
    System.Text.Encoding.RegisterProvider(System.Text.CodePagesEncodingProvider.Instance);
    var original=Task.Run(()=>Book.LoadBytesAsync("legacy.html",System.Text.Encoding.GetEncoding(1250).GetBytes("<html><head><meta charset='windows-1250'/></head><body><p>Legacy source.</p></body></html>"))).GetAwaiter().GetResult();
    var studio=new StudioWindow("compare",false);studio.Show();Pump(studio.LoadBookAsync(BookSide.Original,original));
    Pump(studio.ExecuteAsync("view-code"));
    Check(studio.SourcePositionStatus.IsVisible&&studio.SourcePositionStatus.Text!.Contains("HTML · WINDOWS-1250")&&studio.DocumentStatus.Text!.Contains("Read-only"));
    Pump(studio.LoadBookAsync(BookSide.Revision,Task.Run(()=>Book.LoadAsync(Path.Combine(root,"samples/revision.epub"))).GetAwaiter().GetResult()));Pump(studio.ExecuteAsync("view-code"));
    var source=studio.CodeEditors["Revision:book.xhtml"];source.TextArea.Focus();source.CaretOffset=source.Text.IndexOf("judgement",StringComparison.Ordinal)+4;Dispatcher.UIThread.RunJobs();
    Check(studio.SourcePositionStatus.Text!.Contains($"XHTML · UTF-8 · Source {source.TextArea.Caret.Line}:{source.TextArea.Caret.Column}"));
    source.Text=source.Text.Replace("OCR error","Status draft");Dispatcher.UIThread.RunJobs();
    Check(studio.SourcePositionStatus.Text!.Contains("UTF-8 on Apply")&&studio.DocumentStatus.Text!.Contains("Draft"));
    Pump(studio.ExecuteAsync("view-design"));Check(!studio.SourcePositionStatus.IsVisible);
    studio.CloseTestSession();
});

Test("Saving a snapshot cannot mark a later draft as saved and restores editor input", () =>
{
    var studio=new StudioWindow("edit",false);studio.Show();
    Pump(studio.LoadBookAsync(BookSide.Revision,Task.Run(()=>Book.LoadAsync(Path.Combine(root,"samples/revision.epub"))).GetAwaiter().GetResult()));
    Pump(studio.ExecuteAsync("view-code"));var buffer=studio.Session.Open(BookSide.Revision,"book.xhtml");studio.Session.UpdateDraft(buffer,buffer.Draft.Replace("OCR error","Saved snapshot"));
    var entered=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);var release=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
    studio.ProjectSaveOverride=async(project,path)=>{entered.SetResult();await release.Task;await project.SaveAsync(path);};
    var path=Path.Combine(temp,"save-snapshot.bookproof");var saving=studio.SaveProjectToAsync(path);Pump(entered.Task);
    Check(!studio.DocumentHost.IsEnabled&&studio.Commands["save"].All(c=>!c.IsEnabled));
    Check(studio.SaveLabel.Text=="Saving…"&&studio.Commands["export"].All(c=>!c.IsEnabled));
    Check(studio.Commands["save"].All(c=>Avalonia.Automation.AutomationProperties.GetName(c)=="Saving… project"));
    studio.Session.UpdateDraft(buffer,buffer.Draft.Replace("Saved snapshot","Newer unsaved draft"));
    Pump(studio.ExecuteAsync("mode-compare"));Check(studio.State.Mode==WorkMode.Edit);
    release.SetResult();Pump(saving);
    var saved=Task.Run(()=>ReviewProject.LoadAsync(path)).GetAwaiter().GetResult();
    Check(saved.After!.GetDocumentSource(buffer.Path).Contains("Saved snapshot")&&!saved.After.GetDocumentSource(buffer.Path).Contains("Newer unsaved draft"));
    Check(studio.Session.Dirty&&buffer.Modified&&buffer.Draft.Contains("Newer unsaved draft")&&studio.SaveLabel.Text!="✓ Saved");
    Check(studio.DocumentHost.IsEnabled&&studio.Commands["save"].All(c=>c.IsEnabled)&&studio.GlobalStatus.Text!.Contains("newer changes"));
    studio.CloseTestSession();
});
Test("Failed save preserves the existing file and never displays Saved", () =>
{
    var studio=new StudioWindow("edit",false);studio.Show();
    Pump(studio.LoadBookAsync(BookSide.Revision,Task.Run(()=>Book.LoadAsync(Path.Combine(root,"samples/revision.epub"))).GetAwaiter().GetResult()));
    var path=Path.Combine(temp,"failed-save.bookproof");Pump(studio.Session.Project.SaveAsync(path));var previous=File.ReadAllBytes(path);studio.Session.MarkSaved();
    var buffer=studio.Session.Open(BookSide.Revision,"book.xhtml");studio.Session.UpdateDraft(buffer,buffer.Draft.Replace("OCR error","Retained after failure"));
    studio.ProjectSaveOverride=(_,_)=>Task.FromException(new IOException("Simulated write failure"));var failed=false;
    try{Pump(studio.SaveProjectToAsync(path));}catch(IOException){failed=true;}
    Check(failed&&studio.SaveLabel.Text=="Save failed"&&studio.Session.Dirty&&buffer.Draft.Contains("Retained after failure"));
    Check(File.ReadAllBytes(path).SequenceEqual(previous)&&studio.DocumentHost.IsEnabled&&studio.GlobalStatus.Text!.Contains("Simulated write failure"));
    Pump(studio.RefreshLiveAsync());Check(studio.SaveLabel.Text=="Save failed"&&studio.Commands["save"].All(c=>c.Classes.Contains("studio-file-error")));
    Check(studio.Commands["save"].All(c=>Avalonia.Automation.AutomationProperties.GetName(c)=="Retry save project"));
    studio.ProjectSaveOverride=null;Pump(studio.SaveProjectToAsync(path));
    Check(studio.SaveLabel.Text=="✓ Saved"&&studio.Commands["save"].All(c=>!c.Classes.Contains("studio-file-error"))&&!File.ReadAllBytes(path).SequenceEqual(previous));
    studio.CloseTestSession();
});
Test("Closing during a save waits for the completed atomic project", () =>
{
    var studio=new StudioWindow("edit",false);studio.Show();
    Pump(studio.LoadBookAsync(BookSide.Revision,Task.Run(()=>Book.LoadAsync(Path.Combine(root,"samples/revision.epub"))).GetAwaiter().GetResult()));
    var entered=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);var release=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
    studio.ProjectSaveOverride=async(project,path)=>{entered.SetResult();await release.Task;await project.SaveAsync(path);};
    var path=Path.Combine(temp,"close-save.bookproof");var saving=studio.SaveProjectToAsync(path);Pump(entered.Task);
    studio.Close();Dispatcher.UIThread.RunJobs();Check(studio.IsVisible);
    release.SetResult();Pump(saving);Dispatcher.UIThread.RunJobs();Check(!studio.IsVisible&&File.Exists(path));
});

Test("Command search opens by keyboard and explains unavailable commands", () =>
{
    var studio=new StudioWindow("compare",false);studio.Show();
    studio.KeyPress(Key.P,RawInputModifiers.Control|RawInputModifiers.Shift,PhysicalKey.P,"P");Dispatcher.UIThread.RunJobs();
    var palette=studio.ActiveCommandPalette;Check(palette!=null&&palette.IsVisible);
    palette!.Query.Text="export";Dispatcher.UIThread.RunJobs();
    var result=palette.Results.Items.OfType<CommandMatch>().Single(c=>c.Id=="export");Check(result.DisabledReason!=null);
    palette.Results.SelectedItem=result;palette.RaiseEvent(new KeyEventArgs {RoutedEvent=InputElement.KeyDownEvent,Key=Key.Enter});Dispatcher.UIThread.RunJobs();
    Check(palette.IsVisible&&palette.FindControl<TextBlock>("CommandHint")!.Text!.Contains("revision EPUB"));
    palette.RaiseEvent(new KeyEventArgs {RoutedEvent=InputElement.KeyDownEvent,Key=Key.Escape});Dispatcher.UIThread.RunJobs();
    Check(studio.ActiveCommandPalette==null&&!studio.Session.Dirty);studio.CloseTestSession();
});
Test("Command search runs a real content command and navigates to Inspector without losing three sources", () =>
{
    var studio=(StudioWindow)BookProof.App.App.CreateMainWindow(["--demo"]);studio.Show();Dispatcher.UIThread.RunJobs();Pump(studio.StartupTask);
    var buffer=studio.Session.Open(BookSide.Revision,"book.xhtml");studio.Session.UpdateDraft(buffer,buffer.Draft.Replace("OCR error","Search draft"));var draft=buffer.Draft;
    var task=studio.ExecuteAsync("command-search");Dispatcher.UIThread.RunJobs();var palette=studio.ActiveCommandPalette!;
    palette.Query.Text="footnotes";Dispatcher.UIThread.RunJobs();palette.Results.SelectedItem=palette.Results.Items.OfType<CommandMatch>().Single(c=>c.Id=="compare-notes");
    palette.RaiseEvent(new KeyEventArgs {RoutedEvent=InputElement.KeyDownEvent,Key=Key.Enter});Pump(task);
    Check(studio.Session.Project.Options.Scope==TextScope.Footnotes&&buffer.Modified&&buffer.Draft==draft);
    Pump(studio.ExecuteAsync("three-way"));Check(!studio.InspectorHost.IsVisible);
    task=studio.ExecuteAsync("command-search");Dispatcher.UIThread.RunJobs();palette=studio.ActiveCommandPalette!;palette.Query.Text="inspector";Dispatcher.UIThread.RunJobs();
    palette.Results.SelectedIndex=0;palette.RaiseEvent(new KeyEventArgs {RoutedEvent=InputElement.KeyDownEvent,Key=Key.Enter});Pump(task);
    Check(studio.InspectorHost.IsVisible&&studio.State.ThreeWay&&studio.State.InspectorPinned&&((Grid)studio.EditorHost.Content!).ColumnDefinitions.Count==5);
    Pump(studio.RefreshLiveAsync());Check(studio.InspectorHost.IsVisible&&buffer.Draft==draft);
    studio.CloseTestSession();
});

Test("EPUB export protects every live input before applying pending drafts", () =>
{
    var directory=Path.Combine(temp,"export-inputs");Directory.CreateDirectory(directory);
    var original=Path.Combine(directory,"original.epub");var revision=Path.Combine(directory,"revision.epub");var pdf=Path.Combine(directory,"scan.epub");
    File.Copy(Path.Combine(root,"samples/revision.epub"),original);File.Copy(original,revision);File.Copy(Path.Combine(root,"samples/source.pdf"),pdf);
    var studio=new StudioWindow("compare",false);studio.Show();
    Pump(studio.LoadBookAsync(BookSide.Original,Task.Run(()=>Book.LoadAsync(original)).GetAwaiter().GetResult()));
    Pump(studio.LoadBookAsync(BookSide.Revision,Task.Run(()=>Book.LoadAsync(revision)).GetAwaiter().GetResult()));
    Pump(studio.LoadLivePdfAsync(File.ReadAllBytes(pdf),"scan.pdf",sourcePath:pdf));
    var projectPath=Path.Combine(directory,"project.epub");Pump(studio.SaveProjectToAsync(projectPath));
    var paths=new[]{original,revision,pdf,projectPath};var before=paths.Select(File.ReadAllBytes).ToArray();
    var buffer=studio.Session.Open(BookSide.Revision,"book.xhtml");studio.Session.UpdateDraft(buffer,buffer.Draft.Replace("OCR error","Protected draft"));var draft=buffer.Draft;
    foreach(var path in paths)
    {var rejected=false;try{Pump(studio.ExportRevisionToAsync(path));}catch(InvalidOperationException){rejected=true;}Check(rejected&&buffer.Modified&&buffer.Draft==draft);}
    for(var i=0;i<paths.Length;i++)Check(File.ReadAllBytes(paths[i]).SequenceEqual(before[i]));
    studio.CloseTestSession();
});
Test("EPUB export writes a revision copy and malformed drafts cannot reach the destination", () =>
{
    var studio=new StudioWindow("edit",false);studio.Show();
    Pump(studio.LoadBookAsync(BookSide.Revision,Task.Run(()=>Book.LoadAsync(Path.Combine(root,"samples/revision.epub"))).GetAwaiter().GetResult()));
    var buffer=studio.Session.Open(BookSide.Revision,"book.xhtml");studio.Session.UpdateDraft(buffer,buffer.Draft.Replace("OCR error","Exported draft"));
    var path=Path.Combine(temp,"reviewed-copy.epub");Pump(studio.ExportRevisionToAsync(path));
    var loaded=Task.Run(()=>Book.LoadAsync(path)).GetAwaiter().GetResult();
    Check(loaded.GetDocumentSource("book.xhtml").Contains("Exported draft")&&!buffer.Modified&&studio.Session.Dirty);
    Check(studio.Session.Project.After!.SourcePath==Path.Combine(root,"samples/revision.epub"));
    var bytes=File.ReadAllBytes(path);studio.Session.UpdateDraft(buffer,"<html><broken>");var invalid=buffer.Draft;
    var rejected=false;try{Pump(studio.ExportRevisionToAsync(path));}catch(InvalidDataException){rejected=true;}
    Check(rejected&&buffer.Modified&&buffer.Draft==invalid&&File.ReadAllBytes(path).SequenceEqual(bytes));studio.CloseTestSession();
});

Test("File commands follow live inputs, invalid drafts and export validation", () =>
{
    var studio=new StudioWindow("edit",false);studio.Show();
    Check(studio.Commands["save"].All(c=>!c.IsEnabled)&&studio.Commands["export"].All(c=>!c.IsEnabled));
    var sample=Path.Combine(root,"samples/revision.epub");
    Pump(studio.LoadBookAsync(BookSide.Original,Task.Run(()=>Book.LoadAsync(sample)).GetAwaiter().GetResult()));
    Check(studio.Commands["save"].All(c=>c.IsEnabled)&&studio.Commands["export"].All(c=>!c.IsEnabled));
    Pump(studio.LoadBookAsync(BookSide.Revision,Task.Run(()=>Book.LoadAsync(sample)).GetAwaiter().GetResult()));
    Check(studio.Commands["export"].All(c=>c.IsEnabled&&c.Classes.Contains("studio-primary")));
    var buffer=studio.Session.Open(BookSide.Revision,"book.xhtml");var valid=buffer.Draft;
    studio.Session.UpdateDraft(buffer,"<html><broken>");
    Check(studio.Commands["save"].All(c=>!c.IsEnabled)&&studio.Commands["export"].All(c=>!c.IsEnabled));
    Check(studio.Commands["save"].All(c=>Avalonia.Automation.AutomationProperties.GetHelpText(c)?.Contains("book.xhtml")==true));
    studio.Session.UpdateDraft(buffer,valid.Replace("</body>","<script>void(0)</script></body>"));
    Check(studio.Commands["save"].All(c=>c.IsEnabled)&&studio.Commands["export"].All(c=>c.IsEnabled));
    Pump(studio.Session.ApplyDraftsAsync());Pump(studio.RefreshLiveAsync());
    Check(studio.Commands["save"].All(c=>c.IsEnabled)&&studio.Commands["export"].All(c=>!c.IsEnabled));
    Check(studio.SearchCommandsFor("export").Single(c=>c.Id=="export").DisabledReason!.Contains("validation"));
    studio.Session.UpdateDraft(buffer,valid);Check(studio.Commands["export"].All(c=>c.IsEnabled));
    studio.CloseTestSession();
});
Test("Blocked Save and Export navigate inactive invalid drafts without applying any source or writing files", () =>
{
    var studio=new StudioWindow("edit",false);studio.Show();var book=NavigationBook();Pump(studio.LoadBookAsync(BookSide.Revision,book));var bytes=book.Resources.ToDictionary(r=>r.Key,r=>r.Value.ToArray());
    var first=studio.Session.Open(BookSide.Revision,"book.xhtml");var second=studio.Session.Open(BookSide.Revision,"second.xhtml");var valid=first.Draft;studio.Session.UpdateDraft(first,first.Draft+"<!-- valid pending draft -->");
    const string bad="<html xmlns='http://www.w3.org/1999/xhtml'>\r\n<head/><body><p>Č😀</wrong></body></html>";studio.Session.UpdateDraft(second,bad);var pending=first.Draft;var version=studio.Session.ChangeVersion;var saves=0;var exports=0;
    studio.ProjectSaveOverride=(_,_)=>{saves++;return Task.CompletedTask;};studio.RevisionExportOverride=(_,_,_)=>{exports++;return Task.CompletedTask;};
    studio.RaiseEvent(new KeyEventArgs {RoutedEvent=InputElement.KeyDownEvent,Key=Key.S,KeyModifiers=KeyModifiers.Control});Pump(studio.FileBlockNavigationTask);
    Check(studio.State.ActivePath=="second.xhtml"&&studio.State.Editor==EditorView.Code&&studio.CodeEditors["Revision:second.xhtml"].SelectedText=="wrong"&&studio.CodeEditors["Revision:second.xhtml"].IsKeyboardFocusWithin);
    Check(studio.FindControl<TabControl>("StudioToolTabs")!.SelectedIndex==1&&studio.GlobalStatus.Text!.Contains("No files were written")&&studio.GlobalStatus.Text.Contains("second.xhtml"));
    Check(first.Draft==pending&&second.Draft==bad&&studio.Session.ChangeVersion==version&&bytes.All(r=>book.Resources[r.Key].SequenceEqual(r.Value))&&saves==0&&exports==0);
    studio.ActivateBookSource(BookSide.Revision,"book.xhtml");Pump(studio.ExecuteAsync("view-design"));Pump(studio.ExecuteAsync("export"));Check(studio.State.ActivePath=="second.xhtml"&&studio.GlobalStatus.Text!.Contains("exporting")&&second.Draft==bad&&saves==0&&exports==0);
    Check(studio.SearchCommandsFor("blocking Save").Single().DisabledReason==null);studio.ActivateBookSource(BookSide.Revision,"book.xhtml");Pump(studio.ExecuteAsync("show-blocking-error"));Check(studio.State.ActivePath=="second.xhtml"&&first.Draft==pending&&second.Draft==bad);
    var path=Path.Combine(temp,"invalid-blocked.bookproof");try{Pump(studio.SaveProjectToAsync(path));throw new Exception("Invalid project was saved");}catch(InvalidDataException){}
    Check(!File.Exists(path)&&saves==0&&first.Modified&&second.Draft==bad&&bytes.All(r=>book.Resources[r.Key].SequenceEqual(r.Value)));
    studio.CloseTestSession();
});
Test("Blocked semantic Export navigates committed errors and profile failures without claiming a write", () =>
{
    var book=NavigationBook();var source=book.GetDocumentSource("second.xhtml").Replace("</body>","<p id='export-duplicate'>A</p><p id='export-duplicate'>B</p></body>");Pump(book.ReplaceDocumentSourceAsync("second.xhtml",source));
    var studio=new StudioWindow("edit",false);studio.Show();Pump(studio.LoadBookAsync(BookSide.Revision,book));studio.FindControl<ComboBox>("StudioProblemFilter")!.SelectedIndex=2;
    Pump(studio.ExecuteAsync("export"));Check(studio.State.ActivePath=="second.xhtml"&&studio.CodeEditors["Revision:second.xhtml"].SelectedText=="<p id='export-duplicate'>"&&studio.GlobalStatus.Text!.Contains("Export blocked")&&studio.GlobalStatus.Text.Contains("No files were written"));
    Check(studio.FindControl<ComboBox>("StudioProblemFilter")!.SelectedIndex==1&&studio.FindControl<ListBox>("StudioProblems")!.SelectedItem is InspectionRow {Severity:"Error"});
    studio.Session.Project.Profile.AllowedElements.Remove("p");studio.Session.Touch();Pump(studio.ExecuteAsync("export"));Check(studio.GlobalStatus.Text!.Contains("stale")&&studio.GlobalStatus.Text.Contains("No files were written"));
    studio.Session.Project.Profile.AllowedElements=null!;Pump(studio.ExecuteAsync("validation"));Pump(studio.ExecuteAsync("export"));Check(studio.GlobalStatus.Text!.Contains("Validation failed")&&studio.FindControl<TabControl>("StudioToolTabs")!.SelectedIndex==1&&!studio.Session.HasDrafts);
    studio.Session.Project.Profile=new ValidationProfile {BlockExportOnErrors=false};Pump(studio.ExecuteAsync("validation"));Check(studio.SearchCommandsFor("blocking Save").Single().DisabledReason!=null);studio.CloseTestSession();
});
Test("Busy export locks input and defers closing without losing a late draft", () =>
{
    var studio=new StudioWindow("edit",false);studio.Show();
    Pump(studio.LoadBookAsync(BookSide.Revision,Task.Run(()=>Book.LoadAsync(Path.Combine(root,"samples/revision.epub"))).GetAwaiter().GetResult()));
    Pump(studio.ExecuteAsync("view-code"));var buffer=studio.Session.Open(BookSide.Revision,"book.xhtml");
    studio.Session.UpdateDraft(buffer,buffer.Draft.Replace("OCR error","Export snapshot"));
    var entered=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);var release=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
    studio.RevisionExportOverride=async(book,path,inputs)=>{entered.SetResult();await release.Task;await EpubExport.WriteCopyAsync(book,path,inputs);};
    var path=Path.Combine(temp,"busy-export.epub");var exporting=studio.ExportRevisionToAsync(path);Pump(entered.Task);
    Check(!studio.DocumentHost.IsEnabled&&studio.Commands["save"].All(c=>!c.IsEnabled)&&studio.Commands["export"].All(c=>!c.IsEnabled));
    Check(studio.Commands["export"].All(c=>Avalonia.Automation.AutomationProperties.GetName(c)=="Exporting…"));
    studio.Session.UpdateDraft(buffer,buffer.Draft.Replace("Export snapshot","Late export draft"));
    Pump(studio.ExecuteAsync("mode-compare"));Check(studio.State.Mode==WorkMode.Edit);
    var rejected=false;try{Pump(studio.SaveProjectToAsync(Path.Combine(temp,"export-busy.bookproof")));}catch(InvalidOperationException){rejected=true;}Check(rejected);
    var confirms=0;studio.ConfirmChoiceOverride=()=>{confirms++;return Task.FromResult("cancel");};
    studio.Close();Dispatcher.UIThread.RunJobs();Check(studio.IsVisible&&confirms==0);
    release.SetResult();Pump(exporting);
    var exported=Task.Run(()=>Book.LoadAsync(path)).GetAwaiter().GetResult();
    Check(exported.GetDocumentSource("book.xhtml").Contains("Export snapshot")&&!exported.GetDocumentSource("book.xhtml").Contains("Late export draft"));
    Check(studio.IsVisible&&confirms==1&&studio.DocumentHost.IsEnabled&&buffer.Modified&&buffer.Draft.Contains("Late export draft")&&studio.Session.Dirty);
    Check(studio.Commands["export"].All(c=>c.IsEnabled)&&studio.CodeEditors["Revision:book.xhtml"].IsKeyboardFocusWithin);
    studio.CloseTestSession();
});
Test("Export failure retains output and shows an accessible retry state until success", () =>
{
    var studio=new StudioWindow("edit",false);studio.Show();
    Pump(studio.LoadBookAsync(BookSide.Revision,Task.Run(()=>Book.LoadAsync(Path.Combine(root,"samples/revision.epub"))).GetAwaiter().GetResult()));studio.Session.MarkSaved();
    var path=Path.Combine(temp,"retry-export.epub");File.WriteAllText(path,"Previous exported copy");
    studio.RevisionExportOverride=(_,_,_)=>Task.FromException(new IOException("Export target is unavailable"));
    var failed=false;try{Pump(studio.ExportRevisionToAsync(path));}catch(IOException){failed=true;}
    Check(failed&&File.ReadAllText(path)=="Previous exported copy"&&studio.DocumentHost.IsEnabled&&!studio.Session.Dirty);
    Pump(studio.RefreshLiveAsync());
    Check(studio.Commands["export"].All(c=>c.IsEnabled&&c.Classes.Contains("studio-file-error")&&Avalonia.Automation.AutomationProperties.GetName(c)=="Retry export"));
    Check(studio.Commands["export"].All(c=>Avalonia.Automation.AutomationProperties.GetHelpText(c)?.Contains("Export target is unavailable")==true));
    if(Environment.GetEnvironmentVariable("BOOKPROOF_CAPTURE_DIR") is {Length:>0} captures)
    {Directory.CreateDirectory(captures);studio.UpdateLayout();studio.CaptureRenderedFrame()?.Save(Path.Combine(captures,"file-command-error.png"),Avalonia.Media.Imaging.PngBitmapEncoderOptions.Default);}
    studio.RevisionExportOverride=null;Pump(studio.ExportRevisionToAsync(path));
    Check(studio.Commands["export"].All(c=>!c.Classes.Contains("studio-file-error")&&Avalonia.Automation.AutomationProperties.GetName(c)=="Export EPUB"));
    Check(!studio.Session.Dirty&&File.ReadAllBytes(path).Take(2).SequenceEqual(new byte[]{0x50,0x4b}));studio.CloseTestSession();
});

Test("Book explorer lists every resource and exposes original roles and real source navigation", () =>
{
    var book=Task.Run(()=>Book.LoadAsync(Path.Combine(root,"samples/revision.epub"))).GetAwaiter().GetResult();
    book.Resources["cover.png"]=[0xff,0x89,0];book.Resources["body.woff2"]=[0xff,0x80];book.Resources["reader.css"]=System.Text.Encoding.UTF8.GetBytes("p { color: blue; }");
    var studio=new StudioWindow("compare",false);studio.Show();
    Pump(studio.LoadBookAsync(BookSide.Revision,book));Pump(studio.LoadBookAsync(BookSide.Original,Task.Run(()=>Book.LoadBytesAsync("baseline.epub",book.ExportBytesAsync().GetAwaiter().GetResult())).GetAwaiter().GetResult()));
    var tree=studio.FindControl<TreeView>("StudioBookTree")!;var nodes=TreeNodes(tree).ToArray();
    var files=nodes.Where(n=>n.Tag is ExplorerResource||n.Tag is DocumentLocation {SourceOffset:null}).ToArray();
    Check(files.Length==book.Resources.Count*2&&files.Select(n=>n.Tag).Distinct().Count()==files.Length);
    foreach(var group in Enum.GetValues<ResourceGroup>())Check(nodes.Any(n=>Equals(n.Tag,"Revision:group:"+group)));
    Check(nodes.Where(n=>n.Tag is ExplorerResource {Side:BookSide.Original}||n.Tag is DocumentLocation {Side:BookSide.Original,SourceOffset:null}).All(n=>Avalonia.Automation.AutomationProperties.GetName(n)?.Contains("Read-only")==true));
    tree.SelectedItem=nodes.Single(n=>n.Tag is DocumentLocation {Side:BookSide.Revision,Path:"reader.css",SourceOffset:null});Dispatcher.UIThread.RunJobs();
    Check(studio.State.ActivePath=="reader.css"&&studio.State.Editor==EditorView.Code&&studio.CodeEditors["Revision:reader.css"].IsReadOnly&&studio.CodeEditors["Revision:reader.css"].SyntaxHighlighting.Name=="CSS");
    var folder=TreeNodes(tree).Single(n=>Equals(n.Tag,"Revision:group:Styles"));Check(folder.IsExpanded);
    Pump(studio.RefreshLiveAsync());Check(TreeNodes(tree).Single(n=>Equals(n.Tag,"Revision:group:Styles")).IsExpanded);
    studio.CloseTestSession();
});
Test("Book explorer binary inspection and failed text opening preserve the current editor and drafts", () =>
{
    var book=Task.Run(()=>Book.LoadAsync(Path.Combine(root,"samples/revision.epub"))).GetAwaiter().GetResult();
    book.Resources["cover.png"]=[0xff,0x89,0];book.Resources["invalid.css"]=[0xff,0xff];
    var studio=new StudioWindow("edit",false);studio.Show();Pump(studio.LoadBookAsync(BookSide.Revision,book));Pump(studio.ExecuteAsync("view-code"));
    var buffer=studio.Session.Open(BookSide.Revision,"book.xhtml");studio.Session.UpdateDraft(buffer,buffer.Draft.Replace("OCR error","Explorer draft"));
    var draft=buffer.Draft;var editor=studio.CodeEditors["Revision:book.xhtml"];var tree=studio.FindControl<TreeView>("StudioBookTree")!;
    tree.SelectedItem=TreeNodes(tree).Single(n=>n.Tag is ExplorerResource {Side:BookSide.Revision,Path:"cover.png"});Dispatcher.UIThread.RunJobs();
    var details=studio.FindControl<SelectableTextBlock>("StudioResourceDetails")!;
    Check(details.IsVisible&&details.Text!.Contains("image/png")&&details.Text.Contains("3 committed bytes")&&studio.InspectorHost.IsVisible);
    Check(studio.State.ActivePath=="book.xhtml"&&ReferenceEquals(editor,studio.CodeEditors["Revision:book.xhtml"])&&!studio.Session.Buffers.Any(b=>b.Path=="cover.png")&&buffer.Draft==draft);
    Pump(studio.RefreshLiveAsync());Check(tree.SelectedItem is TreeViewItem {Tag:ExplorerResource {Path:"cover.png"}}&&details.IsVisible);
    tree.SelectedItem=TreeNodes(tree).Single(n=>n.Tag is DocumentLocation {Path:"invalid.css",SourceOffset:null});Dispatcher.UIThread.RunJobs();
    Check(studio.GlobalStatus.Text!.StartsWith("Could not open resource:")&&studio.State.ActivePath=="book.xhtml"&&buffer.Draft==draft&&!studio.Session.Buffers.Any(b=>b.Path=="invalid.css"));
    if(Environment.GetEnvironmentVariable("BOOKPROOF_CAPTURE_DIR") is {Length:>0} captures)
    {Directory.CreateDirectory(captures);studio.UpdateLayout();studio.CaptureRenderedFrame()?.Save(Path.Combine(captures,"resource-explorer.png"),Avalonia.Media.Imaging.PngBitmapEncoderOptions.Default);}
    studio.CloseTestSession();
});

Test("Explorer navigation reveals actual Design anchors in both flows and book scopes", () =>
{
    foreach(var flow in Enum.GetValues<DocumentFlow>())foreach(var scope in Enum.GetValues<BookViewScope>())
    {
        var studio=new StudioWindow("edit",false);studio.Show();Pump(studio.LoadBookAsync(BookSide.Revision,NavigationBook()));
        studio.State.Flow=flow;studio.State.Scope=scope;Pump(studio.RefreshLiveAsync());studio.Session.MarkSaved();
        var tree=studio.FindControl<TreeView>("StudioBookTree")!;
        tree.SelectedItem=TreeNodes(tree).Single(n=>n.Tag is ExplorerHeading {Location:{Side:BookSide.Revision,Path:"second.xhtml",ElementId:"target-heading"}});Dispatcher.UIThread.RunJobs();studio.UpdateLayout();
        Check(studio.State.ActivePath=="second.xhtml"&&studio.State.Scope==scope&&studio.State.Flow==flow&&studio.State.Editor==EditorView.Design);
        var target=studio.EditorHost.GetVisualDescendants().OfType<Grid>().Single(c=>c.Tag is DocumentLocation {Path:"second.xhtml",ElementId:"target-heading"});
        var scroll=target.GetVisualAncestors().OfType<ScrollViewer>().First();var y=target.TranslatePoint(default,scroll)!.Value.Y;
        Check(scroll.Offset.Y>0&&y>=-2&&y<scroll.Bounds.Height,$"Design anchor stayed outside {flow}/{scope}: offset={scroll.Offset.Y}, y={y}, viewport={scroll.Bounds.Height}");
        Check(studio.State.ViewFor(BookSide.Revision,"second.xhtml").Position?.ElementId=="target-heading"&&!studio.Session.Dirty&&!studio.Session.HasDrafts);
        studio.CloseTestSession();
    }
});
Test("Explorer navigation resolves shifted draft anchors and refuses invalid source positions", () =>
{
    var studio=new StudioWindow("edit",false);studio.Show();Pump(studio.LoadBookAsync(BookSide.Revision,NavigationBook()));
    studio.State.ViewFor(BookSide.Revision,"second.xhtml").Editor=EditorView.Code;
    var tree=studio.FindControl<TreeView>("StudioBookTree")!;var target=TreeNodes(tree).Single(n=>n.Tag is ExplorerHeading {Location:{Path:"second.xhtml",ElementId:"target-heading"}});
    var buffer=studio.Session.Open(BookSide.Revision,"second.xhtml");studio.Session.UpdateDraft(buffer,buffer.Draft.Replace("<body>","<body><!-- moved source anchor -->\n"));var draft=buffer.Draft;
    tree.SelectedItem=target;Dispatcher.UIThread.RunJobs();studio.UpdateLayout();
    var editor=studio.CodeEditors["Revision:second.xhtml"];
    Check(editor.CaretOffset==draft.IndexOf("<h2 id='target-heading'>",StringComparison.Ordinal)&&editor.IsKeyboardFocusWithin&&buffer.Draft==draft&&buffer.Modified);
    Check(studio.State.ViewFor(BookSide.Revision,"second.xhtml").Position?.ElementId=="target-heading");
    editor.Text="<html><broken>";editor.CaretOffset=3;
    tree.SelectedItem=TreeNodes(tree).Single(n=>n.Tag is DocumentLocation {Path:"second.xhtml",SourceOffset:null});Dispatcher.UIThread.RunJobs();
    editor=studio.CodeEditors["Revision:second.xhtml"];editor.CaretOffset=3;
    tree.SelectedItem=TreeNodes(tree).Single(n=>n.Tag is ExplorerHeading {Location:{Path:"second.xhtml",ElementId:"target-heading"}});Dispatcher.UIThread.RunJobs();
    Check(editor.Text=="<html><broken>"&&editor.CaretOffset==3&&ReferenceEquals(editor,studio.CodeEditors["Revision:second.xhtml"])&&studio.GlobalStatus.Text!.Contains("invalid source draft"));
    studio.CloseTestSession();
});
Test("Explorer navigation refreshes ambiguous draft headings before selecting a current source location", () =>
{
    var book=NavigationBook();var draft=book.GetDocumentSource("second.xhtml").Replace("<h2 id='target-heading'>Shared title</h2>","<h2>Duplicate</h2>\n<h2>Duplicate</h2>");
    Pump(book.ReplaceDocumentSourceAsync("second.xhtml",draft));
    var studio=new StudioWindow("edit",false);studio.Show();Pump(studio.LoadBookAsync(BookSide.Revision,book));
    studio.ActivateBookSource(BookSide.Revision,"second.xhtml");Pump(studio.ExecuteAsync("view-code"));
    var tree=studio.FindControl<TreeView>("StudioBookTree")!;
    var target=TreeNodes(tree).Last(n=>n.Tag is ExplorerHeading {Location:{Path:"second.xhtml",ElementId:null},Label:"h2 · Duplicate"});
    var editor=studio.CodeEditors["Revision:second.xhtml"];var buffer=studio.Session.Open(BookSide.Revision,"second.xhtml");
    studio.Session.UpdateDraft(buffer,buffer.Draft.Replace("<body>","<body><!-- inserted before duplicate headings -->"));var changed=buffer.Draft;
    tree.SelectedItem=target;Dispatcher.UIThread.RunJobs();
    Check(studio.GlobalStatus.Text!.Contains("outline was refreshed")&&ReferenceEquals(editor,studio.CodeEditors["Revision:second.xhtml"])&&buffer.Draft==changed);
    tree.SelectedItem=TreeNodes(tree).Last(n=>n.Tag is ExplorerHeading {Location:{Path:"second.xhtml",ElementId:null},Label:"h2 · Duplicate"});Dispatcher.UIThread.RunJobs();
    Check(studio.CodeEditors["Revision:second.xhtml"].CaretOffset==changed.LastIndexOf("<h2>Duplicate</h2>",StringComparison.Ordinal)&&buffer.Draft==changed);
    studio.CloseTestSession();
});

Test("Explorer navigation retains original bytes and opens auxiliary document anchors", () =>
{
    var book=NavigationBook();var bytes=book.Resources.ToDictionary(r=>r.Key,r=>r.Value.ToArray());
    var studio=new StudioWindow("compare",false);studio.Show();Pump(studio.LoadBookAsync(BookSide.Revision,NavigationBook()));Pump(studio.LoadBookAsync(BookSide.Original,book));
    var tree=studio.FindControl<TreeView>("StudioBookTree")!;
    tree.SelectedItem=TreeNodes(tree).Single(n=>n.Tag is ExplorerHeading {Location:{Side:BookSide.Original,Path:"second.xhtml",ElementId:"inline-anchor"}});Dispatcher.UIThread.RunJobs();studio.UpdateLayout();
    Check(studio.State.ActiveSide==BookSide.Original&&studio.State.ActivePath=="second.xhtml"&&studio.Session.Open(BookSide.Original,"second.xhtml").ReadOnly);
    Check(studio.State.ViewFor(BookSide.Original,"second.xhtml").Position?.ElementId=="inline-anchor"&&bytes.All(r=>book.Resources[r.Key].SequenceEqual(r.Value)));
    studio.State.Scope=BookViewScope.EntireEpub;Pump(studio.RefreshLiveAsync());
    tree.SelectedItem=TreeNodes(tree).Single(n=>n.Tag is ExplorerHeading {Location:{Side:BookSide.Revision,Path:"nav.xhtml",ElementId:"toc-heading"}});Dispatcher.UIThread.RunJobs();studio.UpdateLayout();
    Check(studio.State.ActiveSide==BookSide.Revision&&studio.State.ActivePath=="nav.xhtml"&&studio.State.Scope==BookViewScope.EntireEpub&&studio.State.ViewFor(BookSide.Revision,"nav.xhtml").Position?.ElementId=="toc-heading");
    studio.CloseTestSession();
});

Test("Validation scope identifies the committed version and never treats pending drafts as validated", () =>
{
    var studio=new StudioWindow("edit",false);studio.Show();
    Pump(studio.LoadBookAsync(BookSide.Revision,Task.Run(()=>Book.LoadAsync(Path.Combine(root,"samples/revision.epub"))).GetAwaiter().GetResult()));studio.Session.MarkSaved();
    var scope=studio.FindControl<TextBlock>("StudioValidationScope")!;var summary=studio.FindControl<TextBlock>("StudioInspectorValidation")!;
    Check(scope.Text!.Contains("project version "+studio.Session.ChangeVersion)&&scope.Text.Contains("BookProof internal checks · EPUBCheck not run")&&!scope.Classes.Contains("studio-validation-stale"));
    var buffer=studio.Session.Open(BookSide.Revision,"book.xhtml");var valid=buffer.Draft;studio.Session.UpdateDraft(buffer,"<html><broken>");
    Check(scope.Text!.Contains("Drafts not validated")&&scope.Text.Contains("1 invalid")&&summary.Text!.StartsWith("Drafts not validated")&&scope.Classes.Contains("studio-validation-stale"));
    Pump(studio.ExecuteAsync("validation"));Check(scope.Text!.Contains("Drafts not validated")&&buffer.Draft=="<html><broken>");
    if(Environment.GetEnvironmentVariable("BOOKPROOF_CAPTURE_DIR") is {Length:>0} captures)
    {Directory.CreateDirectory(captures);studio.UpdateLayout();studio.CaptureRenderedFrame()?.Save(Path.Combine(captures,"validation-pending-draft.png"),Avalonia.Media.Imaging.PngBitmapEncoderOptions.Default);}
    studio.Session.UpdateDraft(buffer,valid.Replace("</body>","<p id='duplicate'>One</p><p id='duplicate'>Two</p></body>"));
    Check(scope.Text!.Contains("Drafts not validated")&&!scope.Text.Contains("1 invalid"));
    Pump(studio.ExecuteAsync("apply-drafts"));
    Check(!scope.Classes.Contains("studio-validation-stale")&&scope.Text!.Contains("project version "+studio.Session.ChangeVersion)&&!scope.Text.Contains("Drafts not validated"));
    Check(studio.FindControl<ListBox>("StudioProblems")!.Items.OfType<InspectionRow>().Any(r=>r.Name=="Duplicate ID")&&studio.Commands["export"].All(c=>!c.IsEnabled));
    studio.CloseTestSession();
});
Test("Validation problems filter severities and open exact duplicate source ranges while retaining other drafts", () =>
{
    var studio=new StudioWindow("edit",false);studio.Show();var book=NavigationBook();var source=book.GetDocumentSource("second.xhtml").Replace("</body>","<p id='duplicate-problem'>😀 One</p>\r\n<p id='duplicate-problem' data-check='x'>Two</p><p hidden='hidden'>Hidden</p></body>");
    const string cssPath="problem.css";book.Resources[cssPath]=System.Text.Encoding.UTF8.GetBytes("p.unused-problem{display:none}");source=source.Replace("</head>","<link rel='stylesheet' href='problem.css'/></head>");
    var package=Book.ReadXml(book.Resources[book.PackagePath!]);var ns=package.Root!.Name.Namespace;package.Descendants(ns+"manifest").Single().Add(new System.Xml.Linq.XElement(ns+"item",new System.Xml.Linq.XAttribute("id","problem-css"),new System.Xml.Linq.XAttribute("href",cssPath),new System.Xml.Linq.XAttribute("media-type","text/css")));book.Resources[book.PackagePath!]=System.Text.Encoding.UTF8.GetBytes(package.ToString());
    Pump(book.ReplaceDocumentSourceAsync("second.xhtml",source));Pump(studio.LoadBookAsync(BookSide.Revision,book));var baseline=book.Resources.ToDictionary(r=>r.Key,r=>r.Value.ToArray());
    var other=studio.Session.Open(BookSide.Revision,"book.xhtml");studio.Session.UpdateDraft(other,other.Draft+"<!-- unrelated pending draft -->");var draft=other.Draft;
    Pump(studio.ExecuteAsync("validation"));var list=studio.FindControl<ListBox>("StudioProblems")!;var filter=studio.FindControl<ComboBox>("StudioProblemFilter")!;
    Check(studio.FindControl<TextBlock>("StudioProblemCounts")!.Text!.Contains("suggestions"));filter.SelectedIndex=1;Check(list.Items.OfType<InspectionRow>().All(row=>row.Severity=="Error"));
    var duplicate=list.Items.OfType<InspectionRow>().Single(row=>row.Name=="Duplicate ID");list.SelectedItem=duplicate;Check(studio.State.ActivePath=="book.xhtml","Browsing problems must not steal editor focus");
    list.RaiseEvent(new KeyEventArgs {RoutedEvent=InputElement.KeyDownEvent,Key=Key.Enter});Pump(studio.ProblemNavigationTask);
    var editor=studio.CodeEditors["Revision:second.xhtml"];Check(editor.SelectedText=="<p id='duplicate-problem' data-check='x'>"&&editor.CaretOffset==source.IndexOf("<p id='duplicate-problem' data-check",StringComparison.Ordinal)+editor.SelectionLength&&editor.IsKeyboardFocusWithin);
    Check(other.Draft==draft&&other.Modified&&baseline.All(r=>book.Resources[r.Key].SequenceEqual(r.Value))&&list.SelectedItem is InspectionRow {Name:"Duplicate ID"});
    Check(ReferenceEquals(list.SelectedItem,list.Items.OfType<InspectionRow>().Single(row=>row.Name=="Duplicate ID")),"The retained selection must belong to the current validation snapshot");
    filter.SelectedIndex=2;Check(list.ItemCount>0&&list.Items.OfType<InspectionRow>().All(row=>row.Severity=="Warning"));
    var css=list.Items.OfType<InspectionRow>().First(row=>row.Name=="CSS hides content"&&row.Source?.Path==cssPath);list.SelectedItem=css;studio.FindControl<Button>("StudioProblemOpenSource")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Pump(studio.ProblemNavigationTask);
    Check(studio.State.ActivePath==cssPath&&studio.CodeEditors["Revision:"+cssPath].IsReadOnly&&studio.GlobalStatus.Text!.Contains("no exact range")&&other.Draft==draft);
    filter.SelectedIndex=3;Check(list.ItemCount==0&&!studio.FindControl<Button>("StudioProblemOpenSource")!.IsEnabled);
    var suggestion=new InspectionRow("Issues","Manual inspection","Inspect the unusual layout","Whole book","Info","Keep the source unchanged until reviewed.");
    typeof(StudioWindow).GetField("_validationIssues",BindingFlags.Instance|BindingFlags.NonPublic)!.SetValue(studio,new[]{suggestion});filter.SelectedIndex=0;studio.UpdateLayout();
    Check(list.ItemCount==1&&list.GetVisualDescendants().OfType<TextBlock>().Any(text=>text.Text=="Suggestion"));list.SelectedItem=suggestion;Pump(studio.NavigateProblemAsync(suggestion));Check(studio.GlobalStatus.Text!.Contains("book-wide")&&other.Draft==draft);
    Pump(studio.ExecuteAsync("validation"));Check(!list.Items.OfType<InspectionRow>().Contains(suggestion));studio.CloseTestSession();
});
Test("Validation source navigation refuses changed drafts stale profiles and replaced snapshots and opens removed original markers read only", () =>
{
    var original=NavigationBook();var revision=NavigationBook();var originalSource=original.GetDocumentSource("book.xhtml");
    Pump(original.ReplaceDocumentSourceAsync("book.xhtml",originalSource.Replace("</body>","<span id='removed-problem-page' role='doc-pagebreak' aria-label='ProblemPage'></span></body>")));
    var source=revision.GetDocumentSource("second.xhtml").Replace("</body>","<p id='problem-id'>One</p><p id='problem-id'>Two</p></body>");Pump(revision.ReplaceDocumentSourceAsync("second.xhtml",source));
    var studio=new StudioWindow("compare",false);studio.Show();Pump(studio.LoadBookAsync(BookSide.Original,original));Pump(studio.LoadBookAsync(BookSide.Revision,revision));var list=studio.FindControl<ListBox>("StudioProblems")!;
    var duplicate=list.Items.OfType<InspectionRow>().Single(row=>row.Name=="Duplicate ID");var buffer=studio.Session.Open(BookSide.Revision,"second.xhtml");studio.Session.UpdateDraft(buffer,"<html>invalid pending problem draft");var active=studio.State.ActivePath;
    Pump(studio.NavigateProblemAsync(duplicate));Check(studio.State.ActivePath==active&&buffer.Draft=="<html>invalid pending problem draft"&&studio.GlobalStatus.Text!.Contains("pending draft"));
    studio.Session.UpdateDraft(buffer,source);studio.Session.Project.Profile.AllowedElements.Remove("p");studio.Session.Touch();Pump(studio.NavigateProblemAsync(duplicate));Check(studio.GlobalStatus.Text!.Contains("stale"));
    Pump(studio.ExecuteAsync("validation"));Pump(studio.NavigateProblemAsync(duplicate));Check(studio.GlobalStatus.Text!.Contains("stale"));
    var removed=list.Items.OfType<InspectionRow>().Single(row=>row.Name=="Page marker removed"&&row.Value=="ProblemPage");var bytes=original.Resources.ToDictionary(r=>r.Key,r=>r.Value.ToArray());Pump(studio.NavigateProblemAsync(removed));
    var editor=studio.CodeEditors["Original:book.xhtml"];Check(studio.State.ActiveSide==BookSide.Original&&editor.IsReadOnly&&editor.SelectedText.Contains("id='removed-problem-page'")&&bytes.All(r=>original.Resources[r.Key].SequenceEqual(r.Value))&&buffer.Draft==source);
    studio.CloseTestSession();
});
Test("Validation failure clears result counters and a successful retry restores the real result", () =>
{
    var studio=new StudioWindow("edit",false);studio.Show();studio.Session.Project.Profile.AllowedElements=null!;
    Pump(studio.LoadBookAsync(BookSide.Revision,Task.Run(()=>Book.LoadAsync(Path.Combine(root,"samples/revision.epub"))).GetAwaiter().GetResult()));
    var scope=studio.FindControl<TextBlock>("StudioValidationScope")!;var summary=studio.FindControl<TextBlock>("StudioInspectorValidation")!;
    Check(scope.Text!.StartsWith("Validation failed")&&scope.Text.Contains("AllowedElements")&&!scope.Text.Contains("0 errors")&&summary.Text=="Validation failed · results unavailable"&&studio.FindControl<TextBlock>("StudioProblemCounts")!.Text=="Validation failed · results unavailable");
    Check(studio.FindControl<ListBox>("StudioProblems")!.ItemCount==0&&studio.Commands["export"].All(c=>!c.IsEnabled)&&studio.SearchCommandsFor("export").Single(c=>c.Id=="export").DisabledReason!.Contains("Validation failed"));
    studio.Session.Project.Profile=new ValidationProfile();studio.Session.Touch();Pump(studio.ExecuteAsync("validation"));
    Check(scope.Text!.Contains("Committed revision")&&!scope.Text.Contains("failed")&&!scope.Classes.Contains("studio-validation-stale")&&studio.Commands["export"].All(c=>c.IsEnabled));
    studio.CloseTestSession();
});
Test("Validation includes original semantic audit and marks profile changes stale before retry", () =>
{
    var original=Task.Run(()=>Book.LoadAsync(Path.Combine(root,"samples/revision.epub"))).GetAwaiter().GetResult();
    var revision=Task.Run(()=>Book.LoadBytesAsync("changed.epub",original.OriginalBytes)).GetAwaiter().GetResult();
    var document=revision.Documents[0];document.Dom.QuerySelectorAll("[role='doc-pagebreak']").First().Remove();document.Dirty=true;
    var studio=new StudioWindow("compare",false);studio.Show();Pump(studio.LoadBookAsync(BookSide.Original,original));Pump(studio.LoadBookAsync(BookSide.Revision,revision));
    var scope=studio.FindControl<TextBlock>("StudioValidationScope")!;
    Check(scope.Text!.Contains("original semantic audit")&&studio.FindControl<ListBox>("StudioProblems")!.Items.OfType<InspectionRow>().Any(r=>r.Name=="Page marker removed"&&r.Severity=="Error"));
    studio.Session.Project.Profile.AllowedElements.Remove("p");studio.Session.Touch();
    Check(scope.Text!.Contains("Stale results")&&scope.Classes.Contains("studio-validation-stale"));
    Pump(studio.ExecuteAsync("validation"));
    Check(!scope.Text!.Contains("Stale results")&&studio.FindControl<ListBox>("StudioProblems")!.Items.OfType<InspectionRow>().Any(r=>r.Name=="Unapproved element"&&r.Value=="<p>"));
    Check(original.Resources["book.xhtml"].SequenceEqual(Task.Run(()=>Book.LoadAsync(Path.Combine(root,"samples/revision.epub"))).GetAwaiter().GetResult().Resources["book.xhtml"]));
    studio.CloseTestSession();
});

Test("Find scopes distinguish the current original from complete revision drafts and open the actual source", () =>
{
    var studio=new StudioWindow("compare",false);studio.Show();var original=NavigationBook();
    Pump(studio.LoadBookAsync(BookSide.Revision,NavigationBook()));Pump(studio.LoadBookAsync(BookSide.Original,original));
    studio.ActivateBookSource(BookSide.Original,"second.xhtml");Pump(studio.RefreshLiveAsync());
    RunFind(studio,"Shared title",0);var results=studio.FindControl<ListBox>("StudioFindResults")!;
    Check(results.ItemCount==2&&results.Items.OfType<FindPanelResult>().All(r=>r.Target is SourceSearchMatch {Document:{Side:BookSide.Original,ReadOnly:true}}));
    Check(studio.FindControl<TextBlock>("StudioFindStatus")!.Text!.Contains("Current document · Original · second.xhtml"));
    Pump(studio.ExecuteAsync("find-next"));Check(studio.CodeEditors.ContainsKey("Original:second.xhtml"),$"Find navigation: {studio.GlobalStatus.Text}; {studio.State.ActiveSide}/{studio.State.ActivePath}/{studio.State.Editor}; selected={results.SelectedIndex}");var editor=studio.CodeEditors["Original:second.xhtml"];
    Check(editor.IsReadOnly&&editor.Text.Substring(editor.SelectionStart,editor.SelectionLength)=="Shared title");
    var buffer=studio.Session.Open(BookSide.Revision,"second.xhtml");studio.Session.UpdateDraft(buffer,buffer.Draft.Replace("Shared title","Revision draft target"));var draft=buffer.Draft;
    RunFind(studio,"Revision draft target",1);
    Check(results.ItemCount==2&&results.Items.OfType<FindPanelResult>().All(r=>r.Target is SourceSearchMatch {Document:{Side:BookSide.Revision,Path:"second.xhtml"}}));
    Check(studio.State.ActiveSide==BookSide.Original&&studio.FindControl<TextBlock>("StudioFindStatus")!.Text!.StartsWith("Revision EPUB"));
    Pump(studio.ExecuteAsync("find-next"));editor=studio.CodeEditors["Revision:second.xhtml"];
    Check(!editor.IsReadOnly&&editor.Text.Substring(editor.SelectionStart,editor.SelectionLength)=="Revision draft target"&&buffer.Modified&&buffer.Draft==draft&&studio.State.Scope==BookViewScope.CurrentHtml);
    Check(original.Resources["second.xhtml"].SequenceEqual(NavigationBook().Resources["second.xhtml"]));
    studio.UpdateLayout();Check(results.Bounds.Height>=64,"The Find result list is not tall enough to read its rows");
    if(Environment.GetEnvironmentVariable("BOOKPROOF_CAPTURE_DIR") is {Length:>0} captures)
    {Directory.CreateDirectory(captures);studio.UpdateLayout();studio.CaptureRenderedFrame()?.Save(Path.Combine(captures,"find-source-scopes.png"),Avalonia.Media.Imaging.PngBitmapEncoderOptions.Default);}
    studio.CloseTestSession();
});
Test("Find Changes scope uses committed excerpts and the visible review filter", () =>
{
    var studio=(StudioWindow)BookProof.App.App.CreateMainWindow(["--demo"]);studio.Show();Dispatcher.UIThread.RunJobs();Pump(studio.StartupTask);
    RunFind(studio,"error",2);var results=studio.FindControl<ListBox>("StudioFindResults")!;
    Check(results.ItemCount>0&&results.Items.OfType<FindPanelResult>().All(r=>r.Target is TextChange));
    var change=(TextChange)results.Items.OfType<FindPanelResult>().First().Target;studio.FindControl<ListBox>("StudioChanges")!.SelectedItem=null;Pump(studio.ExecuteAsync("find-next"));
    Check(studio.FindControl<ListBox>("StudioChanges")!.SelectedItem is TextChange selected&&selected.Fingerprint==change.Fingerprint);
    studio.Session.MarkReviewed(change,true);studio.FindControl<ComboBox>("StudioReviewFilter")!.SelectedIndex=2;Dispatcher.UIThread.RunJobs();Pump(studio.FindTask);
    Check(studio.FindControl<TextBlock>("StudioFindStatus")!.Text!.Contains("Reviewed filter")&&results.Items.OfType<FindPanelResult>().All(r=>r.Target is TextChange c&&studio.Session.Project.Reviewed.Contains(c.Fingerprint)));
    studio.FindControl<TextBox>("StudioFind")!.Text="";Dispatcher.UIThread.RunJobs();Pump(studio.FindTask);Check(string.IsNullOrEmpty(studio.FindControl<TextBox>("StudioChangeSearch")!.Text));
    Check(!studio.Session.HasDrafts&&studio.Session.Project.After!.GetDocumentSource("book.xhtml").Contains("OCR error"));studio.CloseTestSession();
});
Test("Find keeps only the newest query and searches malformed drafts without applying them", () =>
{
    var studio=new StudioWindow("edit",false);studio.Show();Pump(studio.LoadBookAsync(BookSide.Revision,NavigationBook()));
    Pump(studio.ExecuteAsync("find"));studio.FindControl<ComboBox>("StudioFindScope")!.SelectedIndex=1;
    var query=studio.FindControl<TextBox>("StudioFind")!;query.Text="Paragraph";Dispatcher.UIThread.RunJobs();query.Text="No such needle";Dispatcher.UIThread.RunJobs();Pump(studio.FindTask);
    Check(studio.FindControl<ListBox>("StudioFindResults")!.ItemCount==0&&studio.FindControl<TextBlock>("StudioFindStatus")!.Text!.Contains("0 results"));
    var buffer=studio.Session.Open(BookSide.Revision,"book.xhtml");studio.Session.UpdateDraft(buffer,"<html><broken>needle draft");
    RunFind(studio,"needle draft",0);Check(studio.FindControl<ListBox>("StudioFindResults")!.ItemCount==1);
    Pump(studio.ExecuteAsync("find-next"));Check(studio.CodeEditors.ContainsKey("Revision:book.xhtml"),$"Find draft navigation: {studio.GlobalStatus.Text}; {studio.State.ActivePath}/{studio.State.Editor}");var editor=studio.CodeEditors["Revision:book.xhtml"];
    Check(editor.Text.Substring(editor.SelectionStart,editor.SelectionLength)=="needle draft"&&buffer.Draft=="<html><broken>needle draft"&&buffer.Error!=null&&buffer.Modified);
    studio.CloseTestSession();
});
Test("Find identifies PDF context and reports unreadable revision resources without losing valid results", () =>
{
    var studio=(StudioWindow)BookProof.App.App.CreateMainWindow(["--demo"]);studio.Show();Dispatcher.UIThread.RunJobs();Pump(studio.StartupTask);
    Pump(studio.ExecuteAsync("three-way"));studio.ActivatePdfSource();RunFind(studio,"error",0);
    Check(studio.FindControl<ListBox>("StudioFindResults")!.ItemCount==0&&studio.FindControl<TextBlock>("StudioFindStatus")!.Text!.Contains("PDF is not a text search target"));
    studio.Session.Project.After!.Resources["unreadable.css"]=[0xff,0xff];RunFind(studio,"error",1);
    Check(studio.FindControl<ListBox>("StudioFindResults")!.ItemCount>0&&studio.FindControl<TextBlock>("StudioFindStatus")!.Text!.Contains("1 unreadable resources")&&studio.State.PdfFocused);
    studio.CloseTestSession();
});

Test("Directional Code selections retain semantic and source locations through project reopen", () =>
{
    var studio=new StudioWindow("edit",false);studio.Show();Pump(studio.LoadBookAsync(BookSide.Revision,Task.Run(()=>Book.LoadAsync(Path.Combine(root,"samples/revision.epub"))).GetAwaiter().GetResult()));
    Pump(studio.ExecuteAsync("view-code"));var editor=studio.CodeEditors["Revision:book.xhtml"];editor.TextArea.Focus();
    var start=editor.Text.IndexOf("judgement",StringComparison.Ordinal);var end=start+"judgement".Length;
    editor.TextArea.Selection=AvaloniaEdit.Editing.Selection.Create(editor.TextArea,end,start);editor.CaretOffset=start;Dispatcher.UIThread.RunJobs();
    var view=studio.State.ViewFor(BookSide.Revision,"book.xhtml");
    Check(view.Selection?.Direction==SelectionDirection.Backward&&view.Selection.Anchor.SourceOffset==end&&view.Selection.Active.SourceOffset==start&&view.Position?.BlockIndex!=null);
    var buffer=studio.Session.Open(BookSide.Revision,"book.xhtml");studio.Session.UpdateDraft(buffer,buffer.Draft+"<!-- source update -->");
    Check(editor.Document.GetOffset(editor.TextArea.Selection.StartPosition.Location)==end&&editor.CaretOffset==start,"A shared buffer update reversed the selection anchor");
    var path=Path.Combine(temp,"reverse-selection.bookproof");Pump(studio.SaveProjectToAsync(path));Pump(studio.LoadProjectLiveAsync(path));
    editor=studio.CodeEditors["Revision:book.xhtml"];view=studio.State.ViewFor(BookSide.Revision,"book.xhtml");
    Check(editor.CaretOffset==start&&editor.SelectionStart==start&&editor.SelectionLength==end-start&&view.Selection?.Direction==SelectionDirection.Backward);
    studio.CloseTestSession();
});
Test("Design and read-only original selections record semantic anchors without editing book data", () =>
{
    var studio=new StudioWindow("compare",false);studio.Show();
    Pump(studio.LoadBookAsync(BookSide.Original,Task.Run(()=>Book.LoadAsync(Path.Combine(root,"samples/original.html"))).GetAwaiter().GetResult()));
    Pump(studio.LoadBookAsync(BookSide.Revision,Task.Run(()=>Book.LoadAsync(Path.Combine(root,"samples/revision.epub"))).GetAwaiter().GetResult()));studio.Session.MarkSaved();studio.UpdateLayout();
    var edit=studio.EditorHost.GetVisualDescendants().OfType<TextBox>().First(t=>t.Text?.Contains("OCR error")==true);
    edit.CaretIndex=7;edit.SelectionStart=18;edit.SelectionEnd=7;edit.CaretIndex=7;Dispatcher.UIThread.RunJobs();
    var selection=studio.State.ViewFor(BookSide.Revision,"book.xhtml").Selection;
    Check(selection?.Direction==SelectionDirection.Backward&&selection.Anchor.BlockIndex!=null&&selection.Anchor.TextOffset==18&&selection.Active.TextOffset==7&&selection.Active.SourceOffset==null);
    var display=studio.EditorHost.GetVisualDescendants().OfType<SelectableTextBlock>().First(t=>t.Tag is DocumentLocation {Side:BookSide.Original}&&t.Inlines!.OfType<Run>().Sum(r=>r.Text?.Length??0)>20);
    display.SelectionStart=18;display.SelectionEnd=7;Dispatcher.UIThread.RunJobs();
    var original=studio.State.ViewFor(BookSide.Original,"original.html").Selection;
    Check(original?.Direction==SelectionDirection.Backward&&original.Anchor.Side==BookSide.Original&&original.Active.Path=="original.html"&&!studio.Session.Dirty&&!studio.Session.HasDrafts);
    studio.CloseTestSession();
});

Test("View continuity maps a reverse selection between Code Design and Split without applying its draft", () =>
{
    var studio=new StudioWindow("edit",false);studio.Show();Pump(studio.LoadBookAsync(BookSide.Revision,NavigationBook()));
    studio.ActivateBookSource(BookSide.Revision,"second.xhtml");Pump(studio.ExecuteAsync("view-code"));var editor=studio.CodeEditors["Revision:second.xhtml"];
    var buffer=studio.Session.Open(BookSide.Revision,"second.xhtml");studio.Session.UpdateDraft(buffer,buffer.Draft.Replace("Target <span","Pending target <span"));
    editor=studio.CodeEditors["Revision:second.xhtml"];editor.TextArea.Focus();var start=editor.Text.IndexOf("inline anchor",StringComparison.Ordinal);var end=start+6;
    editor.TextArea.Selection=AvaloniaEdit.Editing.Selection.Create(editor.TextArea,end,start);editor.CaretOffset=start;editor.ScrollToLine(editor.Document.GetLineByOffset(start).LineNumber);Dispatcher.UIThread.RunJobs();
    var semantic=studio.State.ViewFor(BookSide.Revision,"second.xhtml").Selection!;var draft=buffer.Draft;
    Pump(studio.ExecuteAsync("view-design"));studio.UpdateLayout();
    var edit=studio.EditorHost.GetVisualDescendants().OfType<TextBox>().Single(t=>t.IsVisible&&t.Text?.StartsWith("Pending target inline anchor")==true);
    Check(edit.IsKeyboardFocusWithin&&edit.CaretIndex==semantic.Active.TextOffset&&Math.Min(edit.SelectionStart,edit.SelectionEnd)==semantic.Active.TextOffset);
    Pump(studio.ExecuteAsync("view-code"));editor=studio.CodeEditors["Revision:second.xhtml"];
    Check(editor.CaretOffset==start&&editor.SelectionLength==6&&buffer.Modified&&buffer.Draft==draft&&studio.State.ActivePath=="second.xhtml");
    Pump(studio.ExecuteAsync("view-split"));Check(studio.CodeEditors["Revision:second.xhtml"].CaretOffset==start&&buffer.Draft==draft);
    studio.CloseTestSession();
});
Test("View continuity retains the visible second resource through flow and scope changes", () =>
{
    var studio=new StudioWindow("edit",false);studio.Show();Pump(studio.LoadBookAsync(BookSide.Revision,NavigationBook()));Pump(studio.ExecuteAsync("entire-epub"));
    var tree=studio.FindControl<TreeView>("StudioBookTree")!;tree.SelectedItem=TreeNodes(tree).Single(n=>n.Tag is ExplorerHeading {Location:{Path:"second.xhtml",ElementId:"target-heading"}});Dispatcher.UIThread.RunJobs();studio.UpdateLayout();
    Pump(studio.ExecuteAsync("continuous"));studio.UpdateLayout();
    Check(studio.State.ReadingResources[BookSide.Revision]=="second.xhtml"&&studio.State.ViewFor(BookSide.Revision,"second.xhtml").Reading?.Location.BlockIndex!=null);
    Pump(studio.ExecuteAsync("current-html"));studio.UpdateLayout();Check(studio.State.ActivePath=="second.xhtml");
    var target=studio.EditorHost.GetVisualDescendants().OfType<Grid>().Single(c=>c.Tag is DocumentLocation {Path:"second.xhtml",ElementId:"target-heading"});
    var scroll=target.GetVisualAncestors().OfType<ScrollViewer>().First();Check(scroll.Offset.Y>0);
    Pump(studio.ExecuteAsync("entire-epub"));Pump(studio.ExecuteAsync("pages"));studio.UpdateLayout();
    Check(studio.State.ReadingResources[BookSide.Revision]=="second.xhtml"&&!studio.Session.HasDrafts);
    studio.CloseTestSession();
});
Test("View continuity preserves independent book zoom and PDF viewport across modes and project reopen", () =>
{
    var studio=(StudioWindow)BookProof.App.App.CreateMainWindow(["--demo"]);studio.Show();Dispatcher.UIThread.RunJobs();Pump(studio.StartupTask);studio.State.FollowPdf=false;
    var originalBytes=studio.Session.Project.Before!.Resources.ToDictionary(r=>r.Key,r=>r.Value.ToArray());var revisionBytes=studio.Session.Project.After!.Resources.ToDictionary(r=>r.Key,r=>r.Value.ToArray());var pdfBytes=studio.Session.Project.PdfBytes!.ToArray();
    Pump(studio.ExecuteAsync("three-way"));studio.ActivateBookSource(BookSide.Revision,"book.xhtml");studio.ZoomSlider.Value=150;Dispatcher.UIThread.RunJobs();studio.UpdateLayout();
    Check(studio.State.ViewFor(BookSide.Revision,"book.xhtml").Zoom==1.5&&studio.State.ViewFor(BookSide.Original,"original.html").Zoom==1);
    studio.ActivatePdfSource();studio.ZoomSlider.Value=200;Dispatcher.UIThread.RunJobs();studio.UpdateLayout();
    var pdf=studio.EditorHost.GetVisualDescendants().OfType<Control>().Single(c=>Equals(c.Tag,"pdf-reference"));var viewport=pdf.GetVisualDescendants().OfType<ScrollViewer>().Single(s=>s.Content is Image);
    viewport.Offset=new(0,400);Dispatcher.UIThread.RunJobs();var page=studio.Session.Project.PdfPage;var beforeY=viewport.Offset.Y;var beforeStored=studio.State.PdfView.ViewportY;
    Pump(studio.ExecuteAsync("mode-edit"));var hiddenStored=studio.State.PdfView.ViewportY;Pump(studio.ExecuteAsync("mode-compare"));studio.UpdateLayout();
    pdf=studio.EditorHost.GetVisualDescendants().OfType<Control>().Single(c=>Equals(c.Tag,"pdf-reference"));viewport=pdf.GetVisualDescendants().OfType<ScrollViewer>().Single(s=>s.Content is Image);
    Check(studio.State.PdfView.Zoom==2&&Math.Abs(viewport.Offset.Y-400)<3&&studio.Session.Project.PdfPage==page&&studio.State.ViewFor(BookSide.Revision,"book.xhtml").Zoom==1.5,
        $"PDF restore: zoom={studio.State.PdfView.Zoom}, y={viewport.Offset.Y}, savedY={studio.State.PdfView.ViewportY}, before={beforeY}/{beforeStored}, hidden={hiddenStored}, page={studio.Session.Project.PdfPage}/{page}, bookZoom={studio.State.ViewFor(BookSide.Revision,"book.xhtml").Zoom}");
    var path=Path.Combine(temp,"view-continuity.bookproof");Pump(studio.SaveProjectToAsync(path));studio.ActivatePdfSource();studio.ZoomSlider.Value=50;Dispatcher.UIThread.RunJobs();
    Pump(studio.LoadProjectLiveAsync(path));studio.UpdateLayout();
    pdf=studio.EditorHost.GetVisualDescendants().OfType<Control>().Single(c=>Equals(c.Tag,"pdf-reference"));viewport=pdf.GetVisualDescendants().OfType<ScrollViewer>().Single(s=>s.Content is Image);
    Check(studio.State.PdfView.Zoom==2&&studio.State.ViewFor(BookSide.Revision,"book.xhtml").Zoom==1.5&&studio.Session.Project.PdfPage==page);
    Check(Math.Abs(viewport.Offset.Y-400)<3,$"Project reopen lost the saved physical PDF viewport: {viewport.Offset}");
    Check(originalBytes.All(r=>studio.Session.Project.Before!.Resources[r.Key].SequenceEqual(r.Value))&&revisionBytes.All(r=>studio.Session.Project.After!.Resources[r.Key].SequenceEqual(r.Value))&&studio.Session.Project.PdfBytes!.SequenceEqual(pdfBytes));
    if(Environment.GetEnvironmentVariable("BOOKPROOF_CAPTURE_DIR") is {Length:>0} captures)
    {Directory.CreateDirectory(captures);studio.CaptureRenderedFrame()?.Save(Path.Combine(captures,"three-source-view-continuity.png"),Avalonia.Media.Imaging.PngBitmapEncoderOptions.Default);}
    studio.CloseTestSession();
});
Test("View continuity enters Edit on the revision when the original was active", () =>
{
    var studio=new StudioWindow("compare",false);studio.Show();Pump(studio.LoadBookAsync(BookSide.Revision,NavigationBook()));Pump(studio.LoadBookAsync(BookSide.Original,NavigationBook()));
    studio.ActivateBookSource(BookSide.Original,"second.xhtml");Pump(studio.RefreshLiveAsync());Pump(studio.ExecuteAsync("mode-edit"));
    Check(studio.State.ActiveSide==BookSide.Revision&&studio.DocumentStatus.Text!.StartsWith("Revision")&&((Grid)studio.EditorHost.Content!).ColumnDefinitions.Count==1);
    studio.CloseTestSession();
});

Test("Synchronization group choices retain live editors drafts focus and excluded PDF position", () =>
{
    var studio=(StudioWindow)BookProof.App.App.CreateMainWindow(["--demo"]);studio.Show();Dispatcher.UIThread.RunJobs();Pump(studio.StartupTask);
    Pump(studio.ExecuteAsync("three-way"));studio.ActivateBookSource(BookSide.Revision,"book.xhtml");Pump(studio.ExecuteAsync("view-code"));
    var editor=studio.CodeEditors["Revision:book.xhtml"];editor.TextArea.Focus();editor.CaretOffset=100;
    var buffer=studio.Session.Open(BookSide.Revision,"book.xhtml");studio.Session.UpdateDraft(buffer,buffer.Draft.Replace("OCR error","Group draft"));
    var page=studio.Session.Project.PdfPage;
    foreach(var (id,group) in new[]{("sync-books",SyncPanes.Books),("sync-pdf-original",SyncPanes.Pdf|SyncPanes.Original),("sync-pdf-revision",SyncPanes.Pdf|SyncPanes.Revision),("sync-all",SyncPanes.All)})
    {
        Pump(studio.ExecuteAsync(id));Check(studio.State.EffectiveSyncGroup==group);
        Check(ReferenceEquals(editor,studio.CodeEditors["Revision:book.xhtml"])&&editor.IsKeyboardFocusWithin&&buffer.Modified&&buffer.Draft.Contains("Group draft"));
        Check(studio.Commands[id].OfType<MenuItem>().Single().IsChecked&&studio.Session.Project.PdfPage==page);
        Check(studio.SearchCommandsFor("sync group").Any(c=>c.Id==id));
    }
    Pump(studio.ExecuteAsync("sync-pdf-original"));Pump(studio.FollowLivePdfAsync());Check(studio.Session.Project.PdfPage==page,"An excluded revision initiated PDF movement");
    Pump(studio.ExecuteAsync("sync-books"));studio.Session.Project.PdfPage=1;Pump(studio.FollowLivePdfAsync());Check(studio.Session.Project.PdfPage==1,"Excluded PDF moved");
    Pump(studio.ExecuteAsync("two-way"));Check(studio.State.EffectiveSyncGroup==SyncPanes.Books);
    studio.CloseTestSession();
});

Test("Manual synchronization aligns across resources only on demand and preserves leader focus", () =>
{
    var studio=new StudioWindow("compare",false);studio.Show();Pump(studio.LoadBookAsync(BookSide.Original,NavigationBook()));Pump(studio.LoadBookAsync(BookSide.Revision,NavigationBook()));
    Pump(studio.ExecuteAsync("sync-manual"));Pump(studio.ExecuteAsync("sync-books"));
    studio.ActivateBookSource(BookSide.Original,"book.xhtml");Pump(studio.ExecuteAsync("view-code"));
    studio.ActivateBookSource(BookSide.Revision,"second.xhtml");Pump(studio.ExecuteAsync("view-code"));
    var leader=studio.CodeEditors["Revision:second.xhtml"];leader.TextArea.Focus();var offset=leader.Text.IndexOf("Target <span",StringComparison.Ordinal)+2;leader.CaretOffset=offset;
    Dispatcher.UIThread.RunJobs();Check(studio.State.ActiveResources[BookSide.Original]=="book.xhtml");
    Pump(studio.ExecuteAsync("sync-now"));
    Check(studio.State.ActiveResources[BookSide.Original]=="second.xhtml",studio.GlobalStatus.Text!);
    Check(ReferenceEquals(leader,studio.CodeEditors["Revision:second.xhtml"])&&leader.IsKeyboardFocusWithin&&leader.CaretOffset==offset,"Leader was replaced or lost focus");
    Check(studio.State.ViewFor(BookSide.Original,"second.xhtml").Position is {ElementId:"target-paragraph",TextOffset:2});
    var original=studio.State.ViewFor(BookSide.Original,"second.xhtml").Position;
    leader.CaretOffset=leader.Text.IndexOf("Paragraph 10",StringComparison.Ordinal);Pump(studio.SynchronizationTask);
    Check(studio.State.ViewFor(BookSide.Original,"second.xhtml").Position==original,"Manual caret movement repositioned the peer");
    var path=Path.Combine(temp,"manual-sync.bookproof");Pump(studio.SaveProjectToAsync(path));
    var restored=new StudioWindow("compare",false);restored.Show();Pump(restored.LoadProjectLiveAsync(path));Check(restored.State.EffectiveSyncMode==SynchronizationMode.Manual&&restored.State.EffectiveSyncGroup==SyncPanes.Books);
    restored.CloseTestSession();studio.CloseTestSession();
});
Test("Locked synchronization follows semantic caret and scrolling without replacing either current editor", () =>
{
    var studio=new StudioWindow("compare",false);studio.Show();Pump(studio.LoadBookAsync(BookSide.Original,NavigationBook()));Pump(studio.LoadBookAsync(BookSide.Revision,NavigationBook()));
    studio.ActivateBookSource(BookSide.Original,"second.xhtml");Pump(studio.ExecuteAsync("view-code"));studio.ActivateBookSource(BookSide.Revision,"second.xhtml");Pump(studio.ExecuteAsync("view-code"));
    Pump(studio.ExecuteAsync("sync-books"));Pump(studio.ExecuteAsync("sync-locked"));
    var leader=studio.CodeEditors["Revision:second.xhtml"];var peer=studio.CodeEditors["Original:second.xhtml"];leader.TextArea.Focus();
    var offset=leader.Text.IndexOf("Paragraph 20",StringComparison.Ordinal)+5;leader.CaretOffset=offset;Pump(studio.SynchronizationTask);
    Check(studio.State.ViewFor(BookSide.Original,"second.xhtml").Position?.TextOffset==5,studio.GlobalStatus.Text!);
    Check(leader.IsKeyboardFocusWithin&&peer.CaretOffset==offset&&ReferenceEquals(peer,studio.CodeEditors["Original:second.xhtml"]));
    ScrollSource(leader,leader.TextArea.TextView.DefaultLineHeight*25);studio.UpdateLayout();Dispatcher.UIThread.RunJobs();Pump(studio.SynchronizationTask);
    Check(leader.VerticalOffset>0&&peer.VerticalOffset>0&&Math.Abs(peer.VerticalOffset-leader.VerticalOffset)<2,"Locked source scrolling failed");
    Pump(studio.ExecuteAsync("sync-manual"));var y=peer.VerticalOffset;ScrollSource(leader,0);Dispatcher.UIThread.RunJobs();Pump(studio.SynchronizationTask);Check(Math.Abs(peer.VerticalOffset-y)<2);
    studio.CloseTestSession();
});
Test("Manual synchronization supports every PDF pair and leaves the excluded book editor untouched", () =>
{
    var studio=(StudioWindow)BookProof.App.App.CreateMainWindow(["--demo"]);studio.Show();Dispatcher.UIThread.RunJobs();Pump(studio.StartupTask);
    Pump(studio.ExecuteAsync("three-way"));Pump(studio.ExecuteAsync("sync-manual"));
    foreach(var (group,leaderSide,excludedSide) in new[]{("sync-pdf-revision",BookSide.Revision,BookSide.Original),("sync-pdf-original",BookSide.Original,BookSide.Revision)})
    {
        studio.ActivateBookSource(excludedSide,excludedSide==BookSide.Original?"original.html":"book.xhtml");Pump(studio.ExecuteAsync("view-code"));
        studio.ActivateBookSource(leaderSide,leaderSide==BookSide.Original?"original.html":"book.xhtml");Pump(studio.ExecuteAsync("view-code"));
        Pump(studio.ExecuteAsync(group));
        var excluded=studio.CodeEditors[excludedSide+":"+(excludedSide==BookSide.Original?"original.html":"book.xhtml")];var before=studio.State.ViewFor(excludedSide,((DocumentLocation)excluded.Tag!).Path).Position;
        var leader=studio.CodeEditors[leaderSide+":"+(leaderSide==BookSide.Original?"original.html":"book.xhtml")];leader.TextArea.Focus();leader.CaretOffset=leader.Text.IndexOf("The original contains",StringComparison.Ordinal)+4;
        studio.Session.Project.PdfPage=1;Pump(studio.ExecuteAsync("sync-now"));Check(studio.Session.Project.PdfPage==2,studio.GlobalStatus.Text!);
        Check(ReferenceEquals(excluded,studio.CodeEditors[excludedSide+":"+((DocumentLocation)excluded.Tag!).Path])&&studio.State.ViewFor(excludedSide,((DocumentLocation)excluded.Tag!).Path).Position==before&&leader.IsKeyboardFocusWithin);
        studio.ActivatePdfSource();studio.Session.Project.PdfPage=1;Pump(studio.ExecuteAsync("sync-now"));
        Check(studio.State.ViewFor(leaderSide,((DocumentLocation)leader.Tag!).Path).Position?.BlockIndex!=null,studio.GlobalStatus.Text!);
        Check(studio.State.ViewFor(excludedSide,((DocumentLocation)excluded.Tag!).Path).Position==before&&studio.State.PdfFocused);
    }
    Pump(studio.ExecuteAsync("sync-all"));studio.ActivatePdfSource();studio.Session.Project.PdfPage=2;Pump(studio.ExecuteAsync("sync-now"));
    Check(studio.State.ViewFor(BookSide.Original,"original.html").Position?.BlockIndex!=null&&studio.State.ViewFor(BookSide.Revision,"book.xhtml").Position?.BlockIndex!=null);
    studio.CloseTestSession();
});
Test("Synchronization retains invalid drafts and reports unavailable or ambiguous page anchors", () =>
{
    var studio=(StudioWindow)BookProof.App.App.CreateMainWindow(["--demo"]);studio.Show();Dispatcher.UIThread.RunJobs();Pump(studio.StartupTask);Pump(studio.ExecuteAsync("three-way"));Pump(studio.ExecuteAsync("sync-manual"));
    studio.ActivateBookSource(BookSide.Revision,"book.xhtml");Pump(studio.ExecuteAsync("view-code"));
    var buffer=studio.Session.Open(BookSide.Revision,"book.xhtml");studio.Session.UpdateDraft(buffer,"<html");
    var editor=studio.CodeEditors["Revision:book.xhtml"];editor.TextArea.Focus();editor.CaretOffset=3;var page=studio.Session.Project.PdfPage;
    Pump(studio.ExecuteAsync("sync-now"));Check(buffer.Draft=="<html"&&buffer.Error!=null&&studio.Session.Project.PdfPage==page&&studio.GlobalStatus.Text!.Contains("invalid"));
    studio.ActivatePdfSource();Pump(studio.ExecuteAsync("sync-now"));Check(buffer.Draft=="<html"&&studio.GlobalStatus.Text!.Contains("invalid Code draft retained"));
    Pump(studio.ExecuteAsync("sync-books"));Pump(studio.ExecuteAsync("sync-now"));Check(studio.GlobalStatus.Text!.Contains("outside"));
    studio.CloseTestSession();
});

Test("Locked synchronization preserves semantic Design anchors through different zoom wrapping and both flows", () =>
{
    var studio=new StudioWindow("compare",false);studio.Show();Pump(studio.LoadBookAsync(BookSide.Original,NavigationBook()));Pump(studio.LoadBookAsync(BookSide.Revision,NavigationBook()));
    Pump(studio.ExecuteAsync("sync-books"));Pump(studio.ExecuteAsync("entire-epub"));
    foreach(var document in studio.Session.Project.Before!.Documents)studio.State.ViewFor(BookSide.Original,document.Path).Zoom=1.5;
    Pump(studio.RefreshLiveAsync());
    foreach(var flow in new[]{"pages","continuous"})
    {
        Pump(studio.ExecuteAsync(flow));studio.ActivateBookSource(BookSide.Revision,"second.xhtml");studio.UpdateLayout();
        var leader=studio.EditorHost.GetVisualDescendants().OfType<Grid>().Single(c=>c.Tag is DocumentLocation {Side:BookSide.Revision,Path:"second.xhtml"}&&c.Children.OfType<SelectableTextBlock>().Any(t=>t.Text?.StartsWith("Paragraph 20:")==true||t.Inlines?.OfType<Run>().Any(r=>r.Text?.StartsWith("Paragraph 20:")==true)==true));
        var scroll=leader.GetVisualAncestors().OfType<ScrollViewer>().First();
        scroll.Offset=new(0,leader.TranslatePoint(default,(Control)scroll.Content!)!.Value.Y+leader.Bounds.Height*.3);studio.UpdateLayout();Dispatcher.UIThread.RunJobs();Pump(studio.SynchronizationTask);
        var reading=studio.State.ViewFor(BookSide.Revision,"second.xhtml").Reading!;var peer=studio.State.ViewFor(BookSide.Original,"second.xhtml").Reading;
        Check(peer!=null&&peer.Location.BlockIndex==reading.Location.BlockIndex&&Math.Abs(peer.Fraction-reading.Fraction)<.01,studio.GlobalStatus.Text!);
        Check(studio.State.ActiveSide==BookSide.Revision&&studio.State.ReadingResources[BookSide.Original]=="second.xhtml");
    }
    studio.CloseTestSession();
});
Test("Locked PDF page navigation leads only selected sources and manual shortcut aligns on demand", () =>
{
    var studio=(StudioWindow)BookProof.App.App.CreateMainWindow(["--demo"]);studio.Show();Dispatcher.UIThread.RunJobs();Pump(studio.StartupTask);Pump(studio.ExecuteAsync("three-way"));
    Pump(studio.ExecuteAsync("sync-pdf-revision"));Pump(studio.ExecuteAsync("sync-locked"));
    var original=studio.EditorHost.GetVisualDescendants().OfType<SelectableTextBlock>().First(t=>t.Tag is DocumentLocation {Side:BookSide.Original});
    var before=studio.State.ViewFor(BookSide.Original,"original.html").Position;var pdfBytes=studio.Session.Project.PdfBytes!.ToArray();
    Pump(studio.ExecuteAsync("pdf-previous"));Pump(studio.SynchronizationTask);
    Check(studio.Session.Project.PdfPage==1&&studio.State.ViewFor(BookSide.Revision,"book.xhtml").Position is {BlockIndex:1},$"{studio.GlobalStatus.Text}; PDF={studio.Session.Project.PdfPage}; position={studio.State.ViewFor(BookSide.Revision,"book.xhtml").Position}");
    Check(studio.State.ViewFor(BookSide.Original,"original.html").Position==before&&original.GetVisualAncestors().Any());
    Pump(studio.ExecuteAsync("sync-manual"));Pump(studio.ExecuteAsync("pdf-next"));Pump(studio.SynchronizationTask);
    Check(studio.State.ViewFor(BookSide.Revision,"book.xhtml").Position?.BlockIndex==1,"Manual PDF navigation moved a peer");
    studio.KeyPress(Key.J,RawInputModifiers.Control|RawInputModifiers.Shift,PhysicalKey.J,"J");studio.KeyRelease(Key.J,RawInputModifiers.Control|RawInputModifiers.Shift,PhysicalKey.J,"J");Dispatcher.UIThread.RunJobs();Pump(studio.SynchronizationTask);
    Check(studio.State.ViewFor(BookSide.Revision,"book.xhtml").Position?.BlockIndex==2&&studio.State.PdfFocused,studio.GlobalStatus.Text!);
    Check(studio.Commands["sync-manual"].OfType<MenuItem>().Single().IsChecked&&studio.Commands["sync-pdf-revision"].OfType<MenuItem>().Single().IsChecked);
    Check(pdfBytes.SequenceEqual(studio.Session.Project.PdfBytes)&&!studio.Session.HasDrafts);
    if(Environment.GetEnvironmentVariable("BOOKPROOF_CAPTURE_DIR") is {Length:>0} captures)
    {
        Directory.CreateDirectory(captures);Pump(studio.ExecuteAsync("sync"));var button=studio.Commands["sync"].OfType<Button>().Single(b=>b.ContextMenu!=null);Dispatcher.UIThread.RunJobs();
        studio.CaptureRenderedFrame()?.Save(Path.Combine(captures,"synchronization-options.png"),Avalonia.Media.Imaging.PngBitmapEncoderOptions.Default);button.ContextMenu!.Close();
    }
    studio.CloseTestSession();
});

Test("Selected change locates exact Code ranges in both sources Correction and Inspector without stealing focus", () =>
{
    var studio=(StudioWindow)BookProof.App.App.CreateMainWindow(["--demo"]);studio.Show();Dispatcher.UIThread.RunJobs();Pump(studio.StartupTask);Pump(studio.ExecuteAsync("three-way"));
    studio.ActivateBookSource(BookSide.Original,"original.html");Pump(studio.ExecuteAsync("view-code"));studio.ActivateBookSource(BookSide.Revision,"book.xhtml");Pump(studio.ExecuteAsync("view-code"));
    var leader=studio.CodeEditors["Revision:book.xhtml"];leader.TextArea.Focus();
    var list=studio.FindControl<ListBox>("StudioChanges")!;list.SelectedIndex=list.ItemCount-1;list.SelectedIndex=0;Dispatcher.UIThread.RunJobs();Pump(studio.SelectedChangeTask);
    var change=(TextChange)list.SelectedItem!;var original=studio.CodeEditors["Original:original.html"];
    Check(original.SelectedText==change.BeforeText&&leader.SelectedText==change.AfterText,studio.GlobalStatus.Text!);
    Check(leader.IsKeyboardFocusWithin&&ReferenceEquals(leader,studio.CodeEditors["Revision:book.xhtml"])&&studio.State.ActiveSide==BookSide.Revision);
    Check(studio.FindControl<TextBox>("StudioAfterChange")!.Text==change.AfterText&&studio.FindControl<TextBlock>("StudioSelectedChangeDetails")!.Text!.Contains("Change "+change.Number));
    Check(studio.FindControl<TextBlock>("StudioSelectedChangeDetails")!.Text!.Contains("original.html")&&studio.Session.Project.PdfPage==2&&!studio.Session.HasDrafts);
    var before=studio.State.ViewFor(BookSide.Original,"original.html").Position;var page=studio.Session.Project.PdfPage;
    Pump(studio.ExecuteAsync("sync-manual"));Pump(studio.ExecuteAsync("next"));Pump(studio.SelectedChangeTask);
    Check(studio.State.ViewFor(BookSide.Original,"original.html").Position==before&&studio.Session.Project.PdfPage==page&&leader.IsKeyboardFocusWithin);
    studio.CloseTestSession();
});
Test("Selected change navigates cross-file Design anchors in both flows and both book scopes", () =>
{
    var studio=new StudioWindow("compare",false);studio.Show();Pump(studio.LoadBookAsync(BookSide.Original,NavigationBook()));
    var revised=Task.Run(async()=>{var book=NavigationBook();await book.ReplaceDocumentSourceAsync("second.xhtml",book.GetDocumentSource("second.xhtml").Replace("Paragraph 20:","Paragraph twenty:"));return book;}).GetAwaiter().GetResult();
    Pump(studio.LoadBookAsync(BookSide.Revision,revised));Pump(studio.ExecuteAsync("sync-books"));
    foreach(var flow in new[]{"pages","continuous"})foreach(var scope in new[]{"current-html","entire-epub"})
    {
        Pump(studio.ExecuteAsync(flow));Pump(studio.ExecuteAsync(scope));var list=studio.FindControl<ListBox>("StudioChanges")!;
        list.SelectedIndex=-1;list.SelectedIndex=0;Dispatcher.UIThread.RunJobs();Pump(studio.SelectedChangeTask);studio.UpdateLayout();
        Check(studio.State.ActiveResources[BookSide.Original]=="second.xhtml"&&studio.State.ActiveResources[BookSide.Revision]=="second.xhtml",studio.GlobalStatus.Text!);
        var flows=studio.EditorHost.GetVisualDescendants().OfType<DocumentFlowPanel>().ToArray();Check(flows.Length==2&&flows.All(f=>f.SelectedChangeBlock?.Tag is DocumentLocation {Path:"second.xhtml"}),studio.GlobalStatus.Text!);
        Check(flows.All(f=>f.GetVisualAncestors().OfType<ScrollViewer>().First().Offset.Y>0));
    }
    if(Environment.GetEnvironmentVariable("BOOKPROOF_CAPTURE_DIR") is {Length:>0} captures)
    {Directory.CreateDirectory(captures);studio.CaptureRenderedFrame()?.Save(Path.Combine(captures,"selected-change-navigation.png"),Avalonia.Media.Imaging.PngBitmapEncoderOptions.Default);}
    studio.CloseTestSession();
});
Test("Selected change retains pending revision drafts and locates committed footnotes independently", () =>
{
    var studio=(StudioWindow)BookProof.App.App.CreateMainWindow(["--demo"]);studio.Show();Dispatcher.UIThread.RunJobs();Pump(studio.StartupTask);
    studio.ActivateBookSource(BookSide.Revision,"book.xhtml");Pump(studio.ExecuteAsync("view-code"));
    var buffer=studio.Session.Open(BookSide.Revision,"book.xhtml");studio.Session.UpdateDraft(buffer,buffer.Draft.Replace("OCR error","Pending editor text"));var draft=buffer.Draft;
    var editor=studio.CodeEditors["Revision:book.xhtml"];editor.TextArea.Focus();editor.Select(10,4);var caret=editor.CaretOffset;
    Pump(studio.ExecuteAsync("next"));Pump(studio.SelectedChangeTask);
    Check(buffer.Draft==draft&&buffer.Modified&&editor.CaretOffset==caret&&editor.SelectionLength==4&&editor.IsKeyboardFocusWithin);
    Check(studio.GlobalStatus.Text!.Contains("drafts retained")&&studio.FindControl<TextBlock>("StudioSelectedChangeDetails")!.Text!.Contains("revision drafts not located"));
    buffer.Discard();Pump(studio.ExecuteAsync("compare-notes"));studio.CodeEditors["Revision:book.xhtml"].TextArea.Focus();var list=studio.FindControl<ListBox>("StudioChanges")!;Check(list.ItemCount==1);list.SelectedIndex=-1;list.SelectedIndex=0;Dispatcher.UIThread.RunJobs();Pump(studio.SelectedChangeTask);
    Check(studio.CodeEditors["Revision:book.xhtml"].SelectedText=="may"&&studio.CodeEditors["Revision:book.xhtml"].IsKeyboardFocusWithin,studio.GlobalStatus.Text!);
    Check(studio.State.ViewFor(BookSide.Revision,"book.xhtml").Position?.BlockIndex==5);
    studio.CloseTestSession();
});

Test("Selected change retains Code presentation typing focus and active tab across a file boundary", () =>
{
    var studio=new StudioWindow("compare",false);studio.Show();Pump(studio.LoadBookAsync(BookSide.Original,NavigationBook()));
    var revised=Task.Run(async()=>{var book=NavigationBook();await book.ReplaceDocumentSourceAsync("second.xhtml",book.GetDocumentSource("second.xhtml").Replace("Paragraph 20:","Paragraph twenty:"));return book;}).GetAwaiter().GetResult();
    Pump(studio.LoadBookAsync(BookSide.Revision,revised));studio.ActivateBookSource(BookSide.Original,"book.xhtml");Pump(studio.ExecuteAsync("view-code"));studio.ActivateBookSource(BookSide.Revision,"book.xhtml");Pump(studio.ExecuteAsync("view-code"));
    studio.CodeEditors["Revision:book.xhtml"].TextArea.Focus();var list=studio.FindControl<ListBox>("StudioChanges")!;list.SelectedIndex=-1;list.SelectedIndex=0;Dispatcher.UIThread.RunJobs();Pump(studio.SelectedChangeTask);
    Check(studio.CodeEditors.TryGetValue("Original:second.xhtml",out var original)&&original.IsReadOnly,studio.GlobalStatus.Text!);
    Check(studio.CodeEditors.TryGetValue("Revision:second.xhtml",out var revision)&&revision.IsKeyboardFocusWithin&&revision.SelectedText=="twenty",studio.GlobalStatus.Text!);
    Check(studio.DocumentTabs.SelectedItem is TabItem {Tag:DocumentLocation {Side:BookSide.Revision,Path:"second.xhtml"}});
    Check(studio.StyleSelection is {Side:BookSide.Revision,Path:"second.xhtml"}&&studio.FindControl<TextBlock>("StudioParagraphTag")!.Text=="p");
    studio.CloseTestSession();
});

Test("Selected change locates external notes in both scopes without changing the visible scope", () =>
{
    Book ExternalNote(string text)=>Task.Run(async()=>
    {
        var book=NavigationBook();await book.ReplaceDocumentSourceAsync("nav.xhtml","<html xmlns='http://www.w3.org/1999/xhtml' xmlns:epub='http://www.idpf.org/2007/ops'><head><title>Notes</title></head><body><aside id='outside' epub:type='footnote'><p>"+text+" note.</p></aside></body></html>");
        return book;
    }).GetAwaiter().GetResult();
    var studio=new StudioWindow("compare",false);studio.Show();Pump(studio.LoadBookAsync(BookSide.Original,ExternalNote("Original")));Pump(studio.LoadBookAsync(BookSide.Revision,ExternalNote("Revised")));
    Pump(studio.ExecuteAsync("compare-notes"));
    var bytes=studio.Session.Project.Before!.Resources.ToDictionary(r=>r.Key,r=>r.Value.ToArray());
    foreach(var editor in Enum.GetValues<EditorView>())foreach(var flow in new[]{"pages","continuous"})foreach(var scope in new[]{"entire-epub","current-html"})
    {
        foreach(var side in Enum.GetValues<BookSide>())
        {foreach(var document in studio.Session.BookFor(side)!.AllDocuments)studio.State.ViewFor(side,document.Path).Editor=editor;studio.ActivateBookSource(side,"book.xhtml");}
        Pump(studio.RefreshLiveAsync());Pump(studio.ExecuteAsync(scope));if(editor!=EditorView.Code)Pump(studio.ExecuteAsync(flow));
        var list=studio.FindControl<ListBox>("StudioChanges")!;Check(list.ItemCount==1);list.SelectedIndex=-1;list.SelectedIndex=0;Dispatcher.UIThread.RunJobs();Pump(studio.SelectedChangeTask);
        Check(studio.State.Scope==(scope=="entire-epub"?BookViewScope.EntireEpub:BookViewScope.CurrentHtml)&&studio.State.ActiveResources[BookSide.Original]=="nav.xhtml"&&studio.State.ActiveResources[BookSide.Revision]=="nav.xhtml",$"{editor}/{flow}/{scope}: {studio.GlobalStatus.Text}; original={studio.State.ActiveResources[BookSide.Original]}, revision={studio.State.ActiveResources[BookSide.Revision]}");
        Check(studio.State.ViewFor(BookSide.Revision,"nav.xhtml").Selection?.Active.BlockIndex==0);
        if(editor!=EditorView.Code&&scope=="entire-epub")Check(studio.EditorHost.GetVisualDescendants().OfType<TextBlock>().Any(t=>t.Text=="nav.xhtml · Auxiliary HTML · outside the spine"));
    }
    var before=studio.State.ViewFor(BookSide.Revision,"nav.xhtml").Position;var invalid=studio.Session.Open(BookSide.Revision,"book.xhtml");studio.Session.UpdateDraft(invalid,"<html");
    var changes=studio.FindControl<ListBox>("StudioChanges")!;changes.SelectedIndex=-1;changes.SelectedIndex=0;Dispatcher.UIThread.RunJobs();Pump(studio.SelectedChangeTask);
    Check(invalid.Draft=="<html"&&studio.State.ViewFor(BookSide.Revision,"nav.xhtml").Position==before&&studio.GlobalStatus.Text!.Contains("Revision drafts retained"));
    Check(bytes.All(r=>studio.Session.Project.Before.Resources[r.Key].SequenceEqual(r.Value)));
    studio.CloseTestSession();
});

Test("Previous Next change shortcuts cross files and scopes respect filters and never edit Code", () =>
{
    var studio=new StudioWindow("compare",false);studio.Show();Pump(studio.LoadBookAsync(BookSide.Original,NavigationBook()));
    var revised=Task.Run(async()=>
    {
        var book=NavigationBook();await book.ReplaceDocumentSourceAsync("book.xhtml",book.GetDocumentSource("book.xhtml").Replace("OCR error","OCR mistake"));
        await book.ReplaceDocumentSourceAsync("second.xhtml",book.GetDocumentSource("second.xhtml").Replace("Paragraph 20:","Paragraph twenty:"));return book;
    }).GetAwaiter().GetResult();
    Pump(studio.LoadBookAsync(BookSide.Revision,revised));studio.ActivateBookSource(BookSide.Revision,"book.xhtml");Pump(studio.ExecuteAsync("view-code"));
    var list=studio.FindControl<ListBox>("StudioChanges")!;Check(list.ItemCount==2);
    foreach(var scope in new[]{"current-html","entire-epub"})
    {
        Pump(studio.ExecuteAsync(scope));list.SelectedIndex=-1;Pump(studio.ExecuteAsync("next"));
        Check(studio.State.ActivePath=="book.xhtml"&&((TextChange)list.SelectedItem!).AfterText=="mistake");
        studio.CodeEditors["Revision:book.xhtml"].TextArea.Focus();
        var input=studio.Session.Project.After!.Documents.ToDictionary(d=>d.Path,d=>d.Serialize());
        studio.KeyPress(Key.Down,RawInputModifiers.Alt,PhysicalKey.ArrowDown,null);studio.KeyRelease(Key.Down,RawInputModifiers.Alt,PhysicalKey.ArrowDown,null);Dispatcher.UIThread.RunJobs();Pump(studio.ChangeShortcutTask);
        Check(studio.State.ActivePath=="second.xhtml"&&((TextChange)list.SelectedItem!).AfterText=="twenty",$"{scope}: {studio.GlobalStatus.Text}; path={studio.State.ActivePath}; selected={list.SelectedIndex}; drafts={studio.Session.HasDrafts}");
        Check(studio.CodeEditors["Revision:second.xhtml"].IsKeyboardFocusWithin&&!studio.Session.HasDrafts&&input.All(p=>studio.Session.Project.After.GetDocumentSource(p.Key)==p.Value),"Alt+Down edited source or lost input focus");
        Pump(studio.ExecuteAsync("next"));Check(studio.GlobalStatus.Text=="Last visible change",$"{scope}: {studio.GlobalStatus.Text}");
        studio.KeyPress(Key.Up,RawInputModifiers.Alt,PhysicalKey.ArrowUp,null);studio.KeyRelease(Key.Up,RawInputModifiers.Alt,PhysicalKey.ArrowUp,null);Dispatcher.UIThread.RunJobs();Pump(studio.ChangeShortcutTask);
        Check(studio.State.ActivePath=="book.xhtml"&&((TextChange)list.SelectedItem!).AfterText=="mistake");
        Pump(studio.ExecuteAsync("previous"));Check(studio.GlobalStatus.Text=="First visible change",$"{scope}: {studio.GlobalStatus.Text}");
    }
    Pump(studio.ExecuteAsync("reviewed"));studio.FindControl<ComboBox>("StudioReviewFilter")!.SelectedIndex=1;Dispatcher.UIThread.RunJobs();Check(list.ItemCount==1);
    list.SelectedIndex=-1;Pump(studio.ExecuteAsync("next"));Check(((TextChange)list.SelectedItem!).AfterText=="twenty");
    studio.FindControl<TextBox>("StudioChangeSearch")!.Text="missing query";Dispatcher.UIThread.RunJobs();Check(list.ItemCount==0&&studio.Commands["next"].All(c=>!c.IsEnabled));
    Check(studio.SearchCommandsFor("Next change").Single().DisabledReason!=null);Pump(studio.ExecuteAsync("next"));Check(studio.GlobalStatus.Text!.Contains("No changes match"));
    studio.CloseTestSession();
});

Test("Linked element selection maps reverse Code and Design ranges without moving typing focus", () =>
{
    var studio=new StudioWindow("edit",false);studio.Show();Pump(studio.LoadBookAsync(BookSide.Revision,NavigationBook()));studio.ActivateBookSource(BookSide.Revision,"second.xhtml");Pump(studio.ExecuteAsync("view-split"));
    var code=studio.CodeEditors["Revision:second.xhtml"];code.TextArea.Focus();var start=code.Text.IndexOf("inline anchor</span>",StringComparison.Ordinal);var end=start+13;
    code.TextArea.Selection=AvaloniaEdit.Editing.Selection.Create(code.TextArea,end,start);code.CaretOffset=start;Dispatcher.UIThread.RunJobs();studio.UpdateLayout();
    var cell=studio.EditorHost.GetVisualDescendants().OfType<Grid>().Single(c=>c.Tag is DocumentLocation {Side:BookSide.Revision,ElementId:"target-paragraph"});var flow=cell.GetVisualAncestors().OfType<DocumentFlowPanel>().First();
    var display=cell.Children.OfType<SelectableTextBlock>().Single();Check(flow.SelectedElementBlock==cell&&code.IsKeyboardFocusWithin);
    Check(display.SelectionStart==20&&display.SelectionEnd==7&&studio.State.ViewFor(BookSide.Revision,"second.xhtml").Selection?.Direction==SelectionDirection.Backward);
    Check(studio.FindControl<TextBlock>("StudioParagraphStructure")!.Text!.Contains("span")&&studio.FindControl<TextBlock>("StudioParagraphStructure")!.Text!.Contains("inline-anchor"));
    code.Select(start+3,0);code.CaretOffset=start+3;Dispatcher.UIThread.RunJobs();
    Check(display.SelectionStart==7&&display.SelectionEnd==20&&studio.State.ViewFor(BookSide.Revision,"second.xhtml").Selection?.Direction==SelectionDirection.None);
    var edit=cell.Children.OfType<TextBox>().Single();display.IsVisible=false;edit.IsVisible=true;edit.Focus();edit.SelectionStart=6;edit.SelectionEnd=0;edit.CaretIndex=0;Dispatcher.UIThread.RunJobs();
    Check(edit.IsKeyboardFocusWithin&&code.SelectedText=="Target"&&code.CaretOffset==code.Text.IndexOf("Target <span",StringComparison.Ordinal));
    var outer=code.GetVisualAncestors().OfType<ScrollViewer>().First(s=>s.Content is StackPanel);Check(outer.Offset.Y>0,"Design selection did not navigate the whole-book source viewport");
    var view=code.TextArea.TextView;var caret=view.TranslatePoint(view.GetVisualPosition(code.TextArea.Caret.Position,AvaloniaEdit.Rendering.VisualYPosition.LineMiddle)-view.ScrollOffset,outer)!.Value;
    Check(caret.X>=0&&caret.X<=outer.Bounds.Width&&caret.Y>=0&&caret.Y<=outer.Bounds.Height,"The mapped source caret is clipped outside its viewport");
    if(Environment.GetEnvironmentVariable("BOOKPROOF_CAPTURE_DIR") is {Length:>0} captures)
    {Directory.CreateDirectory(captures);studio.CaptureRenderedFrame()?.Save(Path.Combine(captures,"linked-element-selection.png"),Avalonia.Media.Imaging.PngBitmapEncoderOptions.Default);}

    Check(studio.State.ViewFor(BookSide.Revision,"second.xhtml").Selection?.Direction==SelectionDirection.Backward&&studio.FindControl<TextBlock>("StudioParagraphTag")!.Text=="p");
    Check(!studio.Session.HasDrafts&&studio.State.ViewFor(BookSide.Revision,"second.xhtml").ActiveSubview==EditorView.Design);
    Pump(studio.ExecuteAsync("view-design"));var designOnly=studio.EditorHost.GetVisualDescendants().OfType<TextBox>().Single(t=>t.IsVisible&&t.Text=="Target inline anchor.");designOnly.SelectionStart=designOnly.SelectionEnd=designOnly.CaretIndex=10;Dispatcher.UIThread.RunJobs();
    Check(studio.CodeEditors.Count==0&&studio.FindControl<TextBlock>("StudioParagraphStructure")!.Text!.Contains("inline-anchor"));
    studio.CloseTestSession();
});
Test("Linked element selection refreshes valid previews and never maps an invalid draft to source", () =>
{
    var studio=new StudioWindow("edit",false);studio.Show();Pump(studio.LoadBookAsync(BookSide.Revision,NavigationBook()));studio.ActivateBookSource(BookSide.Revision,"second.xhtml");Pump(studio.ExecuteAsync("view-split"));
    var code=studio.CodeEditors["Revision:second.xhtml"];var buffer=studio.Session.Open(BookSide.Revision,"second.xhtml");code.TextArea.Focus();code.Text=code.Text.Replace("Target <span","Draft target <span");code.CaretOffset=code.Text.IndexOf("Draft target",StringComparison.Ordinal)+2;Pump(Task.Delay(350));
    var target=studio.EditorHost.GetVisualDescendants().OfType<Grid>().Single(c=>c.Tag is DocumentLocation {Side:BookSide.Revision,ElementId:"target-paragraph"});
    Check(target.GetVisualAncestors().OfType<DocumentFlowPanel>().First().SelectedElementBlock==target&&code.IsKeyboardFocusWithin&&buffer.Modified&&buffer.Error==null);
    Check(!studio.Session.Project.After!.GetDocumentSource("second.xhtml").Contains("Draft target"));
    code.Text="<html";code.CaretOffset=2;Pump(Task.Delay(350));var caret=code.CaretOffset;
    var preview=studio.EditorHost.GetVisualDescendants().OfType<SelectableTextBlock>().Single(c=>c.Tag is DocumentLocation {Side:BookSide.Revision,ElementId:"target-paragraph"});preview.SelectionStart=0;preview.SelectionEnd=4;Dispatcher.UIThread.RunJobs();
    Check(buffer.Draft=="<html"&&buffer.Error!=null&&code.Text=="<html"&&code.CaretOffset==caret);
    studio.CloseTestSession();
});
Test("Linked element selection supports a read-only original without changing either book", () =>
{
    var studio=new StudioWindow("compare",false);studio.Show();Pump(studio.LoadBookAsync(BookSide.Original,NavigationBook()));Pump(studio.LoadBookAsync(BookSide.Revision,NavigationBook()));Pump(studio.ExecuteAsync("sync-manual"));
    var before=studio.Session.Project.Before!.Resources.ToDictionary(p=>p.Key,p=>p.Value.ToArray());studio.ActivateBookSource(BookSide.Original,"second.xhtml");Pump(studio.ExecuteAsync("view-split"));
    var code=studio.CodeEditors["Original:second.xhtml"];code.TextArea.Focus();code.CaretOffset=code.Text.IndexOf("inline anchor</span>",StringComparison.Ordinal)+3;Dispatcher.UIThread.RunJobs();
    var display=studio.EditorHost.GetVisualDescendants().OfType<SelectableTextBlock>().Single(c=>c.Tag is DocumentLocation {Side:BookSide.Original,ElementId:"target-paragraph"});
    Check(code.IsReadOnly&&display.GetVisualAncestors().OfType<DocumentFlowPanel>().First().SelectedElementBlock==display);
    display.SelectionStart=display.SelectionEnd=0;display.SelectionStart=7;display.SelectionEnd=20;Dispatcher.UIThread.RunJobs();Check(code.SelectedText=="inline anchor"&&code.IsReadOnly);
    Check(!studio.Session.HasDrafts&&before.All(p=>studio.Session.Project.Before.Resources[p.Key].SequenceEqual(p.Value)));
    studio.CloseTestSession();
});

Test("Split scrolling follows semantic positions in both directions without moving selection or focus", () =>
{
    var studio=new StudioWindow("edit",false);studio.Show();Pump(studio.LoadBookAsync(BookSide.Revision,NavigationBook()));Pump(studio.ExecuteAsync("current-html"));studio.ActivateBookSource(BookSide.Revision,"second.xhtml");Pump(studio.ExecuteAsync("view-split"));
    var code=studio.CodeEditors["Revision:second.xhtml"];code.TextArea.Focus();code.CaretOffset=code.Text.IndexOf("Paragraph 1:",StringComparison.Ordinal);var caret=code.CaretOffset;var selection=code.SelectionLength;
    foreach(var flowName in new[]{"pages","continuous"})
    {
        Pump(studio.ExecuteAsync(flowName));code=studio.CodeEditors["Revision:second.xhtml"];code.TextArea.Focus();Pump(Task.Delay(30));
        var block=studio.EditorHost.GetVisualDescendants().OfType<Grid>().Single(c=>c.Tag is DocumentLocation {ElementId:"target-paragraph"});var scroll=block.GetVisualAncestors().OfType<ScrollViewer>().First();
        var line=code.Document.GetLineByOffset(code.Text.IndexOf("Paragraph 15:",StringComparison.Ordinal)).LineNumber;
        ScrollSource(code,(line-1)*code.TextArea.TextView.DefaultLineHeight);studio.UpdateLayout();Dispatcher.UIThread.RunJobs();
        Check(scroll.Offset.Y>0&&studio.State.ViewFor(BookSide.Revision,"second.xhtml").DesignReading?.Location.BlockIndex==studio.State.ViewFor(BookSide.Revision,"second.xhtml").CodeReading?.Location.BlockIndex,$"{flowName}: y={scroll.Offset.Y}, code={studio.State.ViewFor(BookSide.Revision,"second.xhtml").CodeReading}, design={studio.State.ViewFor(BookSide.Revision,"second.xhtml").DesignReading}, mode={studio.State.ViewFor(BookSide.Revision,"second.xhtml").ActiveSubview}, offset={code.VerticalOffset}/{code.TextArea.TextView.ScrollOffset.Y}, bounds={code.Bounds}, lines={code.Document.LineCount}, same={ReferenceEquals(code,studio.CodeEditors["Revision:second.xhtml"])}, height={code.TextArea.TextView.DefaultLineHeight}");
        Check(code.IsKeyboardFocusWithin&&code.CaretOffset==caret&&code.SelectionLength==selection&&!studio.Session.HasDrafts);
        studio.State.ViewFor(BookSide.Revision,"second.xhtml").ActiveSubview=EditorView.Design;
        var candidate=studio.EditorHost.GetVisualDescendants().OfType<Grid>().First(c=>c.Tag is DocumentLocation {Path:"second.xhtml"}&&c.Children.OfType<TextBox>().Any(t=>t.Text?.StartsWith("Paragraph 25:")==true));
        scroll.Offset=new(0,candidate.TranslatePoint(default,(Control)scroll.Content!)!.Value.Y);studio.UpdateLayout();Dispatcher.UIThread.RunJobs();
        var mapped=code.TextArea.TextView.GetVisualPosition(new AvaloniaEdit.TextViewPosition(code.Document.GetLineByOffset(code.Text.IndexOf("Paragraph 25:",StringComparison.Ordinal)).LineNumber,1),AvaloniaEdit.Rendering.VisualYPosition.LineMiddle)-code.TextArea.TextView.ScrollOffset;
        Check(code.VerticalOffset>0&&mapped.Y>=0&&mapped.Y<=code.TextArea.TextView.Bounds.Height,"The semantic target is outside the source viewport");
        Check(code.CaretOffset==caret&&code.IsKeyboardFocusWithin&&code.SelectionLength==selection);
        var y=scroll.Offset.Y;var sourceY=code.VerticalOffset;for(var i=0;i<4;i++){studio.UpdateLayout();Dispatcher.UIThread.RunJobs();}
        Check(Math.Abs(scroll.Offset.Y-y)<1&&Math.Abs(code.VerticalOffset-sourceY)<1,"Split scrolling oscillated after layout callbacks");
    }
    studio.CloseTestSession();
});
Test("Split scrolling can stay independent across view rebuild and project reopen without losing a draft", () =>
{
    var studio=new StudioWindow("edit",false);studio.Show();Pump(studio.LoadBookAsync(BookSide.Revision,NavigationBook()));Pump(studio.ExecuteAsync("current-html"));studio.ActivateBookSource(BookSide.Revision,"second.xhtml");Pump(studio.ExecuteAsync("view-split"));
    Pump(studio.ExecuteAsync("split-scroll-link"));Check(!studio.State.IsSplitScrollLinked(BookSide.Revision)&&!studio.Commands["split-scroll-link"].OfType<MenuItem>().Single().IsChecked);
    var code=studio.CodeEditors["Revision:second.xhtml"];code.TextArea.Focus();var buffer=studio.Session.Open(BookSide.Revision,"second.xhtml");studio.Session.UpdateDraft(buffer,buffer.Draft.Replace("Paragraph 1:","Pending paragraph 1:"));Pump(Task.Delay(350));
    var block=studio.EditorHost.GetVisualDescendants().OfType<Grid>().Single(c=>c.Tag is DocumentLocation {ElementId:"target-paragraph"});var scroll=block.GetVisualAncestors().OfType<ScrollViewer>().First();var initial=scroll.Offset.Y;
    ScrollSource(code,code.TextArea.TextView.DefaultLineHeight*15);studio.UpdateLayout();Dispatcher.UIThread.RunJobs();Check(Math.Abs(scroll.Offset.Y-initial)<1);
    studio.State.ViewFor(BookSide.Revision,"second.xhtml").ActiveSubview=EditorView.Design;
    var candidate=studio.EditorHost.GetVisualDescendants().OfType<Grid>().First(c=>c.Tag is DocumentLocation {Path:"second.xhtml"}&&c.Children.OfType<TextBox>().Any(t=>t.Text?.StartsWith("Paragraph 25:")==true));
    scroll.Offset=new(0,candidate.TranslatePoint(default,(Control)scroll.Content!)!.Value.Y);studio.UpdateLayout();Dispatcher.UIThread.RunJobs();var y=scroll.Offset.Y;var sourceY=code.VerticalOffset;
    Pump(studio.RefreshLiveAsync());code=studio.CodeEditors["Revision:second.xhtml"];scroll=studio.EditorHost.GetVisualDescendants().OfType<DocumentFlowPanel>().Single().GetVisualAncestors().OfType<ScrollViewer>().First();
    Check(Math.Abs(code.VerticalOffset-sourceY)<2&&Math.Abs(scroll.Offset.Y-y)<2&&buffer.Modified&&buffer.Draft.Contains("Pending paragraph 1:"));
    Pump(studio.ExecuteAsync("split-scroll-link"));Check(Math.Abs(code.VerticalOffset-sourceY)<2&&Math.Abs(scroll.Offset.Y-y)<2,"Enabling linkage jumped before navigation");Pump(studio.ExecuteAsync("split-scroll-link"));
    var path=Path.Combine(temp,"independent-split.bookproof");Pump(studio.SaveProjectToAsync(path));var loaded=new StudioWindow("edit",false);loaded.Show();Pump(loaded.LoadProjectLiveAsync(path));
    var restored=loaded.CodeEditors["Revision:second.xhtml"];var restoredScroll=loaded.EditorHost.GetVisualDescendants().OfType<DocumentFlowPanel>().Single().GetVisualAncestors().OfType<ScrollViewer>().First();
    Check(!loaded.State.IsSplitScrollLinked(BookSide.Revision)&&Math.Abs(restored.VerticalOffset-sourceY)<2&&Math.Abs(restoredScroll.Offset.Y-y)<2);
    loaded.CloseTestSession();studio.CloseTestSession();
});
Test("Split scrolling spans resources while retaining Split presentation and cannot follow invalid Code", () =>
{
    var studio=new StudioWindow("edit",false);studio.Show();Pump(studio.LoadBookAsync(BookSide.Revision,NavigationBook()));Pump(studio.ExecuteAsync("view-split"));
    var code=studio.CodeEditors["Revision:second.xhtml"];code.TextArea.Focus();Check(studio.State.Editor==EditorView.Split&&studio.State.ActivePath=="second.xhtml",$"Actual {studio.State.Editor}/{studio.State.ActivePath}; focus={code.IsKeyboardFocusWithin}; document={studio.State.ViewFor(BookSide.Revision,"second.xhtml").Editor}");
    var outer=code.GetVisualAncestors().OfType<ScrollViewer>().First(s=>s.Content is StackPanel);var block=studio.EditorHost.GetVisualDescendants().OfType<Grid>().Single(c=>c.Tag is DocumentLocation {ElementId:"target-paragraph"});var scroll=block.GetVisualAncestors().OfType<ScrollViewer>().First();
    outer.Offset=new(0,code.TranslatePoint(default,(Control)outer.Content!)!.Value.Y+code.TextArea.TextView.DefaultLineHeight*22);studio.UpdateLayout();Dispatcher.UIThread.RunJobs();
    Check(studio.State.DesignReadingResources[BookSide.Revision]=="second.xhtml"&&scroll.Offset.Y>0&&code.IsKeyboardFocusWithin);
    code.Text="<html";Pump(Task.Delay(350));scroll=studio.EditorHost.GetVisualDescendants().OfType<DocumentFlowPanel>().Single().GetVisualAncestors().OfType<ScrollViewer>().First();var before=scroll.Offset.Y;
    outer.Offset=default;studio.UpdateLayout();Dispatcher.UIThread.RunJobs();Check(code.Text=="<html"&&studio.Session.Open(BookSide.Revision,"second.xhtml").Error!=null&&Math.Abs(scroll.Offset.Y-before)<1);
    studio.CloseTestSession();
});

Test("Split scrolling preferences remain independent per source with read-only originals", () =>
{
    var studio=new StudioWindow("compare",false);studio.Show();Pump(studio.LoadBookAsync(BookSide.Original,NavigationBook()));Pump(studio.LoadBookAsync(BookSide.Revision,NavigationBook()));Pump(studio.ExecuteAsync("sync-manual"));Pump(studio.ExecuteAsync("current-html"));
    studio.ActivateBookSource(BookSide.Original,"second.xhtml");Pump(studio.ExecuteAsync("view-split"));studio.ActivateBookSource(BookSide.Revision,"second.xhtml");Pump(studio.ExecuteAsync("view-split"));
    var original=studio.CodeEditors["Original:second.xhtml"];var revision=studio.CodeEditors["Revision:second.xhtml"];
    var originalFlow=studio.EditorHost.GetVisualDescendants().OfType<DocumentFlowPanel>().Single(f=>f.Children.Any(c=>c.Tag is DocumentLocation {Side:BookSide.Original}));var originalScroll=originalFlow.GetVisualAncestors().OfType<ScrollViewer>().First();
    original.TextArea.Focus();Pump(studio.ExecuteAsync("split-scroll-link"));var start=originalScroll.Offset.Y;ScrollSource(original,original.TextArea.TextView.DefaultLineHeight*15);studio.UpdateLayout();Dispatcher.UIThread.RunJobs();
    Check(original.IsReadOnly&&original.VerticalOffset>0&&Math.Abs(originalScroll.Offset.Y-start)<1&&!studio.State.IsSplitScrollLinked(BookSide.Original));
    var originalY=original.VerticalOffset;revision.TextArea.Focus();Pump(Task.Delay(30));
    Check(studio.State.IsSplitScrollLinked(BookSide.Revision)&&studio.Commands["split-scroll-link"].OfType<MenuItem>().Single().IsChecked);
    ScrollSource(revision,revision.TextArea.TextView.DefaultLineHeight*15);studio.UpdateLayout();Dispatcher.UIThread.RunJobs();
    var revised=studio.EditorHost.GetVisualDescendants().OfType<DocumentFlowPanel>().Single(f=>f.Children.Any(c=>c.Tag is DocumentLocation {Side:BookSide.Revision}));
    Check(revised.GetVisualAncestors().OfType<ScrollViewer>().First().Offset.Y>0&&Math.Abs(original.VerticalOffset-originalY)<1&&Math.Abs(originalScroll.Offset.Y-start)<1&&!studio.Session.HasDrafts);
    studio.CloseTestSession();
});

Test("Position status distinguishes printed labels editor sheets physical PDF and paragraph context", () =>
{
    var studio=(StudioWindow)BookProof.App.App.CreateMainWindow(["--demo"]);studio.Show();Dispatcher.UIThread.RunJobs();Pump(studio.StartupTask);Pump(studio.ExecuteAsync("three-way"));Pump(studio.ExecuteAsync("sync-manual"));
    var tree=studio.FindControl<TreeView>("StudioBookTree")!;tree.SelectedItem=TreeNodes(tree).Single(n=>n.Tag is ExplorerHeading {Location:{Side:BookSide.Revision,ElementId:"page3"}});Dispatcher.UIThread.RunJobs();PumpPosition(studio);
    var status=studio.PositionStatus.Text!;Check(status.Contains("EPUB p. 3")&&status.Contains("PDF page 2/3")&&status.Contains("¶5")&&status.Contains("Editor sheet"),status);
    Check(Avalonia.Automation.AutomationProperties.GetHelpText(studio.PositionStatus)!.Contains("book.xhtml"));
    Pump(studio.ExecuteAsync("continuous"));PumpPosition(studio);Check(!studio.PositionStatus.Text!.Contains("Editor sheet"));
    Check(studio.Session.Project.PdfPage==2&&!studio.Session.HasDrafts);
    if(Environment.GetEnvironmentVariable("BOOKPROOF_CAPTURE_DIR") is {Length:>0} captures)
    {Directory.CreateDirectory(captures);studio.CaptureRenderedFrame()?.Save(Path.Combine(captures,"source-position-numbering.png"),Avalonia.Media.Imaging.PngBitmapEncoderOptions.Default);}
    studio.CloseTestSession();
});
Test("Position status uses calibrated roman labels and refuses ambiguous or missing inverse pages", () =>
{
    var studio=new StudioWindow("compare",false);studio.Show();Pump(studio.ExecuteAsync("sync-manual"));
    var source=File.ReadAllText(Path.Combine(root,"samples/original.html")).Replace("aria-label=\"2\"","aria-label=\"ii\"");
    Pump(studio.LoadBookAsync(BookSide.Original,Task.Run(()=>Book.LoadBytesAsync("roman.html",System.Text.Encoding.UTF8.GetBytes(source))).GetAwaiter().GetResult()));
    Pump(studio.LoadBookAsync(BookSide.Revision,Task.Run(()=>Book.LoadAsync(Path.Combine(root,"samples/revision.epub"))).GetAwaiter().GetResult()));Pump(studio.LoadLivePdfAsync(File.ReadAllBytes(Path.Combine(root,"samples/source.pdf")),"source.pdf"));Pump(studio.ExecuteAsync("three-way"));
    studio.FindControl<NumericUpDown>("StudioPdfAlignmentPage")!.Value=2;Dispatcher.UIThread.RunJobs();Pump(studio.ExecuteAsync("set-anchor"));studio.ActivatePdfSource();PumpPosition(studio);
    Check(studio.PositionStatus.Text!.Contains("PDF page 2/3")&&studio.PositionStatus.Text.Contains("EPUB p. ii")&&studio.PositionStatus.Text.Contains("¶3"),studio.PositionStatus.Text!);
    var markers=TextProjection.Build(studio.Session.Project.Before!,new()).Pages;studio.Session.Project.PageMapping.Calibrate(markers[0],2);studio.ActivatePdfSource();PumpPosition(studio);
    Check(studio.PositionStatus.Text!.Contains("ambiguous")&&!studio.PositionStatus.Text.Contains("¶"));
    studio.Session.Project.PageMapping.Anchors.Clear();studio.Session.Project.PageMapping.Offset=-99;studio.ActivatePdfSource();PumpPosition(studio);
    Check(studio.PositionStatus.Text!.Contains("unmapped")&&studio.PositionStatus.Text.Contains("PDF page 2/3")&&studio.Session.Project.PdfPage==2);
    studio.CloseTestSession();
});
Test("Position status follows reading separately from the caret and never describes invalid Code as a known page", () =>
{
    var studio=new StudioWindow("edit",false);studio.Show();Pump(studio.LoadBookAsync(BookSide.Revision,NavigationBook()));Pump(studio.ExecuteAsync("current-html"));studio.ActivateBookSource(BookSide.Revision,"second.xhtml");Pump(studio.ExecuteAsync("view-code"));
    var code=studio.CodeEditors["Revision:second.xhtml"];code.TextArea.Focus();code.CaretOffset=code.Text.IndexOf("Paragraph 1:",StringComparison.Ordinal);PumpPosition(studio);var caret=code.CaretOffset;
    Check(studio.PositionStatus.Text!.Contains("¶3")&&studio.PositionStatus.Text.Contains("EPUB p. 3"),studio.PositionStatus.Text!);
    ScrollSource(code,code.TextArea.TextView.DefaultLineHeight*17);studio.UpdateLayout();Dispatcher.UIThread.RunJobs();PumpPosition(studio);
    Check(studio.PositionStatus.Text!.Contains("Reading ¶17")&&code.CaretOffset==caret&&studio.SourcePositionStatus.Text!.Contains("Source 4:"),studio.PositionStatus.Text!);
    code.Text="<html";PumpPosition(studio);Check(studio.PositionStatus.Text!.Contains("unavailable")&&studio.PositionStatus.Text.Contains("invalid Code"),studio.PositionStatus.Text!);
    studio.CloseTestSession();
});

Test("Printed EPUB navigation identifies roman pages without IDs separately from editor sheets", () =>
{
    var studio=new StudioWindow("compare",false);studio.Show();var source="<html><head><title>Printed</title></head><body><h1>Printed pages</h1><p><span role='doc-pagebreak' aria-label='vii'></span>Printed text.</p></body></html>";
    Pump(studio.LoadBookAsync(BookSide.Original,Task.Run(()=>Book.LoadBytesAsync("printed.html",System.Text.Encoding.UTF8.GetBytes(source))).GetAwaiter().GetResult()));
    foreach(var flow in new[]{"pages","continuous"})
    {
        Pump(studio.ExecuteAsync(flow));var tree=studio.FindControl<TreeView>("StudioBookTree")!;var page=TreeNodes(tree).Single(n=>n.Header is string label&&label=="EPUB page vii");
        Check(Avalonia.Automation.AutomationProperties.GetName(page)!.Contains("EPUB page vii"));tree.SelectedItem=page;Dispatcher.UIThread.RunJobs();PumpPosition(studio);
        Check(studio.PositionStatus.Text!.Contains("EPUB p. vii"),studio.PositionStatus.Text!);
        Check(studio.PositionStatus.Text.Contains("Editor sheet")== (flow=="pages"));
    }
    Check(!studio.Session.HasDrafts&&studio.Session.Project.Before!.Resources["printed.html"].SequenceEqual(System.Text.Encoding.UTF8.GetBytes(source)));
    studio.CloseTestSession();
});

Test("Three-source semantic navigation retains independent zoom and distinct paragraph geometry", () =>
{
    var studio=(StudioWindow)BookProof.App.App.CreateMainWindow(["--demo"]);studio.Show();Dispatcher.UIThread.RunJobs();Pump(studio.StartupTask);
    Pump(studio.ExecuteAsync("three-way"));Pump(studio.ExecuteAsync("sync-manual"));Pump(studio.ExecuteAsync("sync-all"));
    var original=studio.Session.Project.Before!.Resources.ToDictionary(r=>r.Key,r=>r.Value.ToArray());
    var revision=studio.Session.Project.After!.Resources.ToDictionary(r=>r.Key,r=>r.Value.ToArray());var pdf=studio.Session.Project.PdfBytes!.ToArray();
    studio.ActivateBookSource(BookSide.Original,"original.html");studio.ZoomSlider.Value=125;Dispatcher.UIThread.RunJobs();
    studio.ActivateBookSource(BookSide.Revision,"book.xhtml");studio.ZoomSlider.Value=175;Dispatcher.UIThread.RunJobs();
    studio.ActivatePdfSource();studio.ZoomSlider.Value=200;Dispatcher.UIThread.RunJobs();
    studio.ActivateBookSource(BookSide.Revision,"book.xhtml");
    foreach(var flow in new[]{"pages","continuous"})foreach(var mode in new[]{"sync-manual","sync-locked"})
    {
        Pump(studio.ExecuteAsync(mode));Pump(studio.ExecuteAsync(flow));var tree=studio.FindControl<TreeView>("StudioBookTree")!;
        tree.SelectedItem=null;tree.SelectedItem=TreeNodes(tree).Single(n=>n.Tag is ExplorerHeading {Location:{Side:BookSide.Revision,ElementId:"page3"}});
        Dispatcher.UIThread.RunJobs();if(mode=="sync-manual")Pump(studio.ExecuteAsync("sync-now"));else Pump(studio.SynchronizationTask);PumpPosition(studio);
        Check(studio.Session.Project.PdfPage==3,$"{flow}/{mode}: PDF {studio.Session.Project.PdfPage}; {studio.GlobalStatus.Text}; active={studio.State.ActiveSide}/{studio.State.PdfFocused}; position={studio.State.ViewFor(BookSide.Revision,"book.xhtml").Position}; reading={studio.State.ViewFor(BookSide.Revision,"book.xhtml").Reading}");
        Check(studio.State.ViewFor(BookSide.Original,"original.html").Position is {BlockIndex:5}&&studio.State.ViewFor(BookSide.Revision,"book.xhtml").Position is {ElementId:"page3"}&&studio.StyleSelection is {Index:4},studio.GlobalStatus.Text!);
        Check(studio.State.ViewFor(BookSide.Original,"original.html").Zoom==1.25&&studio.State.ViewFor(BookSide.Revision,"book.xhtml").Zoom==1.75&&studio.State.PdfView.Zoom==2);
        Check(studio.State.ActiveSide==BookSide.Revision&&!studio.State.PdfFocused&&studio.PositionStatus.Text!.Contains("EPUB p. 3")&&studio.PositionStatus.Text.Contains("PDF page 3/3"));
    }
    Check(original.All(r=>studio.Session.Project.Before!.Resources[r.Key].SequenceEqual(r.Value))&&revision.All(r=>studio.Session.Project.After!.Resources[r.Key].SequenceEqual(r.Value))&&pdf.SequenceEqual(studio.Session.Project.PdfBytes)&&!studio.Session.HasDrafts);
    studio.CloseTestSession();
});

Test("PDF anchor manager selects adjusts removes and reopens piecewise calibration without moving source views", () =>
{
    var studio=(StudioWindow)BookProof.App.App.CreateMainWindow(["--demo"]);studio.Show();Dispatcher.UIThread.RunJobs();Pump(studio.StartupTask);Pump(studio.ExecuteAsync("three-way"));Pump(studio.ExecuteAsync("sync-manual"));Pump(studio.ExecuteAsync("focus-pdf-alignment"));
    studio.ActivateBookSource(BookSide.Revision,"book.xhtml");Pump(studio.ExecuteAsync("view-code"));
    var code=studio.CodeEditors["Revision:book.xhtml"];code.CaretOffset=80;
    var buffer=studio.Session.Open(BookSide.Revision,"book.xhtml");studio.Session.UpdateDraft(buffer,buffer.Draft.Replace("OCR error","Calibration draft"));var draft=buffer.Draft;
    var original=studio.Session.Project.Before!.Resources.ToDictionary(r=>r.Key,r=>r.Value.ToArray());var pdf=studio.Session.Project.PdfBytes!.ToArray();
    var markers=studio.FindControl<ComboBox>("StudioPdfMarkers")!;var anchors=studio.FindControl<ListBox>("StudioPdfAnchors")!;var details=studio.FindControl<TextBlock>("StudioPdfMapping")!;
    var page=studio.Session.Project.PdfPage;var position=studio.State.ViewFor(BookSide.Revision,"book.xhtml").Position;
    Pump(studio.ExecuteAsync("sync-locked"));
    markers.SelectedIndex=1;Dispatcher.UIThread.RunJobs();Check(studio.Session.Project.PdfPage==page&&ReferenceEquals(code,studio.CodeEditors["Revision:book.xhtml"])&&studio.State.ViewFor(BookSide.Revision,"book.xhtml").Position==position);
    Pump(studio.ExecuteAsync("sync-manual"));
    studio.FindControl<NumericUpDown>("StudioPdfAlignmentPage")!.Value=1;Dispatcher.UIThread.RunJobs();Pump(studio.ExecuteAsync("set-anchor"));
    Check(studio.Session.Project.PageMapping.Anchors.Single() is {MarkerKey:"original.html#page1",PdfPage:1}&&details.Text!.Contains("Direct calibrated anchor"));
    studio.FindControl<NumericUpDown>("StudioPdfAlignmentPage")!.Value=2;Dispatcher.UIThread.RunJobs();Pump(studio.ExecuteAsync("set-anchor"));
    Check(studio.Session.Project.PageMapping.Anchors.Count==1&&studio.Session.Project.PageMapping.Anchors[0].PdfPage==2);
    markers.SelectedIndex=3;Dispatcher.UIThread.RunJobs();Check(details.Text!.Contains("Physical PDF page 4")&&details.Text.Contains("outside the loaded PDF")&&details.Text.Contains("Numeric label difference")&&details.Text.Contains("original.html#page1"));
    studio.FindControl<NumericUpDown>("StudioPdfAlignmentPage")!.Value=3;Dispatcher.UIThread.RunJobs();Pump(studio.ExecuteAsync("set-anchor"));
    Check(anchors.ItemCount==2&&details.Text!.Contains("Direct calibrated anchor")&&studio.Session.Project.PdfPage==3);
    anchors.SelectedIndex=0;Dispatcher.UIThread.RunJobs();Check(studio.Session.Project.PdfPage==3&&markers.SelectedIndex==1);
    Pump(studio.ExecuteAsync("remove-anchor"));Check(anchors.ItemCount==1&&studio.Session.Project.PageMapping.Anchors.Single().MarkerKey=="original.html#page3");
    Check(details.Text!.Contains("fallback offset")&&details.Text.Contains("Physical PDF page 1")&&studio.Session.Project.PdfPage==3);
    Check(buffer.Draft==draft&&buffer.Modified&&code.CaretOffset==80&&original.All(r=>studio.Session.Project.Before!.Resources[r.Key].SequenceEqual(r.Value))&&pdf.SequenceEqual(studio.Session.Project.PdfBytes));
    var path=Path.Combine(temp,"anchor-manager.bookproof");Pump(studio.SaveProjectToAsync(path));Pump(studio.LoadProjectLiveAsync(path));
    markers=studio.FindControl<ComboBox>("StudioPdfMarkers")!;markers.SelectedIndex=3;Dispatcher.UIThread.RunJobs();
    Check(studio.Session.Project.PageMapping.Anchors.Single() is {MarkerKey:"original.html#page3",PdfPage:3}&&details.Text!.Contains("Direct calibrated anchor"));
    if(Environment.GetEnvironmentVariable("BOOKPROOF_CAPTURE_DIR") is {Length:>0} captures)
    {Directory.CreateDirectory(captures);Pump(studio.ExecuteAsync("focus-pdf-alignment"));studio.UpdateLayout();studio.CaptureRenderedFrame()?.Save(Path.Combine(captures,"pdf-anchor-manager.png"),Avalonia.Media.Imaging.PngBitmapEncoderOptions.Default);}
    studio.CloseTestSession();
});
Test("PDF anchor manager explains missing identities removes orphan anchors and uses the current original caret", () =>
{
    var studio=(StudioWindow)BookProof.App.App.CreateMainWindow(["--demo"]);studio.Show();Dispatcher.UIThread.RunJobs();Pump(studio.StartupTask);Pump(studio.ExecuteAsync("sync-manual"));
    studio.ActivateBookSource(BookSide.Original,"original.html");Pump(studio.ExecuteAsync("view-code"));var code=studio.CodeEditors["Original:original.html"];
    code.TextArea.Focus();code.CaretOffset=code.Text.IndexOf("Numbers matter",StringComparison.Ordinal)+3;Pump(studio.FollowLivePdfAsync(false));
    var details=studio.FindControl<TextBlock>("StudioPdfMapping")!;Check(details.Text!.Contains("EPUB p. 3"),details.Text!);
    studio.Session.Project.PageMapping.Anchors.Add(new("missing.xhtml#lost",2));Pump(studio.FollowLivePdfAsync(false));
    var anchors=studio.FindControl<ListBox>("StudioPdfAnchors")!;anchors.SelectedIndex=0;Dispatcher.UIThread.RunJobs();var page=studio.Session.Project.PdfPage;
    Check(details.Text!.Contains("Missing or ambiguous")&&anchors.Items[0]!.ToString()!.Contains("missing marker"));
    Check(studio.Commands["set-anchor"].All(c=>!c.IsEnabled)&&studio.Commands["remove-anchor"].All(c=>c.IsEnabled));
    Pump(studio.ExecuteAsync("remove-anchor"));Check(studio.Session.Project.PageMapping.Anchors.Count==0&&studio.Session.Project.PdfPage==page);
    Check(studio.SearchCommandsFor("Reset PDF page anchors").Single().DisabledReason!=null&&!studio.Session.HasDrafts);
    studio.CloseTestSession();
});

Test("PDF lifecycle retains calibration while hidden rejects invalid replacements and resets the new scan viewport", () =>
{
    var studio=(StudioWindow)BookProof.App.App.CreateMainWindow(["--demo"]);studio.Show();Dispatcher.UIThread.RunJobs();Pump(studio.StartupTask);Pump(studio.ExecuteAsync("three-way"));Pump(studio.ExecuteAsync("sync-manual"));
    studio.ActivateBookSource(BookSide.Revision,"book.xhtml");Pump(studio.ExecuteAsync("view-code"));var code=studio.CodeEditors["Revision:book.xhtml"];code.CaretOffset=90;
    var buffer=studio.Session.Open(BookSide.Revision,"book.xhtml");studio.Session.UpdateDraft(buffer,buffer.Draft.Replace("OCR error","Retained draft"));var draft=buffer.Draft;
    var original=studio.Session.Project.Before!.Resources.ToDictionary(r=>r.Key,r=>r.Value.ToArray());var revision=studio.Session.Project.After!.Resources.ToDictionary(r=>r.Key,r=>r.Value.ToArray());
    var mapping=studio.Session.Project.PageMapping;mapping.Offset=4;var markers=TextProjection.Build(studio.Session.Project.Before!,new()).Pages;mapping.Calibrate(markers[1],2);
    Pump(studio.ExecuteAsync("pdf-previous"));Check(studio.Session.Project.PdfPage==1);studio.ActivatePdfSource();studio.ZoomSlider.Value=200;Dispatcher.UIThread.RunJobs();studio.UpdateLayout();
    var viewport=studio.EditorHost.GetVisualDescendants().OfType<ScrollViewer>().Single(s=>s.Content is Image);viewport.Offset=new(50,400);Dispatcher.UIThread.RunJobs();var x=viewport.Offset.X;var y=viewport.Offset.Y;
    foreach(var mode in new[]{"two-way","mode-edit","mode-compare","three-way"})Pump(studio.ExecuteAsync(mode));studio.UpdateLayout();
    viewport=studio.EditorHost.GetVisualDescendants().OfType<ScrollViewer>().Single(s=>s.Content is Image);
    Check(studio.Session.Project.PdfPage==1&&studio.State.PdfView.Zoom==2&&Math.Abs(viewport.Offset.Y-y)<2&&Math.Abs(viewport.Offset.X-x)<2&&ReferenceEquals(mapping,studio.Session.Project.PageMapping)&&mapping.Offset==4&&mapping.Anchors.Count==1);
    var bytes=studio.Session.Project.PdfBytes!;var name=studio.Session.Project.PdfName;var view=studio.State.PdfView;
    try{Pump(studio.LoadLivePdfAsync(System.Text.Encoding.ASCII.GetBytes("This is not a PDF."),"broken.pdf"));throw new Exception("Accepted an invalid PDF");}
    catch(Exception ex) when(ex is not Exception {Message:"Accepted an invalid PDF"}){}
    Check(ReferenceEquals(bytes,studio.Session.Project.PdfBytes)&&studio.Session.Project.PdfName==name&&ReferenceEquals(mapping,studio.Session.Project.PageMapping)&&studio.State.PdfView==view&&Math.Abs(viewport.Offset.Y-y)<2);
    Pump(studio.LoadLivePdfAsync(bytes.ToArray(),"replacement.pdf"));studio.UpdateLayout();
    viewport=studio.EditorHost.GetVisualDescendants().OfType<ScrollViewer>().Single(s=>s.Content is Image);
    Check(studio.Session.Project.PdfName=="replacement.pdf"&&studio.Session.Project.PdfPage==1&&studio.Session.Project.PageMapping is {Offset:0,Anchors.Count:0});
    Check(studio.GlobalStatus.Text!.Contains("calibration reset"));
    Check(studio.State.PdfView.FitWidth&&!studio.State.PdfView.FitPage&&viewport.Offset.X<1&&viewport.Offset.Y<1,$"Replacement retained stale viewport: {viewport.Offset}; saved={studio.State.PdfView.ViewportX}/{studio.State.PdfView.ViewportY}");
    Check(buffer.Draft==draft&&buffer.Modified&&studio.CodeEditors["Revision:book.xhtml"].CaretOffset==90&&original.All(r=>studio.Session.Project.Before!.Resources[r.Key].SequenceEqual(r.Value))&&revision.All(r=>studio.Session.Project.After!.Resources[r.Key].SequenceEqual(r.Value)));
    studio.CloseTestSession();
});

Test("PDF page cache coalesces workers bounds LRU memory retries errors and discards retired source results", () =>
{
    var calls=new System.Collections.Concurrent.ConcurrentDictionary<int,int>();var entered=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
    using var gate=new ManualResetEventSlim();var blockedPage=1;var ranOnUi=0;
    using var cache=new PdfPageCache((bytes,page)=>
    {
        if(Dispatcher.UIThread.CheckAccess())Interlocked.Exchange(ref ranOnUi,1);
        var count=calls.AddOrUpdate(page,1,(_,value)=>value+1);
        if(page==blockedPage){entered.TrySetResult();gate.Wait();}
        if(page==5&&count==1)throw new InvalidDataException("Render failed once");
        return Enumerable.Repeat(bytes[0],page==4?24:8).ToArray();
    },maxPages:2,maxBytes:18);
    cache.Bind([1]);var first=cache.GetAsync(1);Check(ReferenceEquals(first,cache.GetAsync(1)));Pump(entered.Task);
    var dispatched=false;Dispatcher.UIThread.Post(()=>dispatched=true);Dispatcher.UIThread.RunJobs();Check(dispatched&&!first.IsCompleted&&cache.PendingPages==1);
    gate.Set();Pump(first);Pump(cache.GetAsync(2));Pump(cache.GetAsync(1));Pump(cache.GetAsync(3));
    Check(calls[1]==1&&cache.CachedPages==2&&cache.CachedBytes==16&&ranOnUi==0);
    Pump(cache.GetAsync(2));Check(calls[2]==2);Pump(cache.GetAsync(4));Pump(cache.GetAsync(4));Check(calls[4]==2&&cache.CachedBytes<=18);
    try{Pump(cache.GetAsync(5));throw new Exception("Accepted failed render");}catch(InvalidDataException){}
    Pump(cache.GetAsync(5));Check(calls[5]==2&&cache.PendingPages==0);
    entered=new(TaskCreationOptions.RunContinuationsAsynchronously);blockedPage=6;gate.Reset();var old=cache.GetAsync(6);Pump(entered.Task);
    cache.Bind([2]);Pump(cache.GetAsync(1));gate.Set();Pump(old);Check(cache.CachedPages==1&&cache.CachedBytes==8&&cache.GetAsync(1).Result[0]==2);
    entered=new(TaskCreationOptions.RunContinuationsAsynchronously);blockedPage=7;gate.Reset();var retired=cache.GetAsync(7);Pump(entered.Task);cache.Dispose();gate.Set();Pump(retired);
    Check(cache.CachedPages==0&&cache.CachedBytes==0&&cache.PendingPages==0);
});
Test("Slow PDF rendering keeps Code editable rejects stale pages and offers a page-specific retry", () =>
{
    var studio=(StudioWindow)BookProof.App.App.CreateMainWindow(["--demo"]);studio.Show();Dispatcher.UIThread.RunJobs();Pump(studio.StartupTask);Pump(studio.ExecuteAsync("three-way"));Pump(studio.ExecuteAsync("sync-manual"));
    studio.ActivateBookSource(BookSide.Revision,"book.xhtml");Pump(studio.ExecuteAsync("view-code"));var code=studio.CodeEditors["Revision:book.xhtml"];
    using var gate=new ManualResetEventSlim();var entered=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);var attempts=0;var onUi=0;
    studio.PdfRenderer.Dispose();studio.PdfRenderer=new((_,page)=>
    {
        if(Dispatcher.UIThread.CheckAccess())Interlocked.Exchange(ref onUi,1);
        if(page==3){entered.TrySetResult();gate.Wait();}
        if(page==2&&Interlocked.Increment(ref attempts)==1)throw new InvalidDataException("Simulated page decode failure");
        return PdfPng(20+page);
    });studio.PdfRenderer.Bind(studio.Session.Project.PdfBytes);
    var input=studio.EditorHost.GetVisualDescendants().OfType<NumericUpDown>().Single();input.Value=3;Dispatcher.UIThread.RunJobs();var delayed=studio.PdfRenderTask;Pump(entered.Task);
    var image=studio.EditorHost.GetVisualDescendants().OfType<Image>().Single(i=>i.Source!=null);
    Check(!image.IsVisible&&studio.EditorHost.GetVisualDescendants().OfType<TextBlock>().Any(t=>t.IsVisible&&t.Text=="Rendering PDF page 3…"));
    code.Text+="\n<!-- Editable while the scan renders -->";code.TextArea.Focus();code.CaretOffset=30;
    Check(studio.Session.Open(BookSide.Revision,"book.xhtml").Modified&&code.Text.Contains("Editable while")&&!delayed.IsCompleted&&onUi==0);
    input.Value=1;Dispatcher.UIThread.RunJobs();Pump(studio.PdfRenderTask);Check(image.IsVisible&&((Avalonia.Media.Imaging.Bitmap)image.Source!).PixelSize.Width==21);
    gate.Set();Pump(delayed);Check(studio.Session.Project.PdfPage==1&&((Avalonia.Media.Imaging.Bitmap)image.Source!).PixelSize.Width==21&&code.CaretOffset==30);
    input.Value=2;Dispatcher.UIThread.RunJobs();try{Pump(studio.PdfRenderTask);}catch(InvalidDataException){}
    Check(!image.IsVisible&&studio.EditorHost.GetVisualDescendants().OfType<TextBlock>().Any(t=>t.IsVisible&&t.Text!.Contains("PDF page 2 could not be rendered")));
    Check(studio.EditorHost.GetVisualDescendants().OfType<Button>().Single(button=>studio.Commands["pdf-retry"].Contains(button)).IsVisible);Pump(studio.ExecuteAsync("pdf-retry"));
    Check(image.IsVisible&&((Avalonia.Media.Imaging.Bitmap)image.Source!).PixelSize.Width==22&&attempts==2&&ReferenceEquals(code,studio.CodeEditors["Revision:book.xhtml"]));
    studio.CloseTestSession();
});
Test("Late PDF workers cannot replace a new scan or repopulate a closed workspace", () =>
{
    var studio=(StudioWindow)BookProof.App.App.CreateMainWindow(["--demo"]);studio.Show();Dispatcher.UIThread.RunJobs();Pump(studio.StartupTask);Pump(studio.ExecuteAsync("three-way"));Pump(studio.ExecuteAsync("sync-manual"));
    var original=studio.Session.Project.PdfBytes!;var replacement=original.ToArray();
    using var oldGate=new ManualResetEventSlim();using var closeGate=new ManualResetEventSlim();
    var oldEntered=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);var closeEntered=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
    studio.PdfRenderer.Dispose();studio.PdfRenderer=new((bytes,page)=>
    {
        if(page==2){if(ReferenceEquals(bytes,original)){oldEntered.TrySetResult();oldGate.Wait();}else{closeEntered.TrySetResult();closeGate.Wait();}}
        return PdfPng((ReferenceEquals(bytes,original)?30:40)+page);
    });studio.PdfRenderer.Bind(original);
    var input=studio.EditorHost.GetVisualDescendants().OfType<NumericUpDown>().Single();input.Value=1;Dispatcher.UIThread.RunJobs();Pump(studio.PdfRenderTask);
    input.Value=2;Dispatcher.UIThread.RunJobs();var obsolete=studio.PdfRenderTask;Pump(oldEntered.Task);
    Pump(studio.LoadLivePdfAsync(replacement,"new-scan.pdf"));var image=studio.EditorHost.GetVisualDescendants().OfType<Image>().Single(i=>i.Source!=null);
    Check(((Avalonia.Media.Imaging.Bitmap)image.Source!).PixelSize.Width==41&&studio.Session.Project.PdfPage==1);
    oldGate.Set();Pump(obsolete);Check(studio.Session.Project.PdfName=="new-scan.pdf"&&((Avalonia.Media.Imaging.Bitmap)image.Source!).PixelSize.Width==41&&studio.PdfRenderer.CachedPages==1);
    input=studio.EditorHost.GetVisualDescendants().OfType<NumericUpDown>().Single();input.Value=2;Dispatcher.UIThread.RunJobs();var closing=studio.PdfRenderTask;Pump(closeEntered.Task);
    studio.CloseTestSession();closeGate.Set();Pump(closing);Check(!studio.IsVisible&&studio.PdfRenderer.CachedPages==0&&studio.PdfRenderer.PendingPages==0);
});

Test("Three-source columns resize by keyboard and mouse while Inspector collapse retains live drafts", () =>
{
    var studio=(StudioWindow)BookProof.App.App.CreateMainWindow(["--demo"]);studio.Show();Dispatcher.UIThread.RunJobs();Pump(studio.StartupTask);Pump(studio.ExecuteAsync("three-way"));Pump(studio.ExecuteAsync("sync-manual"));
    studio.ActivateBookSource(BookSide.Revision,"book.xhtml");Pump(studio.ExecuteAsync("view-code"));studio.UpdateLayout();
    var source=studio.CodeEditors["Revision:book.xhtml"];source.Text=source.Text.Replace("OCR error","Column draft");source.Select(12,7);source.CaretOffset=19;
    var buffer=studio.Session.Open(BookSide.Revision,"book.xhtml");var draft=buffer.Draft;var pdf=studio.Session.Project.PdfBytes!.ToArray();var original=studio.Session.Project.Before!.OriginalBytes.ToArray();
    var columns=(Grid)studio.EditorHost.Content!;var dividers=columns.Children.OfType<GridSplitter>().ToArray();var start=columns.ColumnDefinitions[0].ActualWidth;
    Pump(studio.ExecuteAsync("focus-source-divider"));Check(dividers[0].IsFocused);
    studio.KeyPress(Key.Right,RawInputModifiers.None,PhysicalKey.ArrowRight,null);studio.KeyRelease(Key.Right,RawInputModifiers.None,PhysicalKey.ArrowRight,null);Dispatcher.UIThread.RunJobs();studio.UpdateLayout();
    Check(columns.ColumnDefinitions[0].ActualWidth>start+10&&studio.State.ThreeWayPaneWeights[0]>1d/3);
    var point=dividers[0].TranslatePoint(new Point(2,dividers[0].Bounds.Height/2),studio)!.Value;
    studio.MouseDown(point,MouseButton.Left);studio.MouseMove(point+new Vector(-36,0));studio.MouseUp(point+new Vector(-36,0),MouseButton.Left);Dispatcher.UIThread.RunJobs();studio.UpdateLayout();
    Check(columns.ColumnDefinitions[0].ActualWidth<start&&buffer.Draft==draft&&source.CaretOffset==19&&source.SelectionLength==7);
    dividers[1].Focus();studio.KeyPress(Key.Home,RawInputModifiers.None,PhysicalKey.Home,null);studio.KeyRelease(Key.Home,RawInputModifiers.None,PhysicalKey.Home,null);Dispatcher.UIThread.RunJobs();studio.UpdateLayout();
    Check(studio.State.ThreeWayPaneWeights.All(v=>Math.Abs(v-1d/3)<1e-9)&&Math.Abs(columns.ColumnDefinitions[0].ActualWidth-columns.ColumnDefinitions[4].ActualWidth)<2);
    Check(Avalonia.Automation.AutomationProperties.GetName(dividers[0])!.Contains("PDF and Original")&&Avalonia.Automation.AutomationProperties.GetHelpText(dividers[1])!.Contains("Left/Right"));
    Pump(studio.ExecuteAsync("focus-inspector"));studio.UpdateLayout();Check(studio.InspectorHost.IsVisible);
    studio.Commands["hide-inspector"].OfType<Button>().Single().RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Dispatcher.UIThread.RunJobs();studio.UpdateLayout();
    Check(!studio.InspectorHost.IsVisible&&studio.State.InspectorHidden&&ReferenceEquals(columns,studio.EditorHost.Content)&&ReferenceEquals(source,studio.CodeEditors["Revision:book.xhtml"]));
    studio.Width=980;Dispatcher.UIThread.RunJobs();studio.UpdateLayout();Check(columns.ColumnDefinitions.Where((_,i)=>i%2==0).All(c=>c.ActualWidth>=179)&&!studio.LeftHost.IsVisible);
    Check(buffer.Modified&&buffer.Draft==draft&&source.SelectionLength==7&&pdf.SequenceEqual(studio.Session.Project.PdfBytes)&&original.SequenceEqual(studio.Session.Project.Before.OriginalBytes));
    if(Environment.GetEnvironmentVariable("BOOKPROOF_CAPTURE_DIR") is {Length:>0} captures)
    {Directory.CreateDirectory(captures);studio.CaptureRenderedFrame()?.Save(Path.Combine(captures,"resizable-three-source-columns.png"),Avalonia.Media.Imaging.PngBitmapEncoderOptions.Default);}
    studio.CloseTestSession();
});
Test("Source column layouts remain independent through mode changes project reopen and explicit panel hiding", () =>
{
    var studio=(StudioWindow)BookProof.App.App.CreateMainWindow(["--demo"]);studio.Show();Dispatcher.UIThread.RunJobs();Pump(studio.StartupTask);Pump(studio.ExecuteAsync("sync-manual"));
    void Resize()
    {Pump(studio.ExecuteAsync("focus-source-divider"));studio.KeyPress(Key.Right,RawInputModifiers.None,PhysicalKey.ArrowRight,null);studio.KeyRelease(Key.Right,RawInputModifiers.None,PhysicalKey.ArrowRight,null);Dispatcher.UIThread.RunJobs();studio.UpdateLayout();}
    Pump(studio.ExecuteAsync("two-way"));Resize();var two=studio.State.TwoWayPaneWeights.ToArray();
    Pump(studio.ExecuteAsync("three-way"));Resize();var three=studio.State.ThreeWayPaneWeights.ToArray();
    Check(two[0]>.5&&three[0]>1d/3);Pump(studio.ExecuteAsync("focus-inspector"));Pump(studio.ExecuteAsync("hide-inspector"));
    Pump(studio.ExecuteAsync("continuous"));Check(studio.State.ThreeWayPaneWeights.SequenceEqual(three));
    var path=Path.Combine(temp,"source-columns.bookproof");Pump(studio.SaveProjectToAsync(path));Pump(studio.ExecuteAsync("balance-source-columns"));Pump(studio.ExecuteAsync("focus-inspector"));
    Pump(studio.LoadProjectLiveAsync(path));studio.UpdateLayout();
    Check(studio.State.InspectorHidden&&!studio.InspectorHost.IsVisible&&studio.State.ThreeWayPaneWeights.Zip(three).All(p=>Math.Abs(p.First-p.Second)<1e-9));
    Pump(studio.ExecuteAsync("two-way"));Check(studio.State.TwoWayPaneWeights.Zip(two).All(p=>Math.Abs(p.First-p.Second)<1e-9));
    var columns=(Grid)studio.EditorHost.Content!;Check(columns.ColumnDefinitions[0].ActualWidth>columns.ColumnDefinitions[2].ActualWidth);
    Pump(studio.ExecuteAsync("mode-edit"));Check(studio.SearchCommandsFor("Resize source columns with keyboard").Single().DisabledReason!=null);
    Check(studio.Commands["focus-source-divider"].All(c=>!c.IsEnabled)&&studio.Commands["balance-source-columns"].All(c=>!c.IsEnabled));
    Pump(studio.ExecuteAsync("mode-compare"));Check(studio.State.TwoWayPaneWeights.Zip(two).All(p=>Math.Abs(p.First-p.Second)<1e-9));
    Pump(studio.ExecuteAsync("focus-inspector"));Check(!studio.State.InspectorHidden&&studio.InspectorHost.IsVisible);
    studio.CloseTestSession();
});

Test("Source editor groups compose independent Code Split and PDF layouts without crossing input ownership", () =>
{
    var studio=(StudioWindow)BookProof.App.App.CreateMainWindow(["--demo"]);studio.Show();Dispatcher.UIThread.RunJobs();Pump(studio.StartupTask);Pump(studio.ExecuteAsync("three-way"));Pump(studio.ExecuteAsync("sync-manual"));
    var originalBytes=studio.Session.Project.Before!.Resources.ToDictionary(r=>r.Key,r=>r.Value.ToArray());var pdf=studio.Session.Project.PdfBytes!.ToArray();
    studio.ActivateBookSource(BookSide.Original,"original.html");Pump(studio.ExecuteAsync("view-code"));
    studio.ActivateBookSource(BookSide.Revision,"book.xhtml");Pump(studio.ExecuteAsync("view-split"));studio.UpdateLayout();
    var original=studio.CodeEditors["Original:original.html"];var revision=studio.CodeEditors["Revision:book.xhtml"];revision.Text=revision.Text.Replace("OCR error","Grouped draft");revision.Select(12,7);revision.CaretOffset=19;
    var buffer=studio.Session.Open(BookSide.Revision,"book.xhtml");var draft=buffer.Draft;
    var groups=(Grid)studio.EditorHost.Content!;var nested=groups.GetVisualDescendants().OfType<Grid>().Single(g=>g.Classes.Contains("studio-linked-split"));
    var parentWeights=studio.State.ThreeWayPaneWeights.ToArray();var inner=nested.Children.OfType<GridSplitter>().Single();inner.Focus();
    studio.KeyPress(Key.Right,RawInputModifiers.None,PhysicalKey.ArrowRight,null);studio.KeyRelease(Key.Right,RawInputModifiers.None,PhysicalKey.ArrowRight,null);Dispatcher.UIThread.RunJobs();studio.UpdateLayout();
    var ratio=studio.State.ViewFor(BookSide.Revision,"book.xhtml").SplitRatio;Check(ratio>.5&&studio.State.ThreeWayPaneWeights.SequenceEqual(parentWeights));
    Pump(studio.ExecuteAsync("focus-source-divider"));studio.KeyPress(Key.Right,RawInputModifiers.None,PhysicalKey.ArrowRight,null);studio.KeyRelease(Key.Right,RawInputModifiers.None,PhysicalKey.ArrowRight,null);Dispatcher.UIThread.RunJobs();studio.UpdateLayout();
    Check(studio.State.ThreeWayPaneWeights[0]>1d/3&&studio.State.ViewFor(BookSide.Revision,"book.xhtml").SplitRatio==ratio&&ReferenceEquals(original,studio.CodeEditors["Original:original.html"])&&ReferenceEquals(revision,studio.CodeEditors["Revision:book.xhtml"]));
    original.TextArea.Focus();Dispatcher.UIThread.RunJobs();Check(studio.State.ActiveSide==BookSide.Original&&studio.State.Editor==EditorView.Code&&original.IsReadOnly);
    revision.TextArea.Focus();Dispatcher.UIThread.RunJobs();Check(studio.State.ActiveSide==BookSide.Revision&&studio.State.Editor==EditorView.Split&&!revision.IsReadOnly);
    studio.ActivatePdfSource();Check(studio.DocumentStatus.Text!.Contains("PDF")&&studio.Commands["view-code"].All(c=>!c.IsVisible));
    Check(buffer.Modified&&buffer.Draft==draft&&revision.SelectionLength==7&&revision.CaretOffset==19&&originalBytes.All(r=>studio.Session.Project.Before.Resources[r.Key].SequenceEqual(r.Value))&&pdf.SequenceEqual(studio.Session.Project.PdfBytes));
    Pump(studio.ExecuteAsync("two-way"));Check(((Grid)studio.EditorHost.Content!).ColumnDefinitions.Count==3&&studio.State.ViewFor(BookSide.Original,"original.html").Editor==EditorView.Code&&studio.State.ViewFor(BookSide.Revision,"book.xhtml").Editor==EditorView.Split);
    Check(ReferenceEquals(buffer,studio.Session.Open(BookSide.Revision,"book.xhtml"))&&buffer.Draft==draft&&studio.State.ViewFor(BookSide.Revision,"book.xhtml").SplitRatio==ratio);
    studio.CloseTestSession();
});

Test("Heading ID and printed-page navigation reveals spine and auxiliary resources in every book view", () =>
{
    var book=Task.Run(async()=>
    {
        var value=NavigationBook();await value.ReplaceDocumentSourceAsync("nav.xhtml","<html xmlns='http://www.w3.org/1999/xhtml'><head><title>Appendix</title></head><body><h1 id='aux-heading'>Appendix</h1><p id='aux-text'><span role='doc-pagebreak' aria-label='iv'></span>First text. <span role='doc-pagebreak' aria-label='ix'></span>Later text.</p></body></html>");return value;
    }).GetAwaiter().GetResult();
    var bytes=book.Resources.ToDictionary(r=>r.Key,r=>r.Value.ToArray());var studio=new StudioWindow("edit",false);studio.Show();Pump(studio.LoadBookAsync(BookSide.Revision,book));
    foreach(var editor in new[]{"view-design","view-code","view-split"})foreach(var scope in new[]{"current-html","entire-epub"})foreach(var flow in new[]{"pages","continuous"})
    {
        foreach(var document in book.AllDocuments)studio.State.ViewFor(BookSide.Revision,document.Path).Editor=editor=="view-code"?EditorView.Code:editor=="view-split"?EditorView.Split:EditorView.Design;
        studio.ActivateBookSource(BookSide.Revision,"book.xhtml");Pump(studio.ExecuteAsync(editor));Pump(studio.ExecuteAsync(scope));
        if(editor!="view-code")Pump(studio.ExecuteAsync(flow));
        foreach(var target in new[]{"aux-heading","aux-text","page","target-heading"})
        {
            var tree=studio.FindControl<TreeView>("StudioBookTree")!;tree.SelectedItem=null;
            tree.SelectedItem=TreeNodes(tree).Single(n=>n.Tag is ExplorerHeading heading&&(target=="page"?heading.Label=="EPUB page ix":heading.Location.ElementId==target));
            Dispatcher.UIThread.RunJobs();studio.UpdateLayout();PumpPosition(studio);
            var path=target=="target-heading"?"second.xhtml":"nav.xhtml";
            Check(studio.State.ActivePath==path&&studio.State.Scope==(scope=="entire-epub"?BookViewScope.EntireEpub:BookViewScope.CurrentHtml)&&studio.State.Editor==(editor=="view-code"?EditorView.Code:editor=="view-split"?EditorView.Split:EditorView.Design),$"{editor}/{scope}/{flow}/{target}: {studio.GlobalStatus.Text}");
            if(target=="page")Check(studio.PositionStatus.Text!.Contains("EPUB p. ix")&&studio.PositionStatus.Text.Contains("¶2"),studio.PositionStatus.Text!);
            if(editor!="view-code")
            {
                var block=studio.EditorHost.GetVisualDescendants().OfType<Grid>().First(c=>c.Tag is DocumentLocation {Side:BookSide.Revision} location&&location.Path==path&&((target=="page"||target=="aux-text")?location.ElementId=="aux-text":location.ElementId==target));
                var scroll=block.GetVisualAncestors().OfType<ScrollViewer>().First();var y=block.TranslatePoint(default,scroll)!.Value.Y;
                Check(y>=-2&&y<scroll.Bounds.Height,$"Hidden target {target}: {y} / {scroll.Bounds.Height}");
            }
        }
    }
    Check(!studio.Session.HasDrafts&&bytes.All(r=>book.Resources[r.Key].SequenceEqual(r.Value)));studio.CloseTestSession();
});

Test("Explicit auxiliary navigation survives scope and project changes then yields to real wheel scrolling", () =>
{
    var studio=new StudioWindow("edit",false);studio.Show();var book=NavigationBook();Pump(studio.LoadBookAsync(BookSide.Revision,book));
    foreach(var document in book.AllDocuments)studio.State.ViewFor(BookSide.Revision,document.Path).Editor=EditorView.Code;
    Pump(studio.ExecuteAsync("view-code"));Pump(studio.ExecuteAsync("entire-epub"));
    var tree=studio.FindControl<TreeView>("StudioBookTree")!;tree.SelectedItem=TreeNodes(tree).Single(n=>n.Tag is ExplorerHeading {Location:{Path:"nav.xhtml",ElementId:"toc-heading"}});Dispatcher.UIThread.RunJobs();PumpPosition(studio);
    Check(studio.State.ActivePath=="nav.xhtml"&&!studio.PositionStatus.Text!.Contains("Reading"),studio.PositionStatus.Text!);
    Pump(studio.ExecuteAsync("current-html"));Check(studio.State.ActivePath=="nav.xhtml");Pump(studio.ExecuteAsync("entire-epub"));
    var path=Path.Combine(temp,"auxiliary-navigation.bookproof");Pump(studio.SaveProjectToAsync(path));Pump(studio.LoadProjectLiveAsync(path));studio.UpdateLayout();
    Check(studio.State.Scope==BookViewScope.EntireEpub&&studio.State.ActivePath=="nav.xhtml"&&studio.CodeEditors.ContainsKey("Revision:nav.xhtml"));
    var auxiliary=studio.CodeEditors["Revision:nav.xhtml"];var point=auxiliary.TranslatePoint(new Point(20,Math.Min(20,auxiliary.Bounds.Height/2)),studio)!.Value;
    studio.MouseWheel(point,new Vector(0,20),RawInputModifiers.None);Dispatcher.UIThread.RunJobs();studio.UpdateLayout();PumpPosition(studio);
    Check(studio.PositionStatus.Text!.Contains("Reading")&&studio.State.ReadingResources[BookSide.Revision]!="nav.xhtml",studio.PositionStatus.Text!);
    var reading=studio.State.ReadingResources[BookSide.Revision];Pump(studio.ExecuteAsync("current-html"));Check(studio.State.ActivePath==reading&&!studio.Session.HasDrafts);
    studio.CloseTestSession();
});

Test("Whole-book source selection and invalid typing remain inside one explained resource boundary", () =>
{
    var studio=new StudioWindow("edit",false);studio.Show();Pump(studio.LoadBookAsync(BookSide.Revision,NavigationBook()));Pump(studio.ExecuteAsync("view-code"));Pump(studio.ExecuteAsync("entire-epub"));
    var first=studio.CodeEditors["Revision:book.xhtml"];var second=studio.CodeEditors["Revision:second.xhtml"];var preserved=second.Text;
    first.TextArea.Focus();studio.KeyPress(Key.A,RawInputModifiers.Control,PhysicalKey.A,"a");studio.KeyRelease(Key.A,RawInputModifiers.Control,PhysicalKey.A,"a");Dispatcher.UIThread.RunJobs();
    Check(first.SelectionLength==first.Text.Length&&second.SelectionLength==0);
    var boundaries=studio.EditorHost.GetVisualDescendants().OfType<TextBlock>().Where(t=>Avalonia.Automation.AutomationProperties.GetName(t)?.Contains("resource boundary:")==true).ToArray();
    Check(boundaries.Length==2&&boundaries.All(t=>Avalonia.Automation.AutomationProperties.GetHelpText(t)!.Contains("not available here")));
    first.Text="<html";Pump(studio.ExecuteAsync("view-split"));
    Check(studio.Session.Open(BookSide.Revision,"book.xhtml") is {Draft:"<html",Error:not null}&&studio.Session.Open(BookSide.Revision,"second.xhtml").Draft==preserved);
    Check(studio.Session.Project.After!.GetDocumentSource("book.xhtml")!="<html"&&studio.Session.Project.After.GetDocumentSource("second.xhtml")==preserved);
    studio.CloseTestSession();
});

Test("Split immediately labels invalid and updating previews without letting stale Design overwrite Code", () =>
{
    var studio=new StudioWindow("edit",false);studio.Show();Pump(studio.LoadBookAsync(BookSide.Revision,NavigationBook()));Pump(studio.ExecuteAsync("view-split"));
    var source=studio.CodeEditors["Revision:book.xhtml"];var original=source.Text;var buffer=studio.Session.Open(BookSide.Revision,"book.xhtml");
    var stale=studio.EditorHost.GetVisualDescendants().OfType<TextBox>().First(t=>t.Text?.Contains("judgement of taste")==true);
    source.Text="<html";var label=studio.EditorHost.GetVisualDescendants().OfType<TextBlock>().Single(t=>t.Classes.Contains("studio-preview-state"));
    Check(label.IsVisible&&label.Text!.Contains("last valid XHTML")&&label.Text.Contains("book.xhtml"));
    stale.Text="Attempt from an old Design editor";Dispatcher.UIThread.RunJobs();Check(buffer.Draft=="<html"&&stale.IsReadOnly);
    WaitForUi(()=>!stale.GetVisualAncestors().Contains(studio));Check(buffer.Error!=null&&buffer.Draft=="<html"&&label.IsVisible);
    source.Text=original.Replace("OCR error","Recovered source");Check(label.IsVisible&&label.Text=="Updating Design preview…");
    WaitForUi(()=>!label.IsVisible);Check(!label.IsVisible&&buffer.Error==null&&buffer.Draft.Contains("Recovered source")&&studio.Session.Project.After!.GetDocumentSource("book.xhtml")==original);
    Check(studio.EditorHost.GetVisualDescendants().OfType<TextBox>().Any(t=>t.Text?.Contains("Recovered source")==true));
    studio.CloseTestSession();
});

Test("Document view dialog validates margins and resets its working copy", () =>
{
    var paper=new DocumentPresentation {Width=960,Left=40,FitToPane=false};var dialog=new PresentationDialog(paper,1.5);dialog.Show();Dispatcher.UIThread.RunJobs();
    dialog.FindControl<NumericUpDown>("PresentationLeft")!.Value=500;Dispatcher.UIThread.RunJobs();Check(!dialog.FindControl<Button>("PresentationApply")!.IsEnabled);
    dialog.FindControl<Button>("PresentationReset")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Dispatcher.UIThread.RunJobs();
    Check(dialog.FindControl<NumericUpDown>("PresentationWidth")!.Value==740&&dialog.FindControl<NumericUpDown>("PresentationZoom")!.Value==100&&dialog.FindControl<CheckBox>("PresentationFit")!.IsChecked==true);
    Check(paper.Width==960&&paper.Left==40&&!paper.FitToPane);
    if(Environment.GetEnvironmentVariable("BOOKPROOF_CAPTURE_DIR") is {Length:>0} captures)
    {Directory.CreateDirectory(captures);dialog.UpdateLayout();dialog.CaptureRenderedFrame()?.Save(Path.Combine(captures,"document-view-preferences.png"),Avalonia.Media.Imaging.PngBitmapEncoderOptions.Default);}
    dialog.Close();
});
Test("Document view preferences reflow one source preserve drafts and reset independently of PDF", () =>
{
    var studio=(StudioWindow)BookProof.App.App.CreateMainWindow(["--demo"]);studio.Show();Dispatcher.UIThread.RunJobs();Pump(studio.StartupTask);Pump(studio.ExecuteAsync("three-way"));Pump(studio.ExecuteAsync("sync-manual"));
    studio.ActivateBookSource(BookSide.Revision,"book.xhtml");Pump(studio.ExecuteAsync("view-split"));
    var buffer=studio.Session.Open(BookSide.Revision,"book.xhtml");studio.Session.UpdateDraft(buffer,buffer.Draft.Replace("OCR error","Geometry draft"));var draft=buffer.Draft;
    var original=studio.Session.Project.Before!.Resources.ToDictionary(r=>r.Key,r=>r.Value.ToArray());var pdf=studio.Session.Project.PdfBytes!.ToArray();var page=studio.Session.Project.PdfPage;
    studio.PresentationDialogOverride=(paper,zoom)=>Task.FromResult<PresentationChoice?>(new(new() {Width=960,Height=1200,Top=40,Bottom=50,Left=60,Right=70,FitToPane=false},1.4));
    Pump(studio.ExecuteAsync("document-view-preferences"));studio.UpdateLayout();
    var flow=studio.EditorHost.GetVisualDescendants().OfType<DocumentFlowPanel>().Single(f=>f.Children.Any(c=>c.Tag is DocumentLocation {Side:BookSide.Revision}));
    Check(flow.Presentation is {Width:960,FitToPane:false}&&Math.Abs(flow.FirstTextBounds.Width-830)<2&&flow.Bounds.Width>=960);
    Check(studio.State.PresentationFor(BookSide.Original).Width==740&&studio.State.ViewFor(BookSide.Revision,"book.xhtml").Zoom==1.4&&buffer.Modified&&buffer.Draft==draft);
    Pump(studio.ExecuteAsync("continuous"));Check(studio.State.PresentationFor(BookSide.Revision).Left==60);
    var path=Path.Combine(temp,"document-geometry.bookproof");Pump(studio.SaveProjectToAsync(path));Pump(studio.LoadProjectLiveAsync(path));
    Check(studio.State.PresentationFor(BookSide.Revision) is {Width:960,Bottom:50,FitToPane:false});
    studio.ActivateBookSource(BookSide.Revision,"book.xhtml");Pump(studio.ExecuteAsync("reset-document-view"));Check(studio.State.PresentationFor(BookSide.Revision) is {Width:740,Left:25,FitToPane:true}&&studio.State.ViewFor(BookSide.Revision,"book.xhtml").Zoom==1);
    Check(original.All(r=>studio.Session.Project.Before!.Resources[r.Key].SequenceEqual(r.Value))&&pdf.SequenceEqual(studio.Session.Project.PdfBytes)&&studio.Session.Project.PdfPage==page);
    studio.ActivatePdfSource();Check(studio.SearchCommandsFor("Document view preferences").Single().DisabledReason!=null);studio.CloseTestSession();
});

Test("Stacked Split resizes vertically and persists Code appearance without changing the shared draft", () =>
{
    var studio=new StudioWindow("edit",false);studio.Show();Pump(studio.LoadBookAsync(BookSide.Revision,NavigationBook()));Pump(studio.ExecuteAsync("view-split"));
    var code=studio.CodeEditors["Revision:book.xhtml"];code.Text=code.Text.Replace("OCR error","Stacked draft");code.Select(12,7);code.CaretOffset=19;
    var buffer=studio.Session.Open(BookSide.Revision,"book.xhtml");var draft=buffer.Draft;
    studio.SourceViewDialogOverride=current=>Task.FromResult<SourceViewChoice?>(new(19,1.25,true));Pump(studio.ExecuteAsync("source-view-preferences"));studio.UpdateLayout();
    code=studio.CodeEditors["Revision:book.xhtml"];Check(Math.Abs(code.FontSize-23.75)<.01&&code.SelectionLength==7&&code.CaretOffset==19&&buffer.Draft==draft&&buffer.Modified);
    var split=studio.EditorHost.GetVisualDescendants().OfType<Grid>().Single(g=>g.Classes.Contains("studio-linked-split"));var divider=split.Children.OfType<GridSplitter>().Single();
    Check(split.RowDefinitions.Count==3&&divider.ResizeDirection==GridResizeDirection.Rows&&studio.State.ViewFor(BookSide.Revision,"book.xhtml").Zoom==1);
    var height=split.RowDefinitions[0].ActualHeight;divider.Focus();studio.KeyPress(Key.Down,RawInputModifiers.None,PhysicalKey.ArrowDown,null);studio.KeyRelease(Key.Down,RawInputModifiers.None,PhysicalKey.ArrowDown,null);Dispatcher.UIThread.RunJobs();studio.UpdateLayout();
    Check(split.RowDefinitions[0].ActualHeight>height+8&&studio.State.ViewFor(BookSide.Revision,"book.xhtml").SplitRatio>.5);
    var path=Path.Combine(temp,"stacked-code.bookproof");Pump(studio.SaveProjectToAsync(path));Pump(studio.LoadProjectLiveAsync(path));
    Check(studio.State.StackedSplits[BookSide.Revision]&&studio.State.ViewFor(BookSide.Revision,"book.xhtml") is {SourceFontSize:19,SourceZoom:1.25}&&studio.EditorHost.GetVisualDescendants().OfType<Grid>().Single(g=>g.Classes.Contains("studio-linked-split")).RowDefinitions.Count==3);
    studio.SourceViewDialogOverride=current=>Task.FromResult<SourceViewChoice?>(new(13,1,false));Pump(studio.ExecuteAsync("source-view-preferences"));Check(studio.EditorHost.GetVisualDescendants().OfType<Grid>().Single(g=>g.Classes.Contains("studio-linked-split")).ColumnDefinitions.Count==3);
    studio.CloseTestSession();
});

Test("File grouping and review filters retain a visible change and search full resource paths", () =>
{
    var original=NavigationBook();var revision=Task.Run(async()=>
    {var book=NavigationBook();await book.ReplaceDocumentSourceAsync("book.xhtml",book.GetDocumentSource("book.xhtml").Replace("OCR error","OCR mistake"));await book.ReplaceDocumentSourceAsync("second.xhtml",book.GetDocumentSource("second.xhtml").Replace("Paragraph 20:","Paragraph twenty:"));return book;}).GetAwaiter().GetResult();
    var bytes=original.Resources.ToDictionary(r=>r.Key,r=>r.Value.ToArray());var studio=new StudioWindow("compare",false);studio.Show();Pump(studio.LoadBookAsync(BookSide.Original,original));Pump(studio.LoadBookAsync(BookSide.Revision,revision));Pump(studio.ExecuteAsync("sync-manual"));Pump(studio.ExecuteAsync("view-code"));
    var list=studio.FindControl<ListBox>("StudioChanges")!;Check(list.ItemCount==2);list.SelectedIndex=1;Dispatcher.UIThread.RunJobs();Pump(studio.SelectedChangeTask);var selected=(TextChange)list.SelectedItem!;
    var editor=studio.CodeEditors["Revision:second.xhtml"];Pump(studio.ExecuteAsync("group-changes-file"));studio.UpdateLayout();
    Check(((TextChange)list.SelectedItem!).Fingerprint==selected.Fingerprint&&ReferenceEquals(editor,studio.CodeEditors["Revision:second.xhtml"]));
    Check(studio.Commands["group-changes-file"].OfType<MenuItem>().Single().IsChecked&&studio.LeftHost.GetVisualDescendants().OfType<TextBlock>().Count(t=>t.Classes.Contains("studio-change-group"))==2);
    var search=studio.FindControl<TextBox>("StudioChangeSearch")!;search.Text="second.xhtml";Dispatcher.UIThread.RunJobs();Check(list.ItemCount==1&&((TextChange)list.SelectedItem!).Fingerprint==selected.Fingerprint);
    search.Text="";Dispatcher.UIThread.RunJobs();Pump(studio.ExecuteAsync("reviewed"));
    studio.FindControl<ComboBox>("StudioReviewFilter")!.SelectedIndex=2;Dispatcher.UIThread.RunJobs();Check(list.ItemCount==1&&((TextChange)list.SelectedItem!).Fingerprint==selected.Fingerprint);
    studio.FindControl<ComboBox>("StudioReviewFilter")!.SelectedIndex=1;Dispatcher.UIThread.RunJobs();Check(list.ItemCount==1&&((TextChange)list.SelectedItem!).Fingerprint!=selected.Fingerprint);
    studio.FindControl<ComboBox>("StudioReviewFilter")!.SelectedIndex=0;Dispatcher.UIThread.RunJobs();Check(list.ItemCount==2);
    var path=Path.Combine(temp,"grouped-review.bookproof");Pump(studio.SaveProjectToAsync(path));Pump(studio.LoadProjectLiveAsync(path));Check(studio.State.GroupChangesByFile&&bytes.All(r=>studio.Session.Project.Before!.Resources[r.Key].SequenceEqual(r.Value))&&!studio.Session.HasDrafts);
    studio.CloseTestSession();
});

Test("Comparison update retains the original change anchor marks pending drafts and clears resolved selection", () =>
{
    var original=NavigationBook();var revision=Task.Run(async()=>{var book=NavigationBook();await book.ReplaceDocumentSourceAsync("book.xhtml",book.GetDocumentSource("book.xhtml").Replace("OCR error","OCR mistake"));await book.ReplaceDocumentSourceAsync("second.xhtml",book.GetDocumentSource("second.xhtml").Replace("Paragraph 20:","Paragraph twenty:"));return book;}).GetAwaiter().GetResult();
    var bytes=original.Resources.ToDictionary(r=>r.Key,r=>r.Value.ToArray());var studio=new StudioWindow("compare",false);studio.Show();Pump(studio.LoadBookAsync(BookSide.Original,original));Pump(studio.LoadBookAsync(BookSide.Revision,revision));Pump(studio.ExecuteAsync("sync-manual"));Pump(studio.ExecuteAsync("view-code"));
    var list=studio.FindControl<ListBox>("StudioChanges")!;list.SelectedIndex=1;Dispatcher.UIThread.RunJobs();Pump(studio.SelectedChangeTask);var selected=(TextChange)list.SelectedItem!;Pump(studio.ExecuteAsync("reviewed"));
    var buffer=studio.Session.Open(BookSide.Revision,"second.xhtml");studio.Session.UpdateDraft(buffer,buffer.Draft.Replace("Paragraph twenty:","Paragraph thirty:"));
    Check(studio.FindControl<TextBlock>("StudioChangeCount")!.Text!.Contains("drafts pending")&&((TextChange)list.SelectedItem!).Fingerprint==selected.Fingerprint);
    Pump(studio.ExecuteAsync("apply-drafts"));var retained=(TextChange)list.SelectedItem!;Check(retained.BeforeStart==selected.BeforeStart&&retained.BeforeText==selected.BeforeText&&retained.Fingerprint!=selected.Fingerprint&&!studio.Session.Project.Reviewed.Contains(retained.Fingerprint));
    Check(!studio.FindControl<TextBlock>("StudioChangeCount")!.Text!.Contains("drafts pending"));
    buffer=studio.Session.Open(BookSide.Revision,"second.xhtml");studio.Session.UpdateDraft(buffer,buffer.Draft.Replace("Paragraph thirty:","Paragraph 20:"));Pump(studio.ExecuteAsync("apply-drafts"));
    Check(list.ItemCount==1&&list.SelectedItem==null&&studio.FindControl<TextBlock>("StudioCorrectionCaption")!.Text=="No selected change",studio.GlobalStatus.Text!);
    Check(bytes.All(r=>studio.Session.Project.Before!.Resources[r.Key].SequenceEqual(r.Value)));studio.CloseTestSession();
});

Test("PDF reference rectangles require explicit coordinates follow zoom and never imply verification", () =>
{
    var studio=(StudioWindow)BookProof.App.App.CreateMainWindow(["--demo"]);studio.Show();Dispatcher.UIThread.RunJobs();Pump(studio.StartupTask);Pump(studio.ExecuteAsync("three-way"));Pump(studio.ExecuteAsync("sync-manual"));studio.UpdateLayout();
    var bytes=studio.Session.Project.PdfBytes!.ToArray();var reviewed=studio.Session.Project.Reviewed.ToArray();var image=studio.EditorHost.GetVisualDescendants().OfType<PdfReferenceImage>().Single();
    Check(image.Region==null&&studio.Session.Project.PdfRegions.Count==0);
    studio.PdfRegionDialogOverride=current=>Task.FromResult<PdfReferenceRegion?>(current with {X=.2,Y=.3,Width=.25,Height=.2});Pump(studio.ExecuteAsync("pdf-reference-region"));studio.UpdateLayout();
    var region=image.Region!;Check(region is {X:.2,Y:.3,Width:.25,Height:.2}&&Math.Abs(image.RegionBounds.Width-image.Bounds.Width*.25)<.01&&reviewed.SequenceEqual(studio.Session.Project.Reviewed));
    studio.ZoomSlider.Value=200;Dispatcher.UIThread.RunJobs();studio.UpdateLayout();Check(image.Region==region&&Math.Abs(image.RegionBounds.Y-image.Bounds.Height*.3)<.01);
    Pump(studio.ExecuteAsync("pdf-fit"));studio.UpdateLayout();
    if(Environment.GetEnvironmentVariable("BOOKPROOF_CAPTURE_DIR") is {Length:>0} captures)
    {Directory.CreateDirectory(captures);studio.CaptureRenderedFrame()?.Save(Path.Combine(captures,"pdf-reference-rectangle.png"),Avalonia.Media.Imaging.PngBitmapEncoderOptions.Default);}
    Pump(studio.ExecuteAsync("pdf-next"));Check(image.Region==null);Pump(studio.ExecuteAsync("pdf-previous"));Check(image.Region==region);
    var path=Path.Combine(temp,"pdf-regions.bookproof");Pump(studio.SaveProjectToAsync(path));Pump(studio.LoadProjectLiveAsync(path));
    image=studio.EditorHost.GetVisualDescendants().OfType<PdfReferenceImage>().Single();Check(image.Region==region&&studio.Session.Project.Reviewed.SequenceEqual(reviewed));
    Pump(studio.ExecuteAsync("pdf-clear-region"));Check(image.Region==null);
    var foreignHash=(region.SourceHash[0]=='A'?"B":"A")+region.SourceHash[1..];studio.Session.Project.PdfRegions.Add(region with {SourceHash=foreignHash});Pump(studio.RefreshLiveAsync());
    image=studio.EditorHost.GetVisualDescendants().OfType<PdfReferenceImage>().Single();Check(image.Region==null);studio.Session.Project.PdfRegions.Clear();
    studio.PdfRegionDialogOverride=current=>Task.FromResult<PdfReferenceRegion?>(current with {X=.9,Width=.5});Pump(studio.ExecuteAsync("pdf-reference-region"));Check(image.Region==null&&studio.Session.Project.PdfRegions.Count==0);
    studio.PdfRegionDialogOverride=current=>Task.FromResult<PdfReferenceRegion?>(current);Pump(studio.ExecuteAsync("pdf-reference-region"));Check(image.Region!=null);
    Pump(studio.LoadLivePdfAsync(bytes.ToArray(),"replacement.pdf"));Check(studio.Session.Project.PdfRegions.Count==0&&bytes.SequenceEqual(studio.Session.Project.PdfBytes));studio.CloseTestSession();
});

Test("PDF region dialog rejects empty and out-of-page coordinates", () =>
{
    var dialog=new PdfRegionDialog(new(new string('A',64),1,.1,.1,.2,.2),3);dialog.Show();Dispatcher.UIThread.RunJobs();
    Check(dialog.FindControl<Button>("RegionApply")!.IsEnabled);dialog.FindControl<NumericUpDown>("RegionX")!.Value=95;Dispatcher.UIThread.RunJobs();Check(!dialog.FindControl<Button>("RegionApply")!.IsEnabled);
    dialog.FindControl<NumericUpDown>("RegionX")!.Value=10;dialog.FindControl<NumericUpDown>("RegionWidth")!.Value=0;Dispatcher.UIThread.RunJobs();Check(!dialog.FindControl<Button>("RegionApply")!.IsEnabled);dialog.Close();
});

Test("PDF verification is an explicit page-bound user action independent of Reviewed and survives project reopen", () =>
{
    var studio=(StudioWindow)BookProof.App.App.CreateMainWindow(["--demo"]);studio.Show();Dispatcher.UIThread.RunJobs();Pump(studio.StartupTask);Pump(studio.ExecuteAsync("three-way"));Pump(studio.ExecuteAsync("sync-manual"));
    var pdf=studio.Session.Project.PdfBytes!.ToArray();var reviewed=studio.Session.Project.Reviewed.ToArray();Check(studio.CurrentPdfVerification()==null&&studio.Session.Project.PdfVerifications.Count==0);
    Pump(studio.ExecuteAsync("verify-pdf"));var proof=studio.CurrentPdfVerification();Check(proof!=null&&proof.Page==studio.Session.Project.PdfPage&&reviewed.SequenceEqual(studio.Session.Project.Reviewed));
    Check(studio.FindControl<TextBlock>("StudioSelectedChangeDetails")!.Text!.Contains("Manually verified against PDF page"));
    Pump(studio.ExecuteAsync("pdf-next"));Check(studio.CurrentPdfVerification()==proof);Pump(studio.ExecuteAsync("verify-pdf"));Check(studio.CurrentPdfVerification()==null&&studio.Session.Project.PdfVerifications.Count==0);
    Pump(studio.ExecuteAsync("verify-pdf"));Check(studio.CurrentPdfVerification()==null&&studio.GlobalStatus.Text!.Contains("resolved physical PDF page"));
    Pump(studio.ExecuteAsync("pdf-previous"));Pump(studio.ExecuteAsync("verify-pdf"));proof=studio.CurrentPdfVerification();Check(proof!=null);
    var path=Path.Combine(temp,"pdf-verification.bookproof");Pump(studio.SaveProjectToAsync(path));Pump(studio.LoadProjectLiveAsync(path));Check(studio.CurrentPdfVerification()==proof&&studio.FindControl<TextBlock>("StudioSelectedChangeDetails")!.Text!.Contains("Manually verified"));
    Pump(studio.LoadLivePdfAsync(pdf.ToArray(),"replacement.pdf"));Check(studio.Session.Project.PdfVerifications.Count==0&&studio.CurrentPdfVerification()==null&&pdf.SequenceEqual(studio.Session.Project.PdfBytes)&&reviewed.SequenceEqual(studio.Session.Project.Reviewed));studio.CloseTestSession();
});

Test("PDF verification becomes stale after moved edited recalibrated or reselected-region change context", () =>
{
    var studio=(StudioWindow)BookProof.App.App.CreateMainWindow(["--demo"]);studio.Show();Dispatcher.UIThread.RunJobs();Pump(studio.StartupTask);Pump(studio.ExecuteAsync("three-way"));Pump(studio.ExecuteAsync("sync-manual"));Pump(studio.ExecuteAsync("view-code"));
    Pump(studio.ExecuteAsync("verify-pdf"));var proof=studio.CurrentPdfVerification()!;var original=studio.Session.Project.Before!.Resources.ToDictionary(r=>r.Key,r=>r.Value.ToArray());
    var buffer=studio.Session.Open(BookSide.Revision,"book.xhtml");studio.Session.UpdateDraft(buffer,buffer.Draft.Replace("The judgement","Additional opening words. The judgement"));Pump(studio.ExecuteAsync("apply-drafts"));
    Check(studio.CurrentPdfVerification()==null&&studio.FindControl<TextBlock>("StudioSelectedChangeDetails")!.Text!.Contains("verification is stale"));
    Check(((TextChange)studio.FindControl<ListBox>("StudioChanges")!.SelectedItem!).Fingerprint==proof.Fingerprint,"An unrelated prefix changed the stable original hunk identity.");
    Pump(studio.ExecuteAsync("verify-pdf"));Check(studio.CurrentPdfVerification()!=null&&studio.Session.Project.PdfVerifications.Count==1);
    studio.FindControl<NumericUpDown>("StudioPdfOffset")!.Value=1;Dispatcher.UIThread.RunJobs();Check(studio.CurrentPdfVerification()==null);studio.FindControl<NumericUpDown>("StudioPdfOffset")!.Value=0;Dispatcher.UIThread.RunJobs();
    studio.PdfRegionDialogOverride=current=>Task.FromResult<PdfReferenceRegion?>(current with {X=.2,Y=.2,Width=.3,Height=.3});Pump(studio.ExecuteAsync("pdf-reference-region"));Check(studio.CurrentPdfVerification()==null);
    Pump(studio.ExecuteAsync("verify-pdf"));Check(studio.CurrentPdfVerification()?.Region!=null);
    studio.ActivateBookSource(BookSide.Revision,"book.xhtml");buffer=studio.Session.Open(BookSide.Revision,"book.xhtml");studio.Session.UpdateDraft(buffer,buffer.Draft.Replace("OCR error","OCR mistake"));Pump(studio.ExecuteAsync("apply-drafts"));
    Check(studio.CurrentPdfVerification()==null&&studio.FindControl<TextBlock>("StudioSelectedChangeDetails")!.Text!.Contains("verification is stale"));
    var selected=((TextChange)studio.FindControl<ListBox>("StudioChanges")!.SelectedItem!).Fingerprint;var path=Path.Combine(temp,"stale-pdf-verification.bookproof");Pump(studio.SaveProjectToAsync(path));Pump(studio.LoadProjectLiveAsync(path));
    var list=studio.FindControl<ListBox>("StudioChanges")!;list.SelectedItem=list.Items.OfType<TextChange>().Single(c=>c.Fingerprint==selected);Dispatcher.UIThread.RunJobs();Pump(studio.SelectedChangeTask);
    Check(studio.CurrentPdfVerification()==null&&original.All(r=>studio.Session.Project.Before!.Resources[r.Key].SequenceEqual(r.Value))&&studio.Session.Project.Reviewed.Count==0);studio.CloseTestSession();
});

Test("Format source is one native undoable draft edit and never applies other resources", () =>
{
    var studio=new StudioWindow("edit",false);studio.Show();var book=NavigationBook();Pump(studio.LoadBookAsync(BookSide.Revision,book));Pump(studio.ExecuteAsync("view-code"));
    var editor=studio.CodeEditors["Revision:book.xhtml"];var source=editor.Text;var caret=source.IndexOf("judgement",StringComparison.Ordinal);editor.Select(caret,9);editor.CaretOffset=caret+9;
    var other=studio.Session.Open(BookSide.Revision,"second.xhtml");studio.Session.UpdateDraft(other,other.Draft+"<!-- unrelated draft -->");var preserved=other.Draft;
    Pump(studio.ExecuteAsync("format-source"));Check(editor.Text!=source&&editor.SelectedText=="judgement"&&studio.Session.Open(BookSide.Revision,"book.xhtml").Modified&&book.GetDocumentSource("book.xhtml")==source&&other.Draft==preserved);
    editor.TextArea.Focus();studio.KeyPress(Key.Z,RawInputModifiers.Control,PhysicalKey.Z,"z");studio.KeyRelease(Key.Z,RawInputModifiers.Control,PhysicalKey.Z,"z");Dispatcher.UIThread.RunJobs();
    Check(editor.Text==source&&!studio.Session.Open(BookSide.Revision,"book.xhtml").Modified&&other.Draft==preserved);
    editor.Text="<html";Pump(studio.ExecuteAsync("format-source"));Check(editor.Text=="<html"&&studio.GlobalStatus.Text!.Contains("invalid"));studio.CloseTestSession();
});

Test("Clean HTML requires an exact preview and preserves cancellation concurrent drafts and native Undo", () =>
{
    var studio=new StudioWindow("edit",false);studio.Show();var book=NavigationBook();Pump(studio.LoadBookAsync(BookSide.Original,NavigationBook()));Pump(studio.LoadBookAsync(BookSide.Revision,book));Pump(studio.ExecuteAsync("view-code"));
    var editor=studio.CodeEditors["Revision:book.xhtml"];editor.Text=editor.Text.Replace("judgement","<b class='x x'>judgement</b>");var source=editor.Text;var buffer=studio.Session.Open(BookSide.Revision,"book.xhtml");
    editor.Select(source.IndexOf("judgement",StringComparison.Ordinal),9);editor.CaretOffset=editor.SelectionStart+9;
    var other=studio.Session.Open(BookSide.Revision,"second.xhtml");studio.Session.UpdateDraft(other,other.Draft+"<!-- unrelated -->");var preserved=other.Draft;
    var dialog=new SourceCleanupDialog(source);dialog.Width=680;dialog.Show(studio);dialog.UpdateLayout();
    var boxes=dialog.GetVisualDescendants().OfType<TextBox>().Where(b=>b.IsReadOnly).ToArray();Check(boxes.Length==2&&boxes.All(b=>b.Text==source));
    dialog.GetVisualDescendants().OfType<CheckBox>().Single(b=>b.Content?.ToString()!.StartsWith("Convert b/i")==true).IsChecked=true;Dispatcher.UIThread.RunJobs();
    Check(boxes.Any(b=>b.Text!.Contains("<strong"))&&buffer.Draft==source);dialog.Close();
    studio.CleanupDialogOverride=_=>Task.FromResult<SourceCleanupPreview?>(null);Pump(studio.ExecuteAsync("clean-html"));Check(editor.Text==source);
    studio.CleanupDialogOverride=value=>Task.FromResult<SourceCleanupPreview?>(SourceCleanup.Preview(value,new(true,true,true)));Pump(studio.ExecuteAsync("clean-html"));
    Check(editor.Text.Contains("<strong class='x'>judgement</strong>")&&editor.SelectedText=="judgement"&&other.Draft==preserved&&!book.GetDocumentSource("book.xhtml").Contains("<strong"));
    editor.TextArea.Focus();studio.KeyPress(Key.Z,RawInputModifiers.Control,PhysicalKey.Z,"z");studio.KeyRelease(Key.Z,RawInputModifiers.Control,PhysicalKey.Z,"z");Dispatcher.UIThread.RunJobs();Check(editor.Text==source);
    studio.CleanupDialogOverride=value=>{studio.Session.UpdateDraft(buffer,value+"<!-- newer -->");return Task.FromResult<SourceCleanupPreview?>(SourceCleanup.Preview(value,new(true,true,true)));};Pump(studio.ExecuteAsync("clean-html"));Check(buffer.Draft.EndsWith("<!-- newer -->")&&studio.GlobalStatus.Text!.Contains("changed while"));
    editor.Text="<html";Pump(studio.ExecuteAsync("clean-html"));Check(buffer.Draft=="<html"&&studio.GlobalStatus.Text!.Contains("invalid"));
    studio.ActivateBookSource(BookSide.Original,"book.xhtml");Check(studio.SearchCommandsFor("Clean HTML").Single().DisabledReason!=null);studio.CloseTestSession();
});

Test("Source structural commands retain reverse selections native Undo and unrelated drafts", () =>
{
    var studio=new StudioWindow("edit",false);studio.Show();var book=NavigationBook();Pump(studio.LoadBookAsync(BookSide.Original,NavigationBook()));Pump(studio.LoadBookAsync(BookSide.Revision,book));Pump(studio.ExecuteAsync("view-code"));
    var editor=studio.CodeEditors["Revision:book.xhtml"];var source=editor.Text;var start=source.IndexOf("judgement",StringComparison.Ordinal);editor.TextArea.Selection=AvaloniaEdit.Editing.Selection.Create(editor.TextArea,start+9,start);editor.CaretOffset=start;
    var other=studio.Session.Open(BookSide.Revision,"second.xhtml");studio.Session.UpdateDraft(other,other.Draft+"<!-- unrelated -->");var preserved=other.Draft;
    studio.SourceTagDialogOverride=_=>Task.FromResult<string?>("em");Pump(studio.ExecuteAsync("source-wrap"));Check(editor.SelectedText=="judgement"&&editor.CaretOffset==editor.SelectionStart&&editor.Text.Contains("<em>judgement</em>"));
    studio.SourceTagDialogOverride=_=>Task.FromResult<string?>("strong");Pump(studio.ExecuteAsync("source-rename"));Check(editor.Text.Contains("<strong>judgement</strong>")&&editor.SelectedText=="judgement");
    Pump(studio.ExecuteAsync("source-unwrap"));Check(editor.Text==source&&editor.SelectedText=="judgement"&&editor.CaretOffset==start);
    editor.TextArea.Focus();studio.KeyPress(Key.Z,RawInputModifiers.Control,PhysicalKey.Z,"z");studio.KeyRelease(Key.Z,RawInputModifiers.Control,PhysicalKey.Z,"z");Dispatcher.UIThread.RunJobs();Check(editor.Text.Contains("<strong>judgement</strong>")&&other.Draft==preserved&&book.GetDocumentSource("book.xhtml")==source);
    studio.SourceTagDialogOverride=_=>{editor.CaretOffset=0;return Task.FromResult<string?>("em");};var stable=editor.Text;Pump(studio.ExecuteAsync("source-rename"));Check(editor.Text==stable&&studio.GlobalStatus.Text!.Contains("selection changed"));
    editor.Text="<html";Pump(studio.ExecuteAsync("source-unwrap"));Check(editor.Text=="<html"&&studio.GlobalStatus.Text!.Contains("invalid"));
    studio.ActivateBookSource(BookSide.Original,"book.xhtml");Pump(studio.ExecuteAsync("view-code"));Check(studio.SearchCommandsFor("Unwrap containing").Single().DisabledReason!=null);studio.CloseTestSession();
});

Test("Global status retains validation local processing position and zoom independently of messages", () =>
{
    var studio=new StudioWindow("edit",false);studio.Show();var label=studio.FindControl<TextBlock>("StudioValidationStatusText")!;Check(label.Text=="Validation: no revision");
    Pump(studio.LoadBookAsync(BookSide.Revision,NavigationBook()));Pump(studio.ExecuteAsync("view-code"));PumpPosition(studio);Check(label.Text!.Contains("errors")&&label.Text.Contains("warnings"));
    var result=label.Text;studio.GlobalStatus.Text="A transient editing message";Check(label.Text==result&&studio.FindControl<TextBlock>("StudioLocalProcessing")!.Text=="Local processing");
    var buffer=studio.Session.Open(BookSide.Revision,"book.xhtml");var source=buffer.Draft;studio.Session.UpdateDraft(buffer,"<html");Check(label.Text=="Drafts unvalidated"&&Avalonia.Automation.AutomationProperties.GetHelpText(studio.ValidationStatus)!.Contains("1 invalid"));
    studio.ValidationStatus.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Dispatcher.UIThread.RunJobs();Check(studio.FindControl<TabControl>("StudioToolTabs")!.SelectedIndex==1&&buffer.Draft=="<html"&&label.Text=="Drafts unvalidated");
    studio.Session.UpdateDraft(buffer,source);studio.Session.Project.Profile.AllowedElements.Remove("p");studio.Session.Touch();Check(label.Text=="Validation stale");
    Pump(studio.ExecuteAsync("validation"));Check(label.Text!.Contains("errors")&&label.Text.Contains("warnings"));
    studio.Width=980;studio.Height=680;PumpPosition(studio);studio.UpdateLayout();
    var controls=new Control[]{studio.ValidationStatus,studio.GlobalStatus,studio.FindControl<TextBlock>("StudioLocalProcessing")!,studio.PositionStatus,studio.ZoomLabel,studio.ZoomSlider};
    foreach(var control in controls){var point=control.TranslatePoint(default,studio)!.Value;Check(control.Bounds.Width>15&&point.X>=0&&point.X+control.Bounds.Width<=studio.Bounds.Width&&point.Y+control.Bounds.Height<=studio.Bounds.Height,"Status cell clipped: "+control.Name);}
    Check(studio.GlobalStatus.Bounds.Width>40&&studio.PositionStatus.Text!.Length>0&&studio.ZoomSlider.IsEnabled);
    Pump(studio.ExecuteAsync("theme-dark"));Check(label.Text!.Contains("warnings")&&studio.ValidationStatus.IsVisible);Pump(studio.ExecuteAsync("theme-light"));studio.CloseTestSession();
});

Test("All action icons share cached native geometry and recolor live without dark artwork", () =>
{
    using var manifest=System.Text.Json.JsonDocument.Parse(File.ReadAllText(Path.Combine(root,"src/BookProof.App/Assets/Icons/icons.json")));
    var ids=manifest.RootElement.GetProperty("icons").EnumerateArray().Select(i=>i.GetProperty("id").GetString()!).ToArray();Check(ids.Length==92);
    var studio=new StudioWindow("edit",true);var panel=new WrapPanel();var paths=new List<Avalonia.Controls.Shapes.Path>();
    foreach(var id in ids)foreach(var size in new[]{16d,20d,24d})
    {
        var icon=(Viewbox)studio.Glyph(id);icon.Width=icon.Height=size;var path=(Avalonia.Controls.Shapes.Path)icon.Child!;var second=(Avalonia.Controls.Shapes.Path)((Viewbox)studio.Glyph(id)).Child!;
        Check(path.Data is Avalonia.Media.StreamGeometry&&ReferenceEquals(path.Data,second.Data)&&path.Fill==null&&path.StrokeThickness==1.75);paths.Add(path);panel.Children.Add(icon);
    }
    var gallery=new Window {Width=640,Height=480,Content=panel,Classes={"studio"}};StudioAppearance.Apply(AppearancePreference.Light,false);gallery.Show();gallery.UpdateLayout();Dispatcher.UIThread.RunJobs();
    var data=paths.Select(p=>p.Data).ToArray();var light=paths.Select(p=>((Avalonia.Media.ISolidColorBrush)p.Stroke!).Color).ToArray();Check(light.All(c=>c==Avalonia.Media.Color.Parse("#263244")));
    StudioAppearance.Apply(AppearancePreference.Dark,false);Dispatcher.UIThread.RunJobs();gallery.UpdateLayout();Check(paths.Select((p,i)=>ReferenceEquals(p.Data,data[i])&&((Avalonia.Media.ISolidColorBrush)p.Stroke!).Color==Avalonia.Media.Color.Parse("#E4E8EF")).All(v=>v));
    Check(ReferenceEquals(((Avalonia.Controls.Shapes.Path)((Viewbox)studio.Glyph("unknown-icon")).Child!).Data,((Avalonia.Controls.Shapes.Path)((Viewbox)studio.Glyph("document")).Child!).Data));
    gallery.Close();StudioAppearance.Apply(AppearancePreference.Light,false);studio.CloseTestSession();
});

Test("Semantic icon brushes match the shared light dark tokens and disabled command state", () =>
{
    using var tokens=System.Text.Json.JsonDocument.Parse(File.ReadAllText(Path.Combine(root,"src/BookProof.App/Assets/Icons/themes.json")));
    var studio=new StudioWindow("edit",true);var panel=new StackPanel();var paths=new Dictionary<string,Avalonia.Controls.Shapes.Path>();
    foreach(var role in new[]{"normal","muted","selected","success","danger","warning","disabled"})
    {var icon=(Viewbox)studio.Glyph("document",role=="normal"?null:role);paths[role]=(Avalonia.Controls.Shapes.Path)icon.Child!;panel.Children.Add(icon);}
    var button=studio.Cmd("accept","Accept","accept");button.IsEnabled=false;panel.Children.Add(button);var gallery=new Window {Width=300,Height=360,Content=panel,Classes={"studio"}};gallery.Show();
    foreach(var (preference,key) in new[]{(AppearancePreference.Light,"light"),(AppearancePreference.Dark,"dark")})
    {
        StudioAppearance.Apply(preference,false);Dispatcher.UIThread.RunJobs();gallery.UpdateLayout();var theme=tokens.RootElement.GetProperty(key);
        foreach(var (role,path) in paths){var token=role=="normal"?"foreground":role=="selected"?"accent":role;Check(((Avalonia.Media.ISolidColorBrush)path.Stroke!).Color==Avalonia.Media.Color.Parse(theme.GetProperty(token).GetString()!),key+" "+role);}
        var disabled=button.GetVisualDescendants().OfType<Avalonia.Controls.Shapes.Path>().Single();Check(((Avalonia.Media.ISolidColorBrush)disabled.Stroke!).Color==Avalonia.Media.Color.Parse(theme.GetProperty("disabled").GetString()!));
        button.IsEnabled=true;Dispatcher.UIThread.RunJobs();Check(((Avalonia.Media.ISolidColorBrush)disabled.Stroke!).Color==Avalonia.Media.Color.Parse(theme.GetProperty("success").GetString()!));button.IsEnabled=false;
    }
    gallery.Close();StudioAppearance.Apply(AppearancePreference.Light,false);studio.CloseTestSession();
});

Test("Original reading copies real selections in every view and blocks keyboard and source write paths", () =>
{
    var studio=new StudioWindow("compare",false);studio.Show();var original=NavigationBook();var bytes=original.Resources.ToDictionary(r=>r.Key,r=>r.Value.ToArray());
    Pump(studio.LoadBookAsync(BookSide.Original,original));Pump(studio.LoadBookAsync(BookSide.Revision,NavigationBook()));
    var revision=studio.Session.Open(BookSide.Revision,"second.xhtml");studio.Session.UpdateDraft(revision,revision.Draft+"<!-- pending revision -->");var pending=revision.Draft;
    string? ClipboardText(){var task=Avalonia.Input.Platform.ClipboardExtensions.TryGetTextAsync(studio.Clipboard!);Pump(task);return task.GetAwaiter().GetResult();}
    foreach(var scope in new[]{BookViewScope.CurrentHtml,BookViewScope.EntireEpub})foreach(var flow in new[]{DocumentFlow.Pages,DocumentFlow.Continuous})foreach(var view in new[]{"view-code","view-split","view-design"})
    {
        studio.ActivateBookSource(BookSide.Original,"book.xhtml");studio.State.Scope=scope;studio.State.Flow=flow;Pump(studio.ExecuteAsync(view));studio.UpdateLayout();
        if(view!="view-design")
        {
            var code=studio.CodeEditors["Original:book.xhtml"];var source=code.Text;var offset=source.IndexOf("judgement",StringComparison.Ordinal);code.Select(offset,9);code.CaretOffset=offset+9;code.TextArea.Focus();
            code.ContextMenu!.Items.OfType<MenuItem>().Single(m=>m.Header?.ToString()=="Copy selected source").RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));Dispatcher.UIThread.RunJobs();Check(ClipboardText()=="judgement");
            studio.KeyTextInput("BROKEN");studio.KeyPress(Key.Back,RawInputModifiers.None,PhysicalKey.Backspace,null);studio.KeyRelease(Key.Back,RawInputModifiers.None,PhysicalKey.Backspace,null);
            studio.KeyPress(Key.V,RawInputModifiers.Control,PhysicalKey.V,"v");studio.KeyRelease(Key.V,RawInputModifiers.Control,PhysicalKey.V,"v");Dispatcher.UIThread.RunJobs();Check(code.IsReadOnly&&code.Text==source);
        }
        if(view!="view-code")
        {
            var display=studio.EditorHost.GetVisualDescendants().OfType<SelectableTextBlock>().First(t=>t.Tag is DocumentLocation {Side:BookSide.Original,Path:"book.xhtml"}&&t.Inlines!.OfType<Run>().Sum(r=>r.Text?.Length??0)>20);
            display.Focus();display.SelectAll();var selected=display.SelectedText;Check(!string.IsNullOrWhiteSpace(selected));display.ContextMenu!.Items.OfType<MenuItem>().Single(m=>m.Header?.ToString()=="Copy selected text").RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));Dispatcher.UIThread.RunJobs();Check(ClipboardText()==selected);
            studio.KeyTextInput("BROKEN");Dispatcher.UIThread.RunJobs();Check(display.SelectedText==selected&&Avalonia.Automation.AutomationProperties.GetHelpText(display)!.Contains("Read-only original"));
        }
        Check(studio.Session.Buffers.Where(b=>b.Side==BookSide.Original).All(b=>b.ReadOnly&&!b.Modified)&&revision.Draft==pending&&bytes.All(r=>original.Resources[r.Key].SequenceEqual(r.Value)));
    }
    var buffer=studio.Session.Open(BookSide.Original,"book.xhtml");var refused=false;try{studio.Session.UpdateDraft(buffer,"<html/>");}catch(InvalidOperationException){refused=true;}Check(refused&&bytes.All(r=>original.Resources[r.Key].SequenceEqual(r.Value)));studio.CloseTestSession();
});

Test("EPUB export excludes theme paper ruler source fonts and all document presentation preferences", () =>
{
    var studio=new StudioWindow("edit",false);studio.Show();var book=NavigationBook();Pump(studio.LoadBookAsync(BookSide.Revision,book));
    var baseline=book.Resources.ToDictionary(r=>r.Key,r=>r.Value.ToArray());var before=Path.Combine(temp,"before-presentation.epub");Pump(studio.ExportRevisionToAsync(before));
    Pump(studio.ExecuteAsync("view-split"));studio.SourceViewDialogOverride=_=>Task.FromResult<SourceViewChoice?>(new(23,1.7,true));Pump(studio.ExecuteAsync("source-view-preferences"));
    studio.PresentationDialogOverride=(paper,zoom)=>Task.FromResult<PresentationChoice?>(new(new() {Width=920,Height=1150,Top=50,Bottom=60,Left=70,Right=80,FitToPane=false},1.4));Pump(studio.ExecuteAsync("document-view-preferences"));
    Pump(studio.ExecuteAsync("ruler"));Pump(studio.ExecuteAsync("paper-theme"));Pump(studio.ExecuteAsync("theme-dark"));Pump(studio.ExecuteAsync("entire-epub"));Pump(studio.ExecuteAsync("continuous"));
    var after=Path.Combine(temp,"after-presentation.epub");Pump(studio.ExportRevisionToAsync(after));
    var first=Task.Run(()=>Book.LoadAsync(before)).GetAwaiter().GetResult();var second=Task.Run(()=>Book.LoadAsync(after)).GetAwaiter().GetResult();
    Check(baseline.Count==first.Resources.Count&&first.Resources.Count==second.Resources.Count&&baseline.All(r=>first.Resources[r.Key].SequenceEqual(r.Value)&&second.Resources[r.Key].SequenceEqual(r.Value)));
    Check(!studio.Session.HasDrafts&&studio.State.DarkPaper&&studio.State.ShowRuler&&studio.State.PresentationFor(BookSide.Revision).Width==920&&studio.State.ViewFor(BookSide.Revision,"book.xhtml").SourceFontSize==23);
    var projectPath=Path.Combine(temp,"presentation-only.bookproof");Pump(studio.SaveProjectToAsync(projectPath));Pump(studio.LoadProjectLiveAsync(projectPath));Check(studio.State.DarkPaper&&studio.State.ShowRuler&&studio.State.ViewFor(BookSide.Revision,"book.xhtml").SourceFontSize==23);
    Check(baseline.All(r=>studio.Session.Project.After!.Resources[r.Key].SequenceEqual(r.Value)));Pump(studio.ExecuteAsync("theme-system"));Pump(studio.ExecuteAsync("theme-light"));studio.CloseTestSession();
});

Test("Local XHTML completion opens by keyboard inserts with native Undo and rejects stale context", () =>
{
    var studio=new StudioWindow("edit",false);studio.Show();var book=NavigationBook();Pump(studio.LoadBookAsync(BookSide.Original,NavigationBook()));Pump(studio.LoadBookAsync(BookSide.Revision,book));Pump(studio.ExecuteAsync("view-code"));
    var editor=studio.CodeEditors["Revision:book.xhtml"];var baseline=editor.Text;editor.Text=baseline.Replace("judgement","<span class='bo'>judgement</span>");var source=editor.Text;editor.CaretOffset=source.IndexOf("class='bo",StringComparison.Ordinal)+9;editor.TextArea.Focus();
    var other=studio.Session.Open(BookSide.Revision,"second.xhtml");studio.Session.UpdateDraft(other,other.Draft+"<!-- unrelated -->");var preserved=other.Draft;
    studio.KeyPress(Key.Space,RawInputModifiers.Control,PhysicalKey.Space," ");studio.KeyRelease(Key.Space,RawInputModifiers.Control,PhysicalKey.Space," ");WaitForUi(()=>studio.ActiveSourceCompletion!=null);
    var popup=studio.ActiveSourceCompletion!;var item=popup.CompletionList.CompletionData.Single(d=>d.Text=="body-text");popup.CompletionList.SelectedItem=item;popup.CompletionList.RequestInsertion(EventArgs.Empty);Dispatcher.UIThread.RunJobs();
    Check(editor.Text.Contains("class='body-text'")&&other.Draft==preserved&&book.GetDocumentSource("book.xhtml")==baseline);
    editor.TextArea.Focus();studio.KeyPress(Key.Z,RawInputModifiers.Control,PhysicalKey.Z,"z");studio.KeyRelease(Key.Z,RawInputModifiers.Control,PhysicalKey.Z,"z");Dispatcher.UIThread.RunJobs();Check(editor.Text==source);
    editor.CaretOffset=source.IndexOf("class='bo",StringComparison.Ordinal)+9;Pump(studio.ExecuteAsync("source-complete"));studio.KeyPress(Key.Escape,RawInputModifiers.None,PhysicalKey.Escape,null);studio.KeyRelease(Key.Escape,RawInputModifiers.None,PhysicalKey.Escape,null);Dispatcher.UIThread.RunJobs();Check(studio.ActiveSourceCompletion==null&&editor.Text==source);
    Pump(studio.ExecuteAsync("source-complete"));studio.KeyTextInput("d");Dispatcher.UIThread.RunJobs();popup=studio.ActiveSourceCompletion??throw new Exception("Typing a prefix closed completion");item=popup.CompletionList.CompletionData.Single(d=>d.Text=="body-text");popup.CompletionList.SelectedItem=item;popup.CompletionList.RequestInsertion(EventArgs.Empty);Dispatcher.UIThread.RunJobs();Check(editor.Text.Contains("class='body-text'"));
    editor.Text=source;editor.CaretOffset=source.IndexOf("class='bo",StringComparison.Ordinal)+9;Pump(studio.ExecuteAsync("source-complete"));popup=studio.ActiveSourceCompletion!;item=popup.CompletionList.CompletionData.Single(d=>d.Text=="body-text");
    studio.Session.Project.Profile.AllowedClasses.Add("profile-changed");studio.Session.Touch();item.Complete(editor.TextArea,new AvaloniaEdit.Document.SimpleSegment(editor.CaretOffset-2,2),EventArgs.Empty);Check(editor.Text==source&&studio.GlobalStatus.Text!.Contains("context changed"));studio.ActiveSourceCompletion?.Close();
    editor.Text=baseline[..baseline.LastIndexOf("</body>",StringComparison.Ordinal)]+"<st";editor.CaretOffset=editor.Text.Length;var buffer=studio.Session.Open(BookSide.Revision,"book.xhtml");Check(buffer.Error!=null);Pump(studio.ExecuteAsync("source-complete"));
    popup=studio.ActiveSourceCompletion??throw new Exception("No completion popup for an incomplete tag");item=popup.CompletionList.CompletionData.Single(d=>d.Text=="strong");var offset=editor.CaretOffset-2;
    studio.Session.UpdateDraft(buffer,buffer.Draft.Replace("<title>","<title>New "));var newer=buffer.Draft;
    item.Complete(editor.TextArea,new AvaloniaEdit.Document.SimpleSegment(offset,2),EventArgs.Empty);Check(buffer.Draft==newer&&studio.GlobalStatus.Text!.Contains("context changed"));studio.ActiveSourceCompletion?.Close();
    editor.Text="<!-- incomplete";editor.CaretOffset=editor.Text.Length;Pump(studio.ExecuteAsync("source-complete"));Check(studio.ActiveSourceCompletion==null&&editor.Text=="<!-- incomplete");
    studio.ActivateBookSource(BookSide.Original,"book.xhtml");Pump(studio.ExecuteAsync("view-code"));Pump(studio.ExecuteAsync("source-complete"));Check(studio.ActiveSourceCompletion==null&&other.Draft==preserved&&studio.SearchCommandsFor("Complete XHTML names").Single().DisabledReason!=null);studio.CloseTestSession();
});

Test("Source diagnostics navigate exact invalid draft ranges across resources without applying or guessing stale errors", () =>
{
    var studio=new StudioWindow("edit",false);studio.Show();var book=NavigationBook();var bytes=book.Resources.ToDictionary(r=>r.Key,r=>r.Value.ToArray());Pump(studio.LoadBookAsync(BookSide.Revision,book));
    var first=studio.Session.Open(BookSide.Revision,"book.xhtml");var second=studio.Session.Open(BookSide.Revision,"second.xhtml");var valid=first.Draft;var other=second.Draft;
    var bad="<html xmlns='http://www.w3.org/1999/xhtml'>\r\n<head/><body><p>Čć</wrong></body></html>";studio.Session.UpdateDraft(first,bad);studio.Session.UpdateDraft(second,other.Replace("</body>","<broken></body>"));
    Pump(studio.ExecuteAsync("validation"));var list=studio.FindControl<ListBox>("StudioSourceDiagnostics")!;Check(list.ItemCount==2&&studio.FindControl<StackPanel>("StudioSourceDiagnosticsPanel")!.IsVisible);
    var row=list.Items.OfType<SourceDiagnosticRow>().Single(r=>r.Path=="book.xhtml");Check(row.IsDraft&&row.Diagnostic.Line==2);studio.State.Scope=BookViewScope.EntireEpub;list.SelectedItem=row;Dispatcher.UIThread.RunJobs();Pump(studio.DiagnosticNavigationTask);
    var editor=studio.CodeEditors["Revision:book.xhtml"];Check(editor.SelectedText=="wrong"&&editor.IsKeyboardFocusWithin&&studio.State.Scope==BookViewScope.EntireEpub&&first.Draft==bad&&second.Modified&&bytes.All(r=>book.Resources[r.Key].SequenceEqual(r.Value)));
    studio.Session.UpdateDraft(first,valid);Check(list.ItemCount==1);var active=studio.State.ActivePath;Pump(studio.NavigateSourceDiagnosticAsync(row));Check(studio.State.ActivePath==active&&studio.GlobalStatus.Text!.Contains("stale"));
    row=list.Items.OfType<SourceDiagnosticRow>().Single();studio.State.Scope=BookViewScope.CurrentHtml;list.SelectedItem=row;Dispatcher.UIThread.RunJobs();Pump(studio.DiagnosticNavigationTask);Check(studio.State.ActivePath=="second.xhtml"&&studio.CodeEditors["Revision:second.xhtml"].SelectionLength==row.Diagnostic.Length&&second.Draft==row.Source);
    Pump(studio.ExecuteAsync("discard-draft"));Check(list.ItemCount==0&&!studio.FindControl<StackPanel>("StudioSourceDiagnosticsPanel")!.IsVisible&&bytes.All(r=>book.Resources[r.Key].SequenceEqual(r.Value)));studio.CloseTestSession();
});

Test("Find representation separates rendered draft text from raw attributes hidden content and broken previews", () =>
{
    var studio=new StudioWindow("edit",false);studio.Show();var book=NavigationBook();Pump(studio.LoadBookAsync(BookSide.Revision,book));Pump(studio.ExecuteAsync("view-code"));var buffer=studio.Session.Open(BookSide.Revision,"second.xhtml");
    var draft=buffer.Draft.Replace("Target <span id='inline-anchor'>inline anchor</span>.","Find <em>across</em> markup &amp; text.").Replace("</body>","<p hidden='hidden'>HiddenUnique</p><p title='AttributeUnique'>VisibleUnique</p><!-- CommentUnique --></body>");studio.Session.UpdateDraft(buffer,draft);
    var representation=studio.FindControl<ComboBox>("StudioFindRepresentation")!;representation.SelectedIndex=1;RunFind(studio,"Find across markup & text",1);var list=studio.FindControl<ListBox>("StudioFindResults")!;Check(list.ItemCount==1&&studio.FindControl<TextBlock>("StudioFindStatus")!.Text!.Contains("rendered proofreading text"));
    Pump(studio.ExecuteAsync("find-next"));var editor=studio.CodeEditors["Revision:second.xhtml"];Check(editor.SelectedText=="Find <em>across</em> markup &amp; text"&&buffer.Draft==draft&&book.GetDocumentSource("second.xhtml")!=draft);
    foreach(var query in new[]{"AttributeUnique","HiddenUnique","CommentUnique"})
    {RunFind(studio,query,0);Check(list.ItemCount==0);representation.SelectedIndex=0;RunFind(studio,query,0);Check(list.ItemCount==1);representation.SelectedIndex=1;}
    studio.Session.UpdateDraft(buffer,"<html><broken>VisibleUnique");RunFind(studio,"VisibleUnique",0);Check(list.ItemCount==0&&studio.FindControl<TextBlock>("StudioFindStatus")!.Text!.Contains("1 skipped resources")&&buffer.Draft=="<html><broken>VisibleUnique");
    representation.SelectedIndex=0;RunFind(studio,"VisibleUnique",0);Check(list.ItemCount==1&&buffer.Error!=null);studio.FindControl<ComboBox>("StudioFindScope")!.SelectedIndex=2;Dispatcher.UIThread.RunJobs();Pump(studio.FindTask);Check(!representation.IsEnabled);studio.CloseTestSession();
});

Test("Find options expose case word and regex modes without normalizing text or claiming invalid regex success", () =>
{
    var studio=new StudioWindow("edit",false);studio.Show();Pump(studio.LoadBookAsync(BookSide.Revision,NavigationBook()));var buffer=studio.Session.Open(BookSide.Revision,"book.xhtml");var source=buffer.Draft;var offset=source.IndexOf("judgement",StringComparison.Ordinal);var draft=source[..offset]+"Čaj čaj čajnik ć c\u0301"+source[(offset+9)..];studio.Session.UpdateDraft(buffer,draft);
    var matchCase=studio.FindControl<MenuItem>("StudioFindMatchCase")!;var whole=studio.FindControl<MenuItem>("StudioFindWholeWord")!;var regex=studio.FindControl<MenuItem>("StudioFindRegex")!;var results=studio.FindControl<ListBox>("StudioFindResults")!;
    RunFind(studio,"čaj",0);Check(results.ItemCount==3);matchCase.IsChecked=true;Dispatcher.UIThread.RunJobs();Pump(studio.FindTask);Check(results.ItemCount==2);
    whole.IsChecked=true;Dispatcher.UIThread.RunJobs();Pump(studio.FindTask);Check(results.ItemCount==1);matchCase.IsChecked=false;Dispatcher.UIThread.RunJobs();Pump(studio.FindTask);Check(results.ItemCount==2);
    regex.IsChecked=true;RunFind(studio,"čaj(?:nik)?",0);Check(results.ItemCount==3&&studio.FindControl<TextBlock>("StudioFindStatus")!.Text!.Contains(".NET regex"));
    RunFind(studio,"[",0);Check(results.ItemCount==0&&studio.FindControl<TextBlock>("StudioFindStatus")!.Text!.StartsWith("Search failed:")&&buffer.Draft==draft&&buffer.Error==null);
    regex.IsChecked=false;whole.IsChecked=false;RunFind(studio,"ć",0);Check(results.ItemCount==1&&studio.FindControl<TextBlock>("StudioFindStatus")!.Text!.Contains("no normalization"));
    studio.Width=980;studio.Height=680;studio.UpdateLayout();Check(results.Bounds.Height>=64,"Find options left no readable result area at minimum size");
    studio.FindControl<ComboBox>("StudioFindScope")!.SelectedIndex=2;Dispatcher.UIThread.RunJobs();Pump(studio.FindTask);Check(!studio.FindControl<Button>("StudioFindOptions")!.IsEnabled);studio.FindControl<ComboBox>("StudioFindScope")!.SelectedIndex=0;Dispatcher.UIThread.RunJobs();Pump(studio.FindTask);Check(studio.FindControl<Button>("StudioFindOptions")!.IsEnabled&&buffer.Draft==draft);studio.CloseTestSession();
});

Test("Rendered Find Next Previous retains Code Design Split flow scope roles and draft selections", () =>
{
    var studio=new StudioWindow("compare",false);studio.Show();var original=NavigationBook();var revision=NavigationBook();var before=original.Resources.ToDictionary(r=>r.Key,r=>r.Value.ToArray());var after=revision.Resources.ToDictionary(r=>r.Key,r=>r.Value.ToArray());
    Pump(studio.LoadBookAsync(BookSide.Original,original));Pump(studio.LoadBookAsync(BookSide.Revision,revision));Pump(studio.ExecuteAsync("sync-manual"));
    var pending=studio.Session.Open(BookSide.Revision,"second.xhtml");studio.Session.UpdateDraft(pending,pending.Draft.Replace("Shared title","Shared title revised"));var draft=pending.Draft;
    var other=studio.Session.Open(BookSide.Revision,"book.xhtml");studio.Session.UpdateDraft(other,other.Draft+"<!-- unrelated -->");var preserved=other.Draft;studio.FindControl<ComboBox>("StudioFindRepresentation")!.SelectedIndex=1;
    foreach(var side in new[]{BookSide.Original,BookSide.Revision})foreach(var scope in new[]{BookViewScope.CurrentHtml,BookViewScope.EntireEpub})foreach(var flow in new[]{DocumentFlow.Pages,DocumentFlow.Continuous})foreach(var editorView in new[]{EditorView.Code,EditorView.Design,EditorView.Split})
    {
        var context=$"{side}/{scope}/{flow}/{editorView}";var path=side==BookSide.Revision?"book.xhtml":"second.xhtml";studio.ActivateBookSource(side,path);studio.State.Scope=scope;studio.State.Flow=flow;Pump(studio.ExecuteAsync("view-"+editorView.ToString().ToLowerInvariant()));
        var target=studio.State.ViewFor(side,"second.xhtml");target.Editor=editorView;target.ActiveSubview=flow==DocumentFlow.Pages?EditorView.Code:EditorView.Design;
        var query=side==BookSide.Revision?"Shared title revised":"Shared title";RunFind(studio,query,side==BookSide.Revision?1:0);var results=studio.FindControl<ListBox>("StudioFindResults")!;Check(results.ItemCount==2,context+" results");
        Pump(studio.ExecuteAsync("find-next"));studio.UpdateLayout();Check(studio.State.ActiveSide==side&&studio.State.ActivePath=="second.xhtml"&&studio.State.Editor==editorView&&studio.State.Scope==scope&&studio.State.Flow==flow,context+" presentation: "+studio.GlobalStatus.Text);
        var first=target.Selection!.Active.BlockIndex;Check(target.Selection.Anchor.BlockIndex==first&&target.Selection.Active.TextOffset-target.Selection.Anchor.TextOffset==query.Length,context+" semantic selection");
        if(editorView!=EditorView.Design)Check(studio.CodeEditors[side+":second.xhtml"].SelectedText==query,context+" source selection");
        if(editorView!=EditorView.Code)
        {
            var displays=studio.EditorHost.GetVisualDescendants().OfType<SelectableTextBlock>().Where(t=>t.Tag is DocumentLocation l&&l.Side==side&&l.Path=="second.xhtml").ToArray();Check(displays.Count(t=>t.SelectedText==query)==1,context+" Design selection");
            if(editorView==EditorView.Design||flow==DocumentFlow.Continuous)Check(displays.Any(t=>t.IsKeyboardFocusWithin),context+" Design focus");
        }
        Pump(studio.ExecuteAsync("find-next"));Check(target.Selection!.Active.BlockIndex!=first,context+" next");Pump(studio.ExecuteAsync("find-previous"));Check(target.Selection!.Active.BlockIndex==first,context+" previous");
        Check(pending.Draft==draft&&other.Draft==preserved&&studio.Session.Buffers.Where(b=>b.Side==BookSide.Original).All(b=>b.ReadOnly&&!b.Modified),context+" draft safety");
    }
    studio.ActivateBookSource(BookSide.Revision,"second.xhtml");Pump(studio.ExecuteAsync("view-design"));studio.FindControl<MenuItem>("StudioFindRegex")!.IsChecked=true;RunFind(studio,"(?=inline anchor)",0);Pump(studio.ExecuteAsync("find-next"));
    Check(studio.State.ViewFor(BookSide.Revision,"second.xhtml").Selection!.Direction==SelectionDirection.None&&studio.EditorHost.GetVisualDescendants().OfType<SelectableTextBlock>().Where(t=>t.Tag is DocumentLocation {Side:BookSide.Revision,Path:"second.xhtml"}).All(t=>string.IsNullOrEmpty(t.SelectedText)),"Zero-length rendered match expanded to its inline element");
    Check(before.All(r=>original.Resources[r.Key].SequenceEqual(r.Value))&&after.All(r=>revision.Resources[r.Key].SequenceEqual(r.Value)));studio.CloseTestSession();
});

Test("Replacement preview cancellation application and batch undo retain other drafts and original data", () =>
{
    var studio=new StudioWindow("edit",false);studio.Show();var book=NavigationBook();Pump(studio.LoadBookAsync(BookSide.Original,NavigationBook()));Pump(studio.LoadBookAsync(BookSide.Revision,book));Pump(studio.ExecuteAsync("view-code"));
    var saved=book.Resources.ToDictionary(r=>r.Key,r=>r.Value.ToArray());var a=studio.Session.Open(BookSide.Revision,"book.xhtml");var b=studio.Session.Open(BookSide.Revision,"second.xhtml");var unrelated=studio.Session.Open(BookSide.Revision,"nav.xhtml");studio.Session.UpdateDraft(unrelated,"<html");
    studio.Session.UpdateDraft(a,a.Draft.Replace("judgement","Shared title"));var before=a.Draft;var other=b.Draft;studio.FindControl<TextBox>("StudioReplace")!.Text="NEW";RunFind(studio,"Shared title",1);
    var replace=studio.ExecuteAsync("replace-all");WaitForUi(()=>replace.IsCompleted||studio.OwnedWindows.Any(w=>w.Name=="StudioReplacementPreview"));Check(!replace.IsCompleted,studio.GlobalStatus.Text??"Preview closed early");var dialog=studio.OwnedWindows.Single(w=>w.Name=="StudioReplacementPreview");Check(a.Draft==before&&b.Draft==other);
    dialog.FindControl<Button>("StudioCancelReplacement")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Pump(replace);Check(a.Draft==before&&b.Draft==other);
    replace=studio.ExecuteAsync("replace-all");WaitForUi(()=>replace.IsCompleted||studio.OwnedWindows.Any(w=>w.Name=="StudioReplacementPreview"));Check(!replace.IsCompleted,studio.GlobalStatus.Text??"Preview closed early");dialog=studio.OwnedWindows.Single(w=>w.Name=="StudioReplacementPreview");dialog.FindControl<Button>("StudioConfirmReplacement")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Pump(replace);Check(a.Draft.Contains("NEW")&&b.Draft.Contains("NEW")&&unrelated.Draft=="<html");
    Check(saved.All(r=>book.Resources[r.Key].SequenceEqual(r.Value)));Pump(studio.ExecuteAsync("undo-replacement"));Check(a.Draft==before&&b.Draft==other&&unrelated.Draft=="<html");
    studio.ActivateBookSource(BookSide.Original,"book.xhtml");RunFind(studio,"title",0);Pump(studio.ExecuteAsync("find-next"));Pump(studio.ExecuteAsync("replace"));Check(studio.GlobalStatus.Text!.Contains("only for editable revision")&&!studio.OwnedWindows.Any(w=>w.Name=="StudioReplacementPreview"));
    studio.CloseTestSession();
});

Test("Structured replacement preserves markup and draft ownership through Code Design Split preview and Undo", () =>
{
    var studio=new StudioWindow("edit",false);studio.Show();var book=NavigationBook();Pump(studio.LoadBookAsync(BookSide.Revision,book));
    var saved=book.Resources.ToDictionary(r=>r.Key,r=>r.Value.ToArray());var buffer=studio.Session.Open(BookSide.Revision,"book.xhtml");var unrelated=studio.Session.Open(BookSide.Revision,"nav.xhtml");studio.Session.UpdateDraft(unrelated,"<html");
    var source="<html xmlns='http://www.w3.org/1999/xhtml'><head/><body><p id='keep'>Target <span hidden='hidden'>Hidden</span><em id='inline'>inline</em> &amp; text</p></body></html>";
    foreach(var editor in new[]{"code","design","split"})
    {
        studio.Session.UpdateDraft(buffer,source);studio.ActivateBookSource(BookSide.Revision,"book.xhtml");Pump(studio.ExecuteAsync("view-"+editor));studio.FindControl<ComboBox>("StudioFindRepresentation")!.SelectedIndex=1;RunFind(studio,"Target inline & text",0);Pump(studio.ExecuteAsync("find-next"));
        studio.FindControl<TextBox>("StudioReplace")!.Text="New <&>";var command=studio.ExecuteAsync("replace");WaitForUi(()=>command.IsCompleted||studio.OwnedWindows.Any(w=>w.Name=="StudioReplacementPreview"));Check(!command.IsCompleted,studio.GlobalStatus.Text??editor);
        var dialog=studio.OwnedWindows.Single(w=>w.Name=="StudioReplacementPreview");dialog.FindControl<Button>("StudioConfirmReplacement")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Pump(command);
        Check(buffer.Draft.Contains("<p id='keep'>New &lt;&amp;&gt;<span hidden='hidden'>Hidden</span><em id='inline'></em></p>")&&unrelated.Draft=="<html",editor+" lost markup");Check(studio.State.Editor.ToString().Equals(editor,StringComparison.OrdinalIgnoreCase));Pump(studio.ExecuteAsync("undo-replacement"));Check(buffer.Draft==source&&unrelated.Draft=="<html");
    }
    studio.FindControl<MenuItem>("StudioFindRegex")!.IsChecked=true;RunFind(studio,"Target (inline)",0);studio.FindControl<TextBox>("StudioReplace")!.Text="$1";Pump(studio.ExecuteAsync("replace-all"));Check(studio.GlobalStatus.Text!.Contains("substitutions are not supported")&&buffer.Draft==source&&!studio.OwnedWindows.Any(w=>w.Name=="StudioReplacementPreview"));
    studio.FindControl<MenuItem>("StudioFindRegex")!.IsChecked=false;studio.Session.UpdateDraft(buffer,source.Replace("Target ","EndFile").Replace("<span hidden='hidden'>Hidden</span><em id='inline'>inline</em> &amp; text",""));var second=studio.Session.Open(BookSide.Revision,"second.xhtml");studio.Session.UpdateDraft(second,source.Replace("Target ","NextFile").Replace("<span hidden='hidden'>Hidden</span><em id='inline'>inline</em> &amp; text",""));RunFind(studio,"EndFile\nNextFile",1);Check(studio.FindControl<TextBlock>("StudioFindStatus")!.Text!.Contains("cross file/generated boundaries"));Pump(studio.ExecuteAsync("replace-all"));Check(studio.GlobalStatus.Text!.Contains("cross-file/unmapped"));
    Check(saved.All(r=>book.Resources[r.Key].SequenceEqual(r.Value)));studio.CloseTestSession();
});

Test("Shared draft history spans Code Design Split view rebuilds keyboard Undo Redo and commit boundaries", () =>
{
    var studio=new StudioWindow("edit",false);studio.Show();var book=NavigationBook();Pump(studio.LoadBookAsync(BookSide.Original,NavigationBook()));Pump(studio.LoadBookAsync(BookSide.Revision,book));Pump(studio.ExecuteAsync("sync-manual"));Pump(studio.ExecuteAsync("view-split"));
    var buffer=studio.Session.Open(BookSide.Revision,"book.xhtml");var baseline=buffer.Draft;var other=studio.Session.Open(BookSide.Revision,"nav.xhtml");studio.Session.UpdateDraft(other,"<html");var committed=book.Resources.ToDictionary(r=>r.Key,r=>r.Value.ToArray());var source=studio.CodeEditors["Revision:book.xhtml"];
    source.Text=source.Text.Replace("OCR error","Code edit");Dispatcher.UIThread.RunJobs();WaitForUi(()=>studio.EditorHost.GetVisualDescendants().OfType<TextBox>().Any(t=>t.Text?.Contains("Code edit")==true));
    var edit=studio.EditorHost.GetVisualDescendants().OfType<TextBox>().Single(t=>t.Text?.Contains("Code edit")==true);var display=((Grid)edit.Parent!).Children.OfType<SelectableTextBlock>().Single();display.BringIntoView();studio.UpdateLayout();var point=display.TranslatePoint(new Point(8,8),studio)!.Value;
    for(var click=0;click<2;click++){studio.MouseDown(point,MouseButton.Left);studio.MouseUp(point,MouseButton.Left);}Dispatcher.UIThread.RunJobs();Check(edit.IsVisible&&edit.IsKeyboardFocusWithin,$"Design editor did not activate at {point}; display {display.Bounds}; visible {edit.IsVisible}; focus {edit.IsKeyboardFocusWithin}");
    edit.Text=edit.Text!.Replace("Code edit","Design edit");Dispatcher.UIThread.RunJobs();Check(source.Text==buffer.Draft&&buffer.Draft.Contains("Design edit")&&buffer.CanUndo&&source.Document.UndoStack.SizeLimit==0&&!edit.IsUndoEnabled);
    studio.KeyPress(Key.Z,RawInputModifiers.Control,PhysicalKey.Z,"z");studio.KeyRelease(Key.Z,RawInputModifiers.Control,PhysicalKey.Z,"z");Dispatcher.UIThread.RunJobs();Check(buffer.Draft.Contains("Code edit")&&!buffer.Draft.Contains("Design edit")&&buffer.CanRedo);Check(studio.EditorHost.GetVisualDescendants().OfType<TextBox>().Any(t=>t.IsVisible&&t.IsKeyboardFocusWithin&&t.Text!.Contains("Code edit")),"Undo lost the Design typing focus");
    studio.KeyPress(Key.Z,RawInputModifiers.Control|RawInputModifiers.Shift,PhysicalKey.Z,"z");studio.KeyRelease(Key.Z,RawInputModifiers.Control|RawInputModifiers.Shift,PhysicalKey.Z,"z");Dispatcher.UIThread.RunJobs();Check(buffer.Draft.Contains("Design edit"));
    Pump(studio.ExecuteAsync("view-code"));Pump(studio.ExecuteAsync("view-design"));Pump(studio.ExecuteAsync("view-split"));Check(ReferenceEquals(buffer,studio.Session.Open(BookSide.Revision,"book.xhtml"))&&buffer.CanUndo);source=studio.CodeEditors["Revision:book.xhtml"];source.TextArea.Focus();
    studio.KeyPress(Key.Z,RawInputModifiers.Control,PhysicalKey.Z,"z");studio.KeyRelease(Key.Z,RawInputModifiers.Control,PhysicalKey.Z,"z");Dispatcher.UIThread.RunJobs();Check(buffer.Draft.Contains("Code edit")&&source.Text==buffer.Draft);Pump(studio.ExecuteAsync("undo"));Check(buffer.Draft==baseline&&!buffer.Modified&&other.Draft=="<html");Pump(studio.ExecuteAsync("redo"));Pump(studio.ExecuteAsync("redo"));Check(buffer.Draft.Contains("Design edit")&&other.Draft=="<html");
    source.Text="<html";Dispatcher.UIThread.RunJobs();Pump(studio.ExecuteAsync("undo"));Check(buffer.Error==null&&buffer.Draft.Contains("Design edit"));Check(committed.All(r=>book.Resources[r.Key].SequenceEqual(r.Value)));
    other.Discard();Pump(studio.ExecuteAsync("apply-drafts"));Check(!buffer.Modified&&!buffer.CanUndo&&studio.Session.CanUndo);Pump(studio.ExecuteAsync("undo"));Check(buffer.Draft==baseline&&!buffer.Modified);Pump(studio.ExecuteAsync("redo"));Check(buffer.Draft.Contains("Design edit"));
    var after=buffer.Draft;studio.ActivateBookSource(BookSide.Original,"book.xhtml");Pump(studio.ExecuteAsync("view-code"));var original=studio.CodeEditors["Original:book.xhtml"];original.TextArea.Focus();studio.KeyPress(Key.Z,RawInputModifiers.Control,PhysicalKey.Z,"z");studio.KeyRelease(Key.Z,RawInputModifiers.Control,PhysicalKey.Z,"z");Dispatcher.UIThread.RunJobs();Check(buffer.Draft==after&&studio.GlobalStatus.Text!.Contains("read only"));studio.CloseTestSession();
});

Test("Validation JSON report exports captured scope and failure state without applying drafts or acknowledging Save", () =>
{
    var studio=new StudioWindow("compare",false);studio.Show();Check(studio.SearchCommandsFor("validation JSON").Single().DisabledReason!=null);var book=NavigationBook();Pump(studio.LoadBookAsync(BookSide.Original,NavigationBook()));Pump(studio.LoadBookAsync(BookSide.Revision,book));Pump(studio.ExecuteAsync("view-code"));Pump(studio.ExecuteAsync("validation"));
    var baseline=book.Resources.ToDictionary(r=>r.Key,r=>r.Value.ToArray());var captured=studio.CreateValidationReport().CapturedProjectVersion;var buffer=studio.Session.Open(BookSide.Revision,"book.xhtml");studio.Session.UpdateDraft(buffer,"<html>UNSAVED_REPORT_SECRET");var draft=buffer.Draft;var version=studio.Session.ChangeVersion;var saveLabel=studio.SaveLabel.Text;
    studio.ReportPathOverride=()=>Task.FromResult<string?>(null);Pump(studio.ExecuteAsync("report"));Check(buffer.Draft==draft&&studio.Session.ChangeVersion==version);var path=Path.Combine(temp,"validation-report.json");studio.ReportPathOverride=()=>Task.FromResult<string?>(path);Pump(studio.ExecuteAsync("report"));
    using(var json=System.Text.Json.JsonDocument.Parse(File.ReadAllText(path)))
    {var value=json.RootElement;Check(value.GetProperty("capturedProjectVersion").GetInt64()==captured&&value.GetProperty("scope").GetString()=="Committed revision + original semantic audit");Check(value.GetProperty("atExport").GetProperty("hasUnvalidatedDrafts").GetBoolean()&&value.GetProperty("atExport").GetProperty("unvalidatedDrafts")[0].GetProperty("hasSyntaxError").GetBoolean()&&!File.ReadAllText(path).Contains("UNSAVED_REPORT_SECRET"));}
    Check(buffer.Draft==draft&&studio.Session.ChangeVersion==version&&studio.SaveLabel.Text==saveLabel&&baseline.All(r=>book.Resources[r.Key].SequenceEqual(r.Value))&&studio.GlobalStatus.Text!.Contains("drafts excluded"));
    studio.Session.Project.Profile.AllowedClasses.Remove("body-text");studio.Session.Touch();Check(studio.CreateValidationReport().AtExport.ProfileChanged&&studio.CreateValidationReport().Profile.GetProperty("AllowedClasses").EnumerateArray().Any(value=>value.GetString()=="body-text"));
    studio.Session.Project.Profile.AllowedElements=null!;Pump(studio.ExecuteAsync("validation"));var failed=studio.CreateValidationReport();Check(!failed.ValidationCompleted&&failed.Failure!.Contains("AllowedElements")&&studio.Commands["report"].All(control=>control.IsEnabled));Pump(studio.ExecuteAsync("report"));using(var json=System.Text.Json.JsonDocument.Parse(File.ReadAllText(path)))Check(!json.RootElement.GetProperty("validationCompleted").GetBoolean());
    Check(buffer.Draft==draft&&baseline.All(r=>book.Resources[r.Key].SequenceEqual(r.Value)));studio.CloseTestSession();
});
Test("Validation JSON report write failures restore controls and concurrent edits do not change the exported snapshot", () =>
{
    var studio=new StudioWindow("edit",false);studio.Show();Pump(studio.LoadBookAsync(BookSide.Revision,NavigationBook()));var buffer=studio.Session.Open(BookSide.Revision,"book.xhtml");var path=Path.Combine(temp,"report-failure.json");var done=new TaskCompletionSource();ValidationReportDocument? captured=null;
    studio.ReportWriteOverride=(report,_,_)=>{captured=report;return done.Task;};var pending=studio.ExportValidationReportToAsync(path);Check(captured!=null&&!studio.DocumentHost.IsEnabled&&studio.Commands["report"].All(control=>!control.IsEnabled));
    try{Pump(studio.SaveProjectToAsync(Path.Combine(temp,"blocked-during-report.bookproof")));throw new Exception("Save raced report export");}catch(InvalidOperationException ex){Check(ex.Message.Contains("report export"));}
    studio.Session.UpdateDraft(buffer,buffer.Draft+"<!-- newer draft -->");Check(!captured!.AtExport.HasUnvalidatedDrafts&&studio.Session.HasDrafts);done.SetResult();Pump(pending);Check(studio.DocumentHost.IsEnabled&&studio.Commands["report"].All(control=>control.IsEnabled)&&buffer.Modified);
    studio.ReportWriteOverride=(_,_,_)=>throw new IOException("Simulated report disk failure");studio.ReportPathOverride=()=>Task.FromResult<string?>(path);Pump(studio.ExecuteAsync("report"));Check(studio.DocumentHost.IsEnabled&&studio.GlobalStatus.Text!.Contains("Simulated report disk failure")&&studio.Commands["report"].All(control=>control.Classes.Contains("studio-file-error")));
    studio.ReportWriteOverride=null;Pump(studio.ExecuteAsync("report"));Check(File.Exists(path)&&studio.Commands["report"].All(control=>!control.Classes.Contains("studio-file-error"))&&buffer.Modified);studio.CloseTestSession();
});

Test("Design difference and review marks stay outside clipboard XHTML CSS and EPUB when invalid drafts use the last valid preview", () =>
{
    var before=NavigationBook();var after=NavigationBook();var source=after.GetDocumentSource("book.xhtml");Pump(after.ReplaceDocumentSourceAsync("book.xhtml",source.Replace("judgement","judgment")));var originalBytes=before.Resources.ToDictionary(r=>r.Key,r=>r.Value.ToArray());var revisionBytes=after.Resources.ToDictionary(r=>r.Key,r=>r.Value.ToArray());var studio=new StudioWindow("compare",false);studio.Show();Pump(studio.LoadBookAsync(BookSide.Original,before));Pump(studio.LoadBookAsync(BookSide.Revision,after));Pump(studio.ExecuteAsync("current-html"));
    var paragraph=studio.EditorHost.GetVisualDescendants().OfType<SelectableTextBlock>().First(block=>block.Tag is DocumentLocation location&&location.Side==BookSide.Original&&block.Inlines!.OfType<Run>().Any(run=>run.TextDecorations==Avalonia.Media.TextDecorations.Strikethrough));paragraph.Focus();paragraph.SelectAll();var selected=paragraph.SelectedText;paragraph.ContextMenu!.Items.OfType<MenuItem>().Single(item=>item.Header as string=="Copy selected text").RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));Dispatcher.UIThread.RunJobs();var copy=Avalonia.Input.Platform.ClipboardExtensions.TryGetTextAsync(studio.Clipboard!);Pump(copy);Check(copy.GetAwaiter().GetResult()==selected&&!string.IsNullOrWhiteSpace(selected));
    var change=ComparisonEngine.Compare(before,after,studio.Session.Project.Options).Changes.First();studio.Session.MarkReviewed(change,true);var buffer=studio.Session.Open(BookSide.Revision,"book.xhtml");studio.Session.UpdateDraft(buffer,buffer.Draft+"<!-- unclosed");Pump(studio.RefreshLiveAsync());Check(buffer.Error!=null&&studio.EditorHost.GetVisualDescendants().OfType<SelectableTextBlock>().Where(block=>block.Tag is DocumentLocation location&&location.Side==BookSide.Revision).SelectMany(block=>block.Inlines?.OfType<Run>()??[]).All(run=>run.TextDecorations!=Avalonia.Media.TextDecorations.Underline&&run.TextDecorations!=Avalonia.Media.TextDecorations.Strikethrough));Check(revisionBytes.All(r=>after.Resources[r.Key].SequenceEqual(r.Value))&&originalBytes.All(r=>before.Resources[r.Key].SequenceEqual(r.Value))&&studio.Session.Project.Reviewed.Contains(change.Fingerprint));
    buffer.Discard();Pump(studio.RefreshLiveAsync());var project=Path.Combine(temp,"design-review-isolation.bookproof");var epub=Path.Combine(temp,"design-review-isolation.epub");Pump(studio.SaveProjectToAsync(project));Pump(studio.ExportRevisionToAsync(epub));var opening=ReviewProject.LoadAsync(project);Pump(opening);var reading=Book.LoadAsync(epub);Pump(reading);var loaded=opening.GetAwaiter().GetResult();var exported=reading.GetAwaiter().GetResult();Check(loaded.Reviewed.Contains(change.Fingerprint)&&revisionBytes.All(r=>loaded.After!.Resources[r.Key].SequenceEqual(r.Value)&&exported.Resources[r.Key].SequenceEqual(r.Value))&&originalBytes.All(r=>loaded.Before!.Resources[r.Key].SequenceEqual(r.Value)));studio.CloseTestSession();
});

Test("Difference shape cues and accessible legend remain explicit across themes Code and edited Design without changing book markup", () =>
{
    var studio=new StudioWindow("compare",false);studio.Show();Pump(studio.LoadBookAsync(BookSide.Original,Task.Run(()=>Book.LoadAsync(Path.Combine(root,"samples/original.html"))).GetAwaiter().GetResult()));Pump(studio.LoadBookAsync(BookSide.Revision,Task.Run(()=>Book.LoadAsync(Path.Combine(root,"samples/revision.epub"))).GetAwaiter().GetResult()));var book=studio.Session.Project.After!;var bytes=book.Resources.ToDictionary(r=>r.Key,r=>r.Value.ToArray());
    foreach(var theme in new[]{"theme-light","theme-dark"})
    {
        Pump(studio.ExecuteAsync(theme));var runs=studio.EditorHost.GetVisualDescendants().OfType<SelectableTextBlock>().SelectMany(block=>block.Inlines?.OfType<Run>()??[]).ToArray();Check(runs.Any(run=>run.TextDecorations==Avalonia.Media.TextDecorations.Strikethrough)&&runs.Any(run=>run.TextDecorations==Avalonia.Media.TextDecorations.Underline));var peer=Avalonia.Automation.Peers.ControlAutomationPeer.CreatePeerForElement(studio.DocumentStatus)!;Check(peer.GetHelpText().Contains("struck through")&&peer.GetHelpText().Contains("underlined")&&peer.GetHelpText().Contains("additional cue"));
    }
    Pump(studio.ExecuteAsync("view-code"));Check(Avalonia.Automation.AutomationProperties.GetHelpText(studio.DocumentStatus)!.Contains("Raw source view"));var buffer=studio.Session.Open(BookSide.Revision,"book.xhtml");studio.Session.UpdateDraft(buffer,buffer.Draft+"<!-- uncommitted difference test -->");Pump(studio.ExecuteAsync("view-design"));Check(Avalonia.Automation.AutomationProperties.GetHelpText(studio.DocumentStatus)!.Contains("without committed difference marks")&&bytes.All(r=>book.Resources[r.Key].SequenceEqual(r.Value))&&buffer.Modified);studio.CloseTestSession();
});

Test("Input opening picker cancellation invalid candidates and stale confirmation preserve every current draft and source", () =>
{
    var studio=new StudioWindow("edit",false);studio.Show();Pump(studio.LoadBookAsync(BookSide.Revision,NavigationBook()));Pump(studio.ExecuteAsync("view-code"));var book=studio.Session.Project.After!;var buffer=studio.Session.Open(BookSide.Revision,"book.xhtml");studio.Session.UpdateDraft(buffer,buffer.Draft+"<!-- preserve input draft -->");var other=studio.Session.Open(BookSide.Revision,"second.xhtml");studio.Session.UpdateDraft(other,"<invalid");var draft=buffer.Draft;var prompts=0;studio.ConfirmChoiceOverride=()=>{prompts++;return Task.FromResult("discard");};studio.OpenPathOverride=(_,_)=>Task.FromResult<string?>(null);Pump(studio.ExecuteAsync("open-revision"));Check(prompts==0&&buffer.Draft==draft&&other.Draft=="<invalid");
    var invalid=Path.Combine(temp,"not-an-epub.epub");File.WriteAllText(invalid,"<html><body>Not an EPUB archive</body></html>");var rejected=false;try{Pump(studio.OpenBookFromPathAsync(BookSide.Revision,invalid));}catch(InvalidDataException){rejected=true;}Check(rejected&&prompts==0&&ReferenceEquals(book,studio.Session.Project.After)&&buffer.Draft==draft&&other.Draft=="<invalid");
    studio.ConfirmChoiceOverride=()=>{prompts++;studio.Session.UpdateDraft(buffer,buffer.Draft+"<!-- newer input -->");return Task.FromResult("discard");};Pump(studio.OpenBookFromPathAsync(BookSide.Revision,Path.Combine(root,"samples/revision.epub")));Check(prompts==1&&ReferenceEquals(book,studio.Session.Project.After)&&buffer.Modified&&buffer.Draft.Contains("newer input")&&other.Draft=="<invalid");studio.CloseTestSession();
});
Test("Book input replacement honors Save picker cancellation Cancel and explicit scoped Discard after validation", () =>
{
    var studio=new StudioWindow("edit",false);studio.Show();Pump(studio.LoadBookAsync(BookSide.Revision,NavigationBook()));var before=studio.Session.Project.After!;var buffer=studio.Session.Open(BookSide.Revision,"book.xhtml");studio.Session.UpdateDraft(buffer,buffer.Draft+"<!-- save picker canceled -->");var draft=buffer.Draft;studio.ConfirmChoiceOverride=()=>Task.FromResult("save");studio.SavePathOverride=(_,_)=>Task.FromResult<string?>(null);Pump(studio.OpenBookFromPathAsync(BookSide.Revision,Path.Combine(root,"samples/revision.epub")));Check(ReferenceEquals(before,studio.Session.Project.After)&&buffer.Modified&&buffer.Draft==draft);
    studio.ConfirmChoiceOverride=()=>Task.FromResult("cancel");Pump(studio.OpenBookFromPathAsync(BookSide.Revision,Path.Combine(root,"samples/revision.epub")));Check(ReferenceEquals(before,studio.Session.Project.After)&&buffer.Draft==draft);studio.ConfirmChoiceOverride=()=>Task.FromResult("discard");Pump(studio.OpenBookFromPathAsync(BookSide.Revision,Path.Combine(root,"samples/revision.epub")));Check(!ReferenceEquals(before,studio.Session.Project.After)&&!studio.Session.HasDrafts);studio.CloseTestSession();
});
Test("PDF replacement validates before prompting and retains unrelated valid or invalid book drafts on unsaved replacement", () =>
{
    var studio=new StudioWindow("edit",false);studio.Show();Pump(studio.LoadBookAsync(BookSide.Revision,NavigationBook()));studio.PdfRenderer=new PdfPageCache((_,page)=>PdfPng(80+page));var pdf=File.ReadAllBytes(Path.Combine(root,"samples/source.pdf"));Pump(studio.LoadLivePdfAsync(pdf,"old-scan.pdf"));var buffer=studio.Session.Open(BookSide.Revision,"book.xhtml");studio.Session.UpdateDraft(buffer,buffer.Draft+"<!-- retain PDF draft -->");var other=studio.Session.Open(BookSide.Revision,"second.xhtml");studio.Session.UpdateDraft(other,"<invalid");var draft=buffer.Draft;var prompts=0;studio.PdfReplacementChoiceOverride=()=>{prompts++;return Task.FromResult("replace");};var invalid=Path.Combine(temp,"invalid-replacement.pdf");File.WriteAllText(invalid,"not a PDF");var rejected=false;try{Pump(studio.OpenPdfFromPathAsync(invalid));}catch(Exception){rejected=true;}Check(rejected&&prompts==0&&ReferenceEquals(pdf,studio.Session.Project.PdfBytes)&&buffer.Draft==draft&&other.Draft=="<invalid");
    studio.PdfReplacementChoiceOverride=()=>{prompts++;return Task.FromResult("cancel");};Pump(studio.OpenPdfFromPathAsync(Path.Combine(root,"samples/source.pdf")));Check(prompts==1&&studio.Session.Project.PdfName=="old-scan.pdf"&&buffer.Modified);studio.PdfReplacementChoiceOverride=()=>{prompts++;return Task.FromResult("replace");};Pump(studio.OpenPdfFromPathAsync(Path.Combine(root,"samples/source.pdf")));Check(prompts==2&&studio.Session.Project.PdfName=="source.pdf"&&buffer.Draft==draft&&other.Draft=="<invalid"&&buffer.Modified&&other.Modified);studio.CloseTestSession();
});

Test("Docking transactions retain multiple HTML CSS drafts selections zoom and viewport context through direct engine and menu mutations", () =>
{
    var seed=new EditingSession(new ReviewProject {After=NavigationBook()});Pump(seed.ModifyStyleAsync(BookStyles.Defaults[0] with {Properties=new() {["font-size"]="12pt"}}));var book=seed.Project.After!;var css=book.Resources.Keys.Single(path=>path.EndsWith(".css",StringComparison.OrdinalIgnoreCase));var baseline=book.Resources.ToDictionary(r=>r.Key,r=>r.Value.ToArray());var studio=new StudioWindow("compare",false);studio.Show();Pump(studio.LoadBookAsync(BookSide.Original,NavigationBook()));Pump(studio.LoadBookAsync(BookSide.Revision,book));Pump(studio.ExecuteAsync("current-html"));
    Pump(studio.OpenDocumentTabAsync(new(BookSide.Revision,css)));var cssEditor=studio.CodeEditors["Revision:"+css];cssEditor.Select(7,3);cssEditor.TextArea.Focus();var cssSelection=studio.State.ViewFor(BookSide.Revision,css).Selection;
    studio.State.ViewFor(BookSide.Revision,"second.xhtml").Editor=EditorView.Code;Pump(studio.OpenDocumentTabAsync(new(BookSide.Revision,"second.xhtml")));var editor=studio.CodeEditors["Revision:second.xhtml"];editor.Text+="<!-- active draft retained -->";editor.Select(12,4);editor.TextArea.Focus();ScrollSource(editor,300);Dispatcher.UIThread.RunJobs();var offset=editor.TextArea.TextView.ScrollOffset.Y;var draft=editor.Text;var other=studio.Session.Open(BookSide.Revision,"nav.xhtml");studio.Session.UpdateDraft(other,"<invalid");var sourceScope=studio.State.Scope;var flow=studio.State.Flow;
    studio.ToolDock!.Dock("validation",DockRegion.Left);studio.ToolDock.Float("inspector");studio.ToolDock.Dock("find",DockRegion.Right);studio.ToolDock.Pin("find",true);studio.ToolDock.Hide("inspector");Pump(studio.ExecuteAsync("focus-inspector"));
    Check(ReferenceEquals(editor,studio.CodeEditors["Revision:second.xhtml"])&&editor.Text==draft&&editor.SelectionStart==12&&editor.SelectionLength==4&&Math.Abs(editor.TextArea.TextView.ScrollOffset.Y-offset)<4&&other.Draft=="<invalid"&&other.Modified&&studio.State.Scope==sourceScope&&studio.State.Flow==flow&&baseline.All(r=>book.Resources[r.Key].SequenceEqual(r.Value)));
    Pump(studio.OpenDocumentTabAsync(new(BookSide.Revision,css)));Check(studio.CodeEditors["Revision:"+css].IsReadOnly&&studio.CodeEditors["Revision:"+css].SelectionStart==7&&studio.CodeEditors["Revision:"+css].SelectionLength==3&&studio.State.ViewFor(BookSide.Revision,css).Selection==cssSelection);Pump(studio.OpenDocumentTabAsync(new(BookSide.Revision,"second.xhtml")));Check(studio.CodeEditors["Revision:second.xhtml"].Text==draft&&studio.CodeEditors["Revision:second.xhtml"].SelectionStart==12&&other.Draft=="<invalid");studio.CloseTestSession();
});
Test("Docking context transactions capture and restore reading once across nested region and visibility changes", () =>
{
    var studio=new StudioWindow("edit",false);studio.Show();Pump(studio.LoadBookAsync(BookSide.Revision,NavigationBook()));Pump(studio.ExecuteAsync("view-code"));var editor=studio.CodeEditors["Revision:book.xhtml"];editor.Select(12,4);var before=editor.Text;var changing=0;var changed=0;studio.ToolDock!.LayoutChanging+=()=>changing++;studio.ToolDock.LayoutMutationCompleted+=()=>changed++;
    using(studio.ToolDock.BeginLayoutChange()){studio.ToolDock.Dock("find",DockRegion.Left);studio.ToolDock.Float("validation");studio.ToolDock.Pin("find",true);}Check(changing==1&&changed==1&&ReferenceEquals(editor,studio.CodeEditors["Revision:book.xhtml"])&&editor.Text==before&&editor.SelectionStart==12&&editor.SelectionLength==4);studio.CloseTestSession();
});

Test("Project and saved workspace layouts restore dock groups hidden pins and floating bounds with retained control instances", () =>
{
    var studio=new StudioWindow("compare",false);studio.Show();Pump(studio.LoadBookAsync(BookSide.Original,NavigationBook()));Pump(studio.LoadBookAsync(BookSide.Revision,NavigationBook()));Pump(studio.ExecuteAsync("current-html"));Pump(studio.ExecuteAsync("view-code"));var find=studio.FindControl<TextBox>("StudioFind")!;var original=studio.Session.Project.Before!.Resources.ToDictionary(r=>r.Key,r=>r.Value.ToArray());
    Pump(studio.ChangeToolDockAsync("left","validation"));Pump(studio.ChangeToolDockAsync("pin","validation"));Pump(studio.ChangeToolDockAsync("hide","inspector"));Pump(studio.ChangeToolDockAsync("float","find"));var floating=studio.ToolDock!.FloatingWindow("find")!;floating.Position=new(110,90);floating.Width=610;floating.Height=410;studio.UpdateLayout();Pump(studio.ExecuteAsync("layout-save"));var path=Path.Combine(temp,"project-docking-state.bookproof");Pump(studio.SaveProjectToAsync(path));
    Pump(studio.ExecuteAsync("layout-reset"));Check(!studio.ToolDock.IsFloating("find")&&!studio.ToolDock.IsHidden("inspector")&&studio.ToolDock.RegionFor("validation")==DockRegion.Bottom);Pump(studio.ExecuteAsync("layout-compare"));Check(studio.ToolDock.IsFloating("find")&&studio.ToolDock.IsHidden("inspector")&&studio.ToolDock.IsPinned("validation")&&studio.ToolDock.RegionFor("validation")==DockRegion.Left&&ReferenceEquals(find,studio.FindControl<TextBox>("StudioFind")));
    studio.CloseTestSession();var reopened=new StudioWindow("edit",false);reopened.Show();Pump(reopened.LoadProjectLiveAsync(path));Check(reopened.ToolDock!.IsFloating("find")&&reopened.ToolDock.IsHidden("inspector")&&reopened.ToolDock.IsPinned("validation")&&reopened.ToolDock.RegionFor("validation")==DockRegion.Left&&reopened.State.LayoutPresets[WorkspaceLayoutKind.Compare].Docking!=null&&original.All(r=>reopened.Session.Project.Before!.Resources[r.Key].SequenceEqual(r.Value)));var restored=reopened.ToolDock.FloatingWindow("find")!;Check(restored.Width<=610&&restored.Height<=410&&restored.Position.X>=0&&restored.Position.Y>=0);reopened.CloseTestSession();
});
Test("Floating tools fit new monitor work areas and retain source data while multiple tool returns preserve logical group order", () =>
{
    var studio=new StudioWindow("compare",false);studio.Show();Pump(studio.LoadBookAsync(BookSide.Original,NavigationBook()));Pump(studio.LoadBookAsync(BookSide.Revision,NavigationBook()));Pump(studio.ExecuteAsync("view-code"));var source=studio.CodeEditors["Revision:book.xhtml"];source.Text+="<!-- monitor layout keeps draft -->";var draft=source.Text;var tabs=studio.FindControl<TabControl>("StudioToolTabs")!;var order=tabs.Items.OfType<TabItem>().Select(tab=>tab.Tag as string).ToArray();Pump(studio.ChangeToolDockAsync("float","find"));Pump(studio.ChangeToolDockAsync("float","validation"));var find=studio.ToolDock!.FloatingWindow("find")!;var validation=studio.ToolDock.FloatingWindow("validation")!;find.Position=new(50000,-50000);studio.ToolDock.EnsureFloatingReachable([new(0,0,800,600)]);Check(find.Position.X>=0&&find.Position.X<800&&find.Position.Y>=0&&find.Position.Y<600&&find.Width<=800&&find.Height<=600&&source.Text==draft);find.Close();validation.Close();Dispatcher.UIThread.RunJobs();Check(tabs.Items.OfType<TabItem>().Select(tab=>tab.Tag as string).SequenceEqual(order)&&source.Text==draft&&ReferenceEquals(source,studio.CodeEditors["Revision:book.xhtml"]));studio.CloseTestSession();
});

Test("Closing floating production tools returns them to their original group slot once and retains live controls and draft selection", () =>
{
    var studio=new StudioWindow("compare",false);studio.Show();Pump(studio.LoadBookAsync(BookSide.Original,NavigationBook()));Pump(studio.LoadBookAsync(BookSide.Revision,NavigationBook()));Pump(studio.ExecuteAsync("current-html"));Pump(studio.ExecuteAsync("view-code"));var editor=studio.CodeEditors["Revision:book.xhtml"];editor.Text+="<!-- float close keeps draft -->";editor.Select(12,4);var draft=editor.Text;var tabs=studio.FindControl<TabControl>("StudioToolTabs")!;var order=tabs.Items.OfType<TabItem>().Select(tab=>tab.Tag as string).ToArray();var find=studio.FindControl<TextBox>("StudioFind")!;
    for(var attempt=0;attempt<3;attempt++)
    {Pump(studio.ExecuteAsync("tool:float:find"));var window=studio.ToolDock!.FloatingWindow("find")!;Pump(studio.ExecuteAsync("tool:float:find"));Check(ReferenceEquals(window,studio.ToolDock.FloatingWindow("find")));window.Close();Dispatcher.UIThread.RunJobs();Check(!studio.ToolDock.IsFloating("find")&&tabs.Items.OfType<TabItem>().Select(tab=>tab.Tag as string).SequenceEqual(order)&&ReferenceEquals(find,studio.FindControl<TextBox>("StudioFind"))&&editor.Text==draft&&editor.SelectionStart==12&&editor.SelectionLength==4);}
    studio.CloseTestSession();
});
Test("Canceled owner closing keeps floating tool redocking active and search exposes every pane action without pointer dragging", () =>
{
    var studio=new StudioWindow("edit",false);studio.Show();Pump(studio.LoadBookAsync(BookSide.Revision,NavigationBook()));var buffer=studio.Session.Open(BookSide.Revision,"book.xhtml");studio.Session.UpdateDraft(buffer,buffer.Draft+"<!-- canceled owner close -->");studio.ConfirmChoiceOverride=()=>Task.FromResult("cancel");
    foreach(var action in new[]{"show","left","right","bottom","float","pin","hide"})Check(studio.SearchCommandsFor(action+" find").Any(match=>match.Id=="tool:"+action+":find"));
    Pump(studio.ExecuteAsync("tool:float:find"));var window=studio.ToolDock!.FloatingWindow("find")!;studio.Close();Dispatcher.UIThread.RunJobs();Check(studio.IsVisible&&window.IsVisible&&buffer.Modified);window.Close();Dispatcher.UIThread.RunJobs();Check(!studio.ToolDock.IsFloating("find")&&!studio.ToolDock.IsHidden("find")&&buffer.Modified);Pump(studio.ExecuteAsync("tool:right:find"));Check(studio.ToolDock.RegionFor("find")==DockRegion.Right);Pump(studio.ExecuteAsync("tool:hide:find"));Check(studio.ToolDock.IsHidden("find"));Pump(studio.ExecuteAsync("tool:show:find"));Check(!studio.ToolDock.IsHidden("find"));studio.CloseTestSession();
});

Test("Docked hidden and floating Find keeps live draft search controls and result navigation connected", () =>
{
    var studio=new StudioWindow("compare",false);studio.Show();var original=NavigationBook();var bytes=original.Resources.ToDictionary(r=>r.Key,r=>r.Value.ToArray());Pump(studio.LoadBookAsync(BookSide.Original,original));Pump(studio.LoadBookAsync(BookSide.Revision,NavigationBook()));Pump(studio.ExecuteAsync("current-html"));Pump(studio.ExecuteAsync("view-code"));var buffer=studio.Session.Open(BookSide.Revision,"book.xhtml");studio.Session.UpdateDraft(buffer,buffer.Draft+"<!-- unique-floating-needle -->");var field=studio.FindControl<TextBox>("StudioFind")!;var results=studio.FindControl<ListBox>("StudioFindResults")!;
    Pump(studio.ChangeToolDockAsync("left","find"));RunFind(studio,"unique-floating-needle",0);Check(results.ItemCount==1&&ReferenceEquals(field,studio.FindControl<TextBox>("StudioFind")));
    Pump(studio.ChangeToolDockAsync("float","find"));field.Text="judgement";Dispatcher.UIThread.RunJobs();Pump(studio.FindTask);Check(results.ItemCount>0&&studio.ToolDock!.FloatingWindow("find")!.GetVisualDescendants().Contains(field));
    field.Text="new-hidden-needle";Dispatcher.UIThread.RunJobs();Pump(studio.FindTask);Pump(studio.ChangeToolDockAsync("hide","find"));studio.Session.UpdateDraft(buffer,buffer.Draft+"<!-- new-hidden-needle -->");Pump(studio.ExecuteAsync("focus-find"));Pump(studio.FindTask);Check(results.ItemCount==1&&buffer.Modified&&buffer.Draft.Contains("unique-floating-needle")&&bytes.All(r=>original.Resources[r.Key].SequenceEqual(r.Value)),$"Hidden Find result count {results.ItemCount}, {studio.State.ActiveSide}/{studio.State.ActivePath}, complete={studio.FindTask.IsCompleted}, status={studio.FindControl<TextBlock>("StudioFindStatus")!.Text}");studio.CloseTestSession();
});
Test("Visible floating Find refreshes after project replacement with identical paths and unchanged session version", () =>
{
    var first=NavigationBook();var second=NavigationBook();Pump(first.ReplaceDocumentSourceAsync("book.xhtml",first.GetDocumentSource("book.xhtml").Replace("judgement","first-project-needle")));var paths=new[]{Path.Combine(temp,"find-first-project.bookproof"),Path.Combine(temp,"find-second-project.bookproof")};
    for(var index=0;index<paths.Length;index++)
    {var project=new ReviewProject {After=index==0?first:second,Workspace=new() {Mode=WorkMode.Edit,Editor=EditorView.Code,ActiveSide=BookSide.Revision,ActivePath="book.xhtml",Docking=WorkspaceDockingState.Normalize(null)}};project.Workspace.Docking.Panes["find"].Floating=true;Pump(project.SaveAsync(paths[index]));}
    var studio=new StudioWindow("edit",false);studio.Show();Pump(studio.LoadProjectLiveAsync(paths[0]));RunFind(studio,"first-project-needle",0);var list=studio.FindControl<ListBox>("StudioFindResults")!;Check(list.ItemCount>0);var version=studio.Session.ChangeVersion;Pump(studio.LoadProjectLiveAsync(paths[1],confirmReplacement:true));Pump(studio.FindTask);Check(studio.Session.ChangeVersion==version&&studio.ToolDock!.IsFloating("find")&&list.ItemCount==0);studio.CloseTestSession();
});

Test("Floating validation remains connected to profile findings and command shortcuts across project writes", () =>
{
    var studio=new StudioWindow("compare",false);studio.Show();Pump(studio.LoadBookAsync(BookSide.Original,NavigationBook()));Pump(studio.LoadBookAsync(BookSide.Revision,NavigationBook()));Pump(studio.ExecuteAsync("validation"));var problems=studio.FindControl<ListBox>("StudioProblems")!;var content=studio.ToolDock!.ContentFor("validation");Pump(studio.ChangeToolDockAsync("float","validation"));studio.Session.Project.Profile.AllowedElements.Remove("p");studio.Session.Touch();Pump(studio.ExecuteAsync("validation"));Check(problems.ItemCount>0&&ReferenceEquals(content,studio.ToolDock.ContentFor("validation")));
    var path=Path.Combine(temp,"floating-shortcut-save.bookproof");Pump(studio.SaveProjectToAsync(path));var buffer=studio.Session.Open(BookSide.Revision,"book.xhtml");studio.Session.UpdateDraft(buffer,buffer.Draft+"<!-- floating shortcut save -->");var window=studio.ToolDock.FloatingWindow("validation")!;window.KeyPress(Key.S,RawInputModifiers.Control,PhysicalKey.S,"s");window.KeyRelease(Key.S,RawInputModifiers.Control,PhysicalKey.S,"s");Pump(studio.FloatingToolCommandTask);var reading=ReviewProject.LoadAsync(path);Pump(reading);Check(reading.GetAwaiter().GetResult().After!.GetDocumentSource("book.xhtml").Contains("floating shortcut save")&&window.IsVisible&&window.IsEnabled&&ReferenceEquals(content,studio.ToolDock.ContentFor("validation")));studio.CloseTestSession();
});
Test("Floating tool file-write locks block layout mutations and redocking close until the snapshot finishes", () =>
{
    var studio=new StudioWindow("edit",false);studio.Show();Pump(studio.LoadBookAsync(BookSide.Revision,NavigationBook()));Pump(studio.ChangeToolDockAsync("float","find"));var window=studio.ToolDock!.FloatingWindow("find")!;var gate=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);studio.ProjectSaveOverride=async(project,path)=>{await gate.Task;await project.SaveAsync(path);};var task=studio.SaveProjectToAsync(Path.Combine(temp,"floating-input-lock.bookproof"));Check(!window.IsEnabled);Pump(studio.ChangeToolDockAsync("hide","find"));window.Close();Check(window.IsVisible&&studio.ToolDock.IsFloating("find"));gate.SetResult();Pump(task);Check(window.IsEnabled&&window.IsVisible&&studio.ToolDock.IsFloating("find"));studio.CloseTestSession();
});

Test("Production tool docking moves real panes keeps content instances and supports hiding pinning and floating without changing drafts", () =>
{
    var studio=new StudioWindow("compare",false);studio.Show();Pump(studio.LoadBookAsync(BookSide.Original,NavigationBook()));Pump(studio.LoadBookAsync(BookSide.Revision,NavigationBook()));Pump(studio.ExecuteAsync("current-html"));Pump(studio.ExecuteAsync("view-code"));var source=studio.CodeEditors["Revision:book.xhtml"];source.Text+="<!-- retained during docking -->";source.Select(16,4);var draft=source.Text;var find=studio.FindControl<TextBox>("StudioFind")!;var tree=studio.FindControl<TreeView>("StudioBookTree")!;var correction=studio.FindControl<TextBox>("StudioAfterChange")!;
    Pump(studio.ChangeToolDockAsync("left","find"));Pump(studio.ExecuteAsync("focus-find"));Check(studio.ToolDock!.RegionFor("find")==DockRegion.Left&&ReferenceEquals(find,studio.FindControl<TextBox>("StudioFind"))&&find.IsFocused&&ReferenceEquals(source,studio.CodeEditors["Revision:book.xhtml"]));
    Pump(studio.ChangeToolDockAsync("right","book"));Pump(studio.ChangeToolDockAsync("pin","book"));Check(studio.ToolDock.IsPinned("book")&&studio.State.InspectorPinned&&ReferenceEquals(tree,studio.FindControl<TreeView>("StudioBookTree")));
    Pump(studio.ChangeToolDockAsync("float","correction"));var floating=studio.ToolDock.FloatingWindow("correction")!;Check(floating.IsVisible&&floating.Classes.Contains("studio")&&floating.GetVisualDescendants().Contains(correction));Pump(studio.ChangeToolDockAsync("hide","correction"));Check(studio.ToolDock.IsHidden("correction"));Pump(studio.ExecuteAsync("focus-correction"));Check(!studio.ToolDock.IsHidden("correction")&&ReferenceEquals(correction,studio.FindControl<TextBox>("StudioAfterChange"))&&studio.Session.Open(BookSide.Revision,"book.xhtml").Draft==draft&&studio.CodeEditors["Revision:book.xhtml"].SelectionStart==16&&studio.CodeEditors["Revision:book.xhtml"].SelectionLength==4);studio.CloseTestSession();
});
Test("Production tool docking preserves default hierarchy and reveals hidden panes by their stable identities after region changes", () =>
{
    var studio=new StudioWindow("edit",false);studio.Show();Pump(studio.LoadBookAsync(BookSide.Revision,NavigationBook()));Check(studio.ToolDock!=null&&studio.ToolDock.Count(DockRegion.Left)==2&&studio.ToolDock.RegionFor("inspector")==DockRegion.Right);var inspector=studio.FindControl<TabControl>("StudioInspectorTabs")!;var dock=studio.ToolDock!;
    foreach(var id in new[]{"changes","book","inspector","validation","find","pdf-alignment"}){Pump(studio.ChangeToolDockAsync("hide",id));Check(dock.IsHidden(id));Pump(studio.ExecuteAsync("focus-"+id));Check(!dock.IsHidden(id));}
    Pump(studio.ChangeToolDockAsync("bottom","inspector"));Pump(studio.ExecuteAsync("focus-inspector"));Check(ReferenceEquals(inspector,studio.FindControl<TabControl>("StudioInspectorTabs"))&&dock.IsSelected("inspector"));studio.CloseTestSession();
});

Test("Document tab reordering retains source editor identity selection focus and all valid or invalid drafts", () =>
{
    var studio=new StudioWindow("edit",false);studio.Show();var book=NavigationBook();var bytes=book.Resources.ToDictionary(r=>r.Key,r=>r.Value.ToArray());Pump(studio.LoadBookAsync(BookSide.Revision,book));Pump(studio.ExecuteAsync("current-html"));Pump(studio.ExecuteAsync("view-code"));var source=studio.CodeEditors["Revision:book.xhtml"];source.Text+="<!-- reorder draft -->";source.Select(18,4);source.TextArea.Focus();var sibling=studio.Session.Open(BookSide.Revision,"second.xhtml");studio.Session.UpdateDraft(sibling,"<invalid");var draft=source.Text;var prompts=0;studio.CloseDocumentChoiceOverride=_=>{prompts++;return Task.FromResult("cancel");};
    Pump(studio.MoveDocumentTabAsync(new(BookSide.Revision,"book.xhtml"),1));Check(studio.State.OpenDocuments[BookSide.Revision].SequenceEqual(new[]{"second.xhtml","book.xhtml"})&&ReferenceEquals(source,studio.CodeEditors["Revision:book.xhtml"])&&source.SelectionStart==18&&source.SelectionLength==4&&source.IsKeyboardFocusWithin&&source.Text==draft&&sibling.Draft=="<invalid"&&prompts==0);
    studio.KeyPress(Key.PageUp,RawInputModifiers.Control|RawInputModifiers.Shift,PhysicalKey.PageUp,null);studio.KeyRelease(Key.PageUp,RawInputModifiers.Control|RawInputModifiers.Shift,PhysicalKey.PageUp,null);Pump(studio.DocumentTabActionTask);Check(studio.State.OpenDocuments[BookSide.Revision].SequenceEqual(new[]{"book.xhtml","second.xhtml"})&&ReferenceEquals(source,studio.CodeEditors["Revision:book.xhtml"])&&bytes.All(r=>book.Resources[r.Key].SequenceEqual(r.Value)));
    var tab=studio.DocumentTabs.Items.OfType<TabItem>().First();tab.ContextMenu!.Items.OfType<MenuItem>().Single(item=>item.Header as string=="Move tab right").RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));Pump(studio.DocumentTabActionTask);Check(studio.State.OpenDocuments[BookSide.Revision][1]=="book.xhtml"&&source.Text==draft&&sibling.Draft=="<invalid");studio.CloseTestSession();
});
Test("Document tab title dragging changes order without changing the active document or applying content", () =>
{
    var studio=new StudioWindow("edit",false);studio.Show();Pump(studio.LoadBookAsync(BookSide.Revision,NavigationBook()));Pump(studio.ExecuteAsync("current-html"));Pump(studio.ExecuteAsync("view-code"));studio.UpdateLayout();var first=studio.DocumentTabs.Items.OfType<TabItem>().First();var last=studio.DocumentTabs.Items.OfType<TabItem>().Last();var title=(TextBlock)first.Header!;var from=title.TranslatePoint(new(8,title.Bounds.Height/2),studio)!.Value;var to=last.TranslatePoint(new(last.Bounds.Width-8,last.Bounds.Height/2),studio)!.Value;var editor=studio.CodeEditors["Revision:book.xhtml"];
    studio.MouseDown(from,MouseButton.Left);studio.MouseMove(to);studio.MouseUp(to,MouseButton.Left);Pump(studio.DocumentTabActionTask);Check(studio.State.OpenDocuments[BookSide.Revision].SequenceEqual(new[]{"second.xhtml","book.xhtml"})&&studio.State.ActivePath=="book.xhtml"&&ReferenceEquals(editor,studio.CodeEditors["Revision:book.xhtml"])&&!studio.Session.HasDrafts);studio.CloseTestSession();
});
Test("Document tab opening restores cached selection keeps unrelated drafts and persists independent reordered groups", () =>
{
    var studio=new StudioWindow("compare",false);studio.Show();Pump(studio.LoadBookAsync(BookSide.Original,NavigationBook()));Pump(studio.LoadBookAsync(BookSide.Revision,NavigationBook()));Pump(studio.ExecuteAsync("current-html"));Pump(studio.ExecuteAsync("view-code"));var buffer=studio.Session.Open(BookSide.Revision,"book.xhtml");studio.CodeEditors["Revision:book.xhtml"].Select(12,5);var selected=studio.State.ViewFor(BookSide.Revision,"book.xhtml");Pump(studio.CloseDocumentTabAsync(new(BookSide.Revision,"book.xhtml")));var sibling=studio.Session.Open(BookSide.Revision,"second.xhtml");studio.Session.UpdateDraft(sibling,"<invalid");var prompts=0;studio.CloseDocumentChoiceOverride=_=>{prompts++;return Task.FromResult("cancel");};Pump(studio.OpenDocumentTabAsync(new(BookSide.Revision,"book.xhtml")));Check(prompts==0&&studio.CodeEditors["Revision:book.xhtml"].SelectionStart==12&&studio.CodeEditors["Revision:book.xhtml"].SelectionLength==5&&sibling.Draft=="<invalid"&&!buffer.Modified);
    sibling.Discard();Pump(studio.ReorderDocumentTabAsync(new(BookSide.Revision,"book.xhtml"),0));Pump(studio.ReorderDocumentTabAsync(new(BookSide.Original,"second.xhtml"),0));var revision=studio.State.OpenDocuments[BookSide.Revision].ToArray();var original=studio.State.OpenDocuments[BookSide.Original].ToArray();var path=Path.Combine(temp,"reordered-tabs.bookproof");Pump(studio.SaveProjectToAsync(path));Pump(studio.LoadProjectLiveAsync(path));Check(studio.State.OpenDocuments[BookSide.Revision].SequenceEqual(revision)&&studio.State.OpenDocuments[BookSide.Original].SequenceEqual(original));studio.CloseTestSession();
});

Test("Document close controls retain full source identity and close inactive clean tabs without changing the active draft", () =>
{
    var studio=new StudioWindow("compare",false);studio.Show();var original=NavigationBook();var bytes=original.Resources.ToDictionary(r=>r.Key,r=>r.Value.ToArray());Pump(studio.LoadBookAsync(BookSide.Original,original));Pump(studio.LoadBookAsync(BookSide.Revision,NavigationBook()));Pump(studio.ExecuteAsync("current-html"));Pump(studio.ExecuteAsync("view-code"));var buffer=studio.Session.Open(BookSide.Revision,"book.xhtml");studio.Session.UpdateDraft(buffer,buffer.Draft+"<!-- keep active draft -->");var draft=buffer.Draft;var editor=studio.CodeEditors["Revision:book.xhtml"];editor.Select(12,4);var prompts=0;studio.CloseDocumentChoiceOverride=_=>{prompts++;return Task.FromResult("cancel");};
    var tab=studio.DocumentTabs.Items.OfType<TabItem>().Single(tab=>tab.Tag is DocumentLocation location&&location.Path=="second.xhtml");var close=tab.GetVisualDescendants().OfType<Button>().Single(button=>button.Name=="CloseDocumentButton");Check(close.IsVisible&&Avalonia.Automation.Peers.ControlAutomationPeer.CreatePeerForElement(close)!.GetName().Contains("Revision document second.xhtml"));close.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Pump(studio.DocumentTabActionTask);
    Check(prompts==0&&studio.State.ActivePath=="book.xhtml"&&buffer.Modified&&buffer.Draft==draft&&studio.CodeEditors["Revision:book.xhtml"].SelectionStart==12&&studio.CodeEditors["Revision:book.xhtml"].SelectionLength==4&&!studio.State.OpenDocuments[BookSide.Revision].Contains("second.xhtml")&&bytes.All(r=>original.Resources[r.Key].SequenceEqual(r.Value)));studio.CloseTestSession();
});
Test("Document close cancel discard save and failed save preserve unrelated drafts and never remove EPUB resources", () =>
{
    var studio=new StudioWindow("edit",false);studio.Show();var book=NavigationBook();Pump(studio.LoadBookAsync(BookSide.Revision,book));Pump(studio.ExecuteAsync("current-html"));Pump(studio.ExecuteAsync("view-code"));var buffer=studio.Session.Open(BookSide.Revision,"book.xhtml");var baseline=buffer.Draft;studio.Session.UpdateDraft(buffer,baseline+"<!-- close choices -->");var sibling=studio.Session.Open(BookSide.Revision,"second.xhtml");studio.Session.UpdateDraft(sibling,"<invalid");var draft=buffer.Draft;
    studio.CloseDocumentChoiceOverride=_=>Task.FromResult("cancel");Pump(studio.CloseDocumentTabAsync(new(BookSide.Revision,"book.xhtml")));Check(buffer.Draft==draft&&studio.State.OpenDocuments[BookSide.Revision].Contains("book.xhtml")&&sibling.Draft=="<invalid");
    var saved=Path.Combine(temp,"tab-close-save.bookproof");sibling.Discard();Pump(studio.SaveProjectToAsync(saved));studio.Session.UpdateDraft(buffer,buffer.Draft+"<!-- save failure stays open -->");studio.Session.UpdateDraft(sibling,"<invalid");studio.CloseDocumentChoiceOverride=_=>Task.FromResult("save");Pump(studio.CloseDocumentTabAsync(new(BookSide.Revision,"book.xhtml")));Check(buffer.Modified&&studio.State.OpenDocuments[BookSide.Revision].Contains("book.xhtml")&&sibling.Draft=="<invalid");
    studio.CloseDocumentChoiceOverride=_=>Task.FromResult("discard");Pump(studio.CloseDocumentTabAsync(new(BookSide.Revision,"book.xhtml")));Check(!buffer.Modified&&sibling.Modified&&sibling.Draft=="<invalid"&&book.Resources.ContainsKey("book.xhtml")&&!studio.State.OpenDocuments[BookSide.Revision].Contains("book.xhtml"));
    sibling.Discard();studio.ActivateBookSource(BookSide.Revision,"book.xhtml");Pump(studio.RefreshLiveAsync());Pump(studio.ExecuteAsync("view-code"));studio.Session.UpdateDraft(buffer,buffer.Draft+"<!-- saved before closing -->");studio.CloseDocumentChoiceOverride=_=>Task.FromResult("save");Pump(studio.CloseDocumentTabAsync(new(BookSide.Revision,"book.xhtml")));Check(!studio.Session.HasDrafts&&!studio.State.OpenDocuments[BookSide.Revision].Contains("book.xhtml")&&studio.Session.Project.After!.GetDocumentSource("book.xhtml").Contains("saved before closing"));var reading=ReviewProject.LoadAsync(saved);Pump(reading);Check(reading.GetAwaiter().GetResult().After!.GetDocumentSource("book.xhtml").Contains("saved before closing"));studio.CloseTestSession();
});
Test("Document close rejects a changed prompt context and supports keyboard closing the last tab without reopening it", () =>
{
    var studio=new StudioWindow("edit",false);studio.Show();Pump(studio.LoadBookAsync(BookSide.Revision,NavigationBook()));Pump(studio.ExecuteAsync("current-html"));Pump(studio.ExecuteAsync("view-code"));var buffer=studio.Session.Open(BookSide.Revision,"book.xhtml");studio.Session.UpdateDraft(buffer,buffer.Draft+"<!-- first draft -->");studio.CloseDocumentChoiceOverride=_=>{studio.Session.UpdateDraft(buffer,buffer.Draft+"<!-- changed while prompting -->");return Task.FromResult("discard");};Pump(studio.CloseDocumentTabAsync(new(BookSide.Revision,"book.xhtml")));Check(buffer.Modified&&buffer.Draft.Contains("changed while prompting")&&studio.State.OpenDocuments[BookSide.Revision].Contains("book.xhtml")&&studio.GlobalStatus.Text!.Contains("changed"));buffer.Discard();
    Pump(studio.CloseDocumentTabAsync(new(BookSide.Revision,"second.xhtml")));var editor=studio.CodeEditors["Revision:book.xhtml"];editor.TextArea.Focus();studio.KeyPress(Key.W,RawInputModifiers.Control,PhysicalKey.W,"w");studio.KeyRelease(Key.W,RawInputModifiers.Control,PhysicalKey.W,"w");Pump(studio.DocumentTabActionTask);Check(studio.DocumentTabs.Items.Count==0&&studio.State.ActivePath==null&&studio.State.OpenDocuments[BookSide.Revision].Count==0&&studio.Session.Project.After!.Resources.ContainsKey("book.xhtml")&&studio.EditorHost.GetVisualDescendants().OfType<TextBlock>().Any(text=>text.Text!.Contains("No document open")));
    var path=Path.Combine(temp,"closed-document-view.bookproof");Pump(studio.SaveProjectToAsync(path));Pump(studio.LoadProjectLiveAsync(path));Check(studio.DocumentTabs.Items.Count==0&&studio.State.ActivePath==null);studio.ActivateBookSource(BookSide.Revision,"book.xhtml");Pump(studio.RefreshLiveAsync());Check(studio.DocumentTabs.Items.Count==1&&studio.State.OpenDocuments[BookSide.Revision].SequenceEqual(new[]{"book.xhtml"}));studio.CloseTestSession();
});

Test("Versioned workspace restores independent open HTML CSS tabs and inactive selections then clears only replaced-book tabs", () =>
{
    var seed=new EditingSession(new ReviewProject {After=NavigationBook()});Pump(seed.ModifyStyleAsync(BookStyles.Defaults[0] with {Properties=new() {["font-size"]="12pt"}}));var book=seed.Project.After!;var css=book.Resources.Keys.Single(path=>path.EndsWith(".css",StringComparison.OrdinalIgnoreCase));var original=NavigationBook();var bytes=book.Resources.ToDictionary(r=>r.Key,r=>r.Value.ToArray());var studio=new StudioWindow("compare",false);studio.Show();Pump(studio.LoadBookAsync(BookSide.Original,original));Pump(studio.LoadBookAsync(BookSide.Revision,book));Pump(studio.ExecuteAsync("current-html"));
    studio.State.OpenDocuments[BookSide.Revision]=["nav.xhtml",css,"book.xhtml","nav.xhtml","missing.xhtml"];studio.State.OpenDocuments[BookSide.Original]=["second.xhtml","book.xhtml"];studio.State.ViewFor(BookSide.Revision,"nav.xhtml").Editor=EditorView.Code;Pump(studio.RefreshLiveAsync());
    string[] Tabs(StudioWindow window)=>window.DocumentTabs.Items.OfType<TabItem>().Select(tab=>((DocumentLocation)tab.Tag!).Path).ToArray();Check(Tabs(studio).SequenceEqual(new[]{"nav.xhtml",css,"book.xhtml"}));
    studio.ActivateBookSource(BookSide.Revision,"nav.xhtml");Pump(studio.RefreshLiveAsync());var nav=studio.CodeEditors["Revision:nav.xhtml"];nav.Select(12,4);nav.TextArea.Focus();studio.ActivateBookSource(BookSide.Revision,css);Pump(studio.RefreshLiveAsync());Check(studio.CodeEditors["Revision:"+css].IsReadOnly&&Tabs(studio).Contains("nav.xhtml"));studio.ActivateBookSource(BookSide.Revision,"book.xhtml");Pump(studio.RefreshLiveAsync());studio.ActivateBookSource(BookSide.Original,"book.xhtml");Pump(studio.RefreshLiveAsync());Check(Tabs(studio).SequenceEqual(new[]{"second.xhtml","book.xhtml"}));
    var path=Path.Combine(temp,"versioned-open-documents.bookproof");Pump(studio.SaveProjectToAsync(path));studio.CloseTestSession();var reopened=new StudioWindow("edit",false);reopened.Show();Pump(reopened.LoadProjectLiveAsync(path));Check(Tabs(reopened).SequenceEqual(new[]{"second.xhtml","book.xhtml"})&&reopened.State.OpenDocuments[BookSide.Revision].SequenceEqual(new[]{"nav.xhtml",css,"book.xhtml"}));
    reopened.ActivateBookSource(BookSide.Revision,"nav.xhtml");Pump(reopened.RefreshLiveAsync());Check(Tabs(reopened).SequenceEqual(new[]{"nav.xhtml",css,"book.xhtml"})&&reopened.CodeEditors["Revision:nav.xhtml"].SelectionStart==12&&reopened.CodeEditors["Revision:nav.xhtml"].SelectionLength==4&&bytes.All(r=>reopened.Session.Project.After!.Resources[r.Key].SequenceEqual(r.Value)));
    Pump(reopened.LoadBookAsync(BookSide.Revision,NavigationBook()));Check(Tabs(reopened).SequenceEqual(new[]{"book.xhtml","second.xhtml"})&&reopened.State.OpenDocuments[BookSide.Original].SequenceEqual(new[]{"second.xhtml","book.xhtml"}));reopened.CloseTestSession();
});

Test("Accessible command names identify active Code Design and Split independently of tooltips and name focused source owners", () =>
{
    var studio=new StudioWindow("compare",false);studio.Show();Check(new[]{"view-code","view-design","view-split"}.SelectMany(id=>studio.Commands[id]).All(control=>!Avalonia.Automation.AutomationProperties.GetName(control)!.Contains("(active)")));Pump(studio.LoadBookAsync(BookSide.Original,NavigationBook()));Pump(studio.LoadBookAsync(BookSide.Revision,NavigationBook()));
    foreach(var view in new[]{EditorView.Code,EditorView.Split,EditorView.Design})
    {
        Pump(studio.ExecuteAsync("view-"+view.ToString().ToLowerInvariant()));
        foreach(var candidate in new[]{EditorView.Code,EditorView.Split,EditorView.Design})
        {
            var control=studio.Commands["view-"+candidate.ToString().ToLowerInvariant()].OfType<Button>().Single();ToolTip.SetTip(control,null);var peer=Avalonia.Automation.Peers.ControlAutomationPeer.CreatePeerForElement(control)!;
            Check(peer.GetName()==candidate+" view"+(candidate==view?" (active)":"")&&peer.GetHelpText().Contains("preserve drafts")&&peer.GetHelpText().Contains("Active view.")==(candidate==view));
        }
        if(view!=EditorView.Design)
        {
            var editor=studio.CodeEditors["Revision:book.xhtml"];var peer=Avalonia.Automation.Peers.ControlAutomationPeer.CreatePeerForElement(editor)!;var area=Avalonia.Automation.Peers.ControlAutomationPeer.CreatePeerForElement(editor.TextArea)!;Check(peer.GetName()=="Revision source code · book.xhtml · Editable draft"&&area.GetName()==peer.GetName());
        }
    }
    studio.ActivateBookSource(BookSide.Original,"book.xhtml");Pump(studio.ExecuteAsync("view-code"));Check(Avalonia.Automation.Peers.ControlAutomationPeer.CreatePeerForElement(studio.CodeEditors["Original:book.xhtml"])!.GetName().Contains("Read-only"));
    studio.PdfRenderer=new PdfPageCache((_,page)=>PdfPng(80+page));Pump(studio.LoadLivePdfAsync(File.ReadAllBytes(Path.Combine(root,"samples/source.pdf")),"accessible-scan.pdf"));Pump(studio.ExecuteAsync("three-way"));studio.ActivatePdfSource();Check(new[]{"view-code","view-design","view-split"}.SelectMany(id=>studio.Commands[id]).All(control=>!control.IsVisible&&!Avalonia.Automation.AutomationProperties.GetName(control)!.Contains("(active)")));studio.CloseTestSession();
});
Test("Accessible icon commands retain meaningful automation peer names with tooltips removed across ribbon panels and live PDF controls", () =>
{
    var studio=(StudioWindow)BookProof.App.App.CreateMainWindow(["--demo"]);studio.Show();Dispatcher.UIThread.RunJobs();Pump(studio.StartupTask);Pump(studio.ExecuteAsync("three-way"));var count=0;
    foreach(var theme in new[]{"theme-light","theme-dark"})foreach(var index in Enumerable.Range(1,studio.Ribbon.Items.Count-1))
    {
        Pump(studio.ExecuteAsync(theme));studio.Ribbon.SelectedIndex=index;studio.UpdateLayout();Dispatcher.UIThread.RunJobs();
        var commands=studio.Commands.Values.SelectMany(controls=>controls).OfType<Button>().ToHashSet();
        foreach(var button in studio.GetVisualDescendants().OfType<Button>().Where(button=>commands.Contains(button)&&button.GetVisualDescendants().OfType<Avalonia.Controls.Shapes.Path>().Any()))
        {
            ToolTip.SetTip(button,null);var peer=Avalonia.Automation.Peers.ControlAutomationPeer.CreatePeerForElement(button);var name=peer?.GetName();Check(!string.IsNullOrWhiteSpace(name)&&name.Length>=3,$"Unnamed icon command {button.Tag??button.Name??button.GetType().Name}");count++;
        }
    }
    Check(count>=40,"Too few live icon controls were audited");studio.CloseTestSession();
});

Test("Document states expose active sources read-only roles and dirty invalid drafts without changing inputs or losing selection", () =>
{
    var studio=new StudioWindow("compare",false);studio.Show();var original=NavigationBook();var revision=NavigationBook();var bytes=original.Resources.ToDictionary(r=>r.Key,r=>r.Value.ToArray());Pump(studio.LoadBookAsync(BookSide.Original,original));Pump(studio.LoadBookAsync(BookSide.Revision,revision));studio.State.ViewFor(BookSide.Original,"book.xhtml").Editor=EditorView.Code;Pump(studio.ExecuteAsync("view-code"));
    Border Header(BookSide side)=>studio.EditorHost.GetVisualDescendants().OfType<Border>().Single(item=>item.Name==$"Studio{side}SourceHeader");
    studio.CodeEditors["Original:book.xhtml"].TextArea.Focus();Dispatcher.UIThread.RunJobs();Check(Header(BookSide.Original).Classes.Contains("studio-active-source")&&!Header(BookSide.Revision).Classes.Contains("studio-active-source")&&Header(BookSide.Original).Classes.Contains("studio-read-only"));Check(Avalonia.Automation.AutomationProperties.GetHelpText(Header(BookSide.Original))!.Contains("Active source"));
    var editor=studio.CodeEditors["Revision:book.xhtml"];editor.TextArea.Focus();editor.Select(12,4);var buffer=studio.Session.Open(BookSide.Revision,"book.xhtml");var source=buffer.Draft;studio.Session.UpdateDraft(buffer,source+"<!-- visible draft -->");var sibling=studio.Session.Open(BookSide.Revision,"second.xhtml");studio.Session.UpdateDraft(sibling,"<invalid");
    TabItem Tab(string path)=>studio.DocumentTabs.Items.OfType<TabItem>().Single(item=>item.Tag is DocumentLocation location&&location.Path==path);
    Check(Header(BookSide.Revision).Classes.Contains("studio-active-source")&&Header(BookSide.Revision).BorderThickness.Bottom==2&&Header(BookSide.Revision).Classes.Contains("studio-read-only")==false,$"Active revision classes {string.Join(",",Header(BookSide.Revision).Classes)}, border {Header(BookSide.Revision).BorderThickness}");Check(Tab("book.xhtml").Classes.Contains("studio-draft")&&((TextBlock)Tab("book.xhtml").Header!).Text!.EndsWith(" ●")&&Avalonia.Automation.AutomationProperties.GetHelpText(Tab("book.xhtml"))!.Contains("Unapplied draft"));Check(Tab("second.xhtml").Classes.Contains("studio-draft")&&Avalonia.Automation.AutomationProperties.GetHelpText(Tab("second.xhtml"))!.Contains("Invalid unapplied draft"));
    Pump(studio.ExecuteAsync("undo"));Check(buffer.Draft==source&&!Tab("book.xhtml").Classes.Contains("studio-draft")&&((TextBlock)Tab("book.xhtml").Header!).Text=="book.xhtml"&&sibling.Draft=="<invalid"&&Tab("second.xhtml").Classes.Contains("studio-draft")&&editor.SelectionStart==12&&editor.SelectionLength==4);
    studio.PdfRenderer=new PdfPageCache((_,page)=>PdfPng(80+page));Pump(studio.LoadLivePdfAsync(File.ReadAllBytes(Path.Combine(root,"samples/source.pdf")),"state-scan.pdf"));Pump(studio.ExecuteAsync("three-way"));studio.ActivatePdfSource();var pdf=studio.EditorHost.GetVisualDescendants().OfType<Border>().Single(item=>item.Name=="StudioPdfSourceHeader");Check(pdf.Classes.Contains("studio-active-source")&&pdf.Classes.Contains("studio-read-only")&&!Header(BookSide.Revision).Classes.Contains("studio-active-source"));Check(bytes.All(r=>original.Resources[r.Key].SequenceEqual(r.Value))&&sibling.Draft=="<invalid"&&buffer.Draft==source);studio.CloseTestSession();
});
Test("Document states keep keyboard focus selected tabs and hover distinct in both themes", () =>
{
    var studio=new StudioWindow("edit",false);studio.Show();Pump(studio.LoadBookAsync(BookSide.Revision,NavigationBook()));
    foreach(var theme in new[]{"theme-light","theme-dark"})
    {
        Pump(studio.ExecuteAsync(theme));
        foreach(var text in studio.EditorHost.GetVisualDescendants().OfType<SelectableTextBlock>())foreach(var run in text.Inlines?.OfType<Run>()??[])if(run.Background==null)Check(Equals(run.Foreground,text.Foreground),$"Paper text color changed under {theme}: run {run.Foreground}, paragraph {text.Foreground}");
        var tab=studio.DocumentTabs.Items.OfType<TabItem>().First();Check(tab.Focus(NavigationMethod.Tab));Dispatcher.UIThread.RunJobs();studio.UpdateLayout();var outline=tab.GetVisualDescendants().OfType<Border>().Single(border=>border.Name=="FocusOutline");var line=tab.GetVisualDescendants().OfType<Border>().Single(border=>border.Name=="SelectionLine");Check(outline.IsVisible&&outline.BorderThickness.Left==2&&line.IsVisible,"Keyboard focus outline and selected-tab line were not distinct");
        var command=studio.Commands["command-search"].OfType<Button>().Single();Check(command.Focus(NavigationMethod.Tab));Dispatcher.UIThread.RunJobs();studio.UpdateLayout();Check(command.BorderThickness.Left==2&&!outline.IsVisible&&line.IsVisible,"Moving keyboard focus removed selection or retained the old outline");
        var other=studio.DocumentTabs.Items.OfType<TabItem>().Last();var point=other.TranslatePoint(new(other.Bounds.Width/2,other.Bounds.Height/2),studio)!.Value;studio.MouseMove(point);Dispatcher.UIThread.RunJobs();studio.UpdateLayout();Check(other.IsPointerOver&&!other.IsSelected&&other.Background is Avalonia.Media.ISolidColorBrush,"Hover did not remain separate from selection");
        PumpPosition(studio);foreach(var visual in studio.GetVisualDescendants())visual.InvalidateVisual();studio.InvalidateVisual();Dispatcher.UIThread.RunJobs();studio.UpdateLayout();
        if(Environment.GetEnvironmentVariable("BOOKPROOF_CAPTURE_DIR") is {Length:>0} captures){Directory.CreateDirectory(captures);studio.CaptureRenderedFrame()?.Save(Path.Combine(captures,"document-states-"+theme+".png"),Avalonia.Media.Imaging.PngBitmapEncoderOptions.Default);}
    }
    studio.CloseTestSession();
});

Test("Comparison decorations remain view-only through source formatting semantic author markup Save and EPUB export", () =>
{
    var studio=new StudioWindow("compare",false);studio.Show();var before=NavigationBook();var after=NavigationBook();var author="<p  id = 'author-underline' style = 'text-decoration: underline'>Author underline <s>author strike</s> <strong>author emphasis</strong></p>";var first=before.GetDocumentSource("book.xhtml").Replace("</body>",author+"</body>");var second=first.Replace("judgement of taste","judgment of taste");Pump(before.ReplaceDocumentSourceAsync("book.xhtml",first));Pump(after.ReplaceDocumentSourceAsync("book.xhtml",second));var original=before.Resources.ToDictionary(r=>r.Key,r=>r.Value.ToArray());Pump(studio.LoadBookAsync(BookSide.Original,before));Pump(studio.LoadBookAsync(BookSide.Revision,after));
    studio.Session.Project.Profile.AllowInlineStyles=true;
    var runs=studio.EditorHost.GetVisualDescendants().OfType<SelectableTextBlock>().SelectMany(text=>text.Inlines?.OfType<Run>()??[]).ToArray();Check(runs.Any(run=>run.TextDecorations==Avalonia.Media.TextDecorations.Strikethrough)&&runs.Any(run=>run.TextDecorations==Avalonia.Media.TextDecorations.Underline));var baseline=after.Resources.ToDictionary(r=>r.Key,r=>r.Value.ToArray());
    foreach(var command in new[]{"theme-dark","paper-theme","view-split","view-code","view-design","reviewed","mode-edit","mode-compare"})Pump(studio.ExecuteAsync(command));
    Check(!studio.Session.HasDrafts&&baseline.All(r=>studio.Session.Project.After!.Resources[r.Key].SequenceEqual(r.Value))&&original.All(r=>before.Resources[r.Key].SequenceEqual(r.Value)),"A view or review command serialized decorations");
    Pump(studio.ExecuteAsync("view-code"));var buffer=studio.Session.Open(BookSide.Revision,"book.xhtml");var text=buffer.Draft;Pump(studio.ExecuteAsync("format-source"));Check(buffer.Modified&&buffer.Draft!=text&&buffer.Draft.Contains("author-underline")&&buffer.Draft.Contains("text-decoration: underline")&&buffer.Draft.Contains("<s>author strike</s>")&&buffer.Draft.Contains("<strong>author emphasis</strong>"));var formatted=buffer.Draft;
    Pump(studio.ExecuteAsync("undo"));Check(buffer.Draft==text);Pump(studio.ExecuteAsync("redo"));Check(buffer.Draft==formatted);Pump(studio.ExecuteAsync("apply-drafts"));Check(!studio.Session.HasDrafts);var applied=studio.Session.Project.After!.Resources.ToDictionary(r=>r.Key,r=>r.Value.ToArray());
    foreach(var command in new[]{"view-design","theme-light","paper-theme","reviewed","view-split"})Pump(studio.ExecuteAsync(command));
    var project=Path.Combine(temp,"decoration-isolation.bookproof");var epub=Path.Combine(temp,"decoration-isolation.epub");Pump(studio.SaveProjectToAsync(project));Pump(studio.ExportRevisionToAsync(epub));
    var opening=ReviewProject.LoadAsync(project);Pump(opening);var restored=opening.GetAwaiter().GetResult();var reading=Book.LoadAsync(epub);Pump(reading);var exported=reading.GetAwaiter().GetResult();
    Check(applied.Count==restored.After!.Resources.Count&&applied.Count==exported.Resources.Count&&applied.All(r=>restored.After.Resources[r.Key].SequenceEqual(r.Value)&&exported.Resources[r.Key].SequenceEqual(r.Value)&&studio.Session.Project.After!.Resources[r.Key].SequenceEqual(r.Value)),"Saved or exported book bytes contain view decorations");Check(original.All(r=>before.Resources[r.Key].SequenceEqual(r.Value)&&restored.Before!.Resources[r.Key].SequenceEqual(r.Value)));Check(exported.GetDocumentSource("book.xhtml").Contains("text-decoration: underline")&&exported.GetDocumentSource("book.xhtml").Contains("<s>author strike</s>"));studio.CloseTestSession();
});

Test("Comparison normalization options update checked states and actual committed diffs while preserving draft selections and source bytes", () =>
{
    var studio=new StudioWindow("compare",false);studio.Show();var before=NavigationBook();var after=NavigationBook();var baseline=before.GetDocumentSource("book.xhtml");var changed=baseline.Replace("judgement of taste","judge\u00adment  of taste");Check(changed!=baseline);Pump(after.ReplaceDocumentSourceAsync("book.xhtml",changed));var original=before.Resources.ToDictionary(r=>r.Key,r=>r.Value.ToArray());Pump(studio.LoadBookAsync(BookSide.Original,before));Pump(studio.LoadBookAsync(BookSide.Revision,after));Pump(studio.ExecuteAsync("view-code"));
    var list=studio.FindControl<ListBox>("StudioChanges")!;Check(list.ItemCount==0);var buffer=studio.Session.Open(BookSide.Revision,"book.xhtml");studio.Session.UpdateDraft(buffer,buffer.Draft+"<!-- options preserve draft -->");var other=studio.Session.Open(BookSide.Revision,"second.xhtml");studio.Session.UpdateDraft(other,"<invalid");var draft=buffer.Draft;var editor=studio.CodeEditors["Revision:book.xhtml"];editor.Select(12,4);editor.TextArea.Focus();var scope=studio.State.Scope;var flow=studio.State.Flow;
    MenuItem Option(string command)=>studio.Commands[command].OfType<MenuItem>().Single();
    Check(Option("ignore-whitespace").IsChecked&&Option("ignore-soft-hyphens").IsChecked&&!Option("include-hidden").IsChecked&&Option("ignore-soft-hyphens").ToggleType==MenuItemToggleType.CheckBox);
    Option("ignore-soft-hyphens").RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));Dispatcher.UIThread.RunJobs();Check(studio.FindControl<MenuItem>("StudioComparisonOptions")!.Header!.ToString()!.Contains("Custom"));Check(!studio.Session.Project.Options.IgnoreSoftHyphens&&!Option("ignore-soft-hyphens").IsChecked&&list.ItemCount>0);Pump(studio.ExecuteAsync("ignore-soft-hyphens"));Check(list.ItemCount==0);
    Pump(studio.ExecuteAsync("ignore-whitespace"));Check(!studio.Session.Project.Options.IgnoreWhitespace&&!Option("ignore-whitespace").IsChecked&&list.ItemCount>0);Pump(studio.ExecuteAsync("ignore-whitespace"));Check(list.ItemCount==0&&Option("ignore-whitespace").IsChecked);
    editor=studio.CodeEditors["Revision:book.xhtml"];Check(editor.SelectionStart==12&&editor.SelectionLength==4&&buffer.Draft==draft&&other.Draft=="<invalid"&&other.Modified&&before.Resources.All(r=>r.Value.SequenceEqual(original[r.Key]))&&after.GetDocumentSource("book.xhtml")==changed&&studio.State.Scope==scope&&studio.State.Flow==flow);
    var help=Avalonia.Automation.AutomationProperties.GetHelpText(studio.FindControl<MenuItem>("StudioComparisonOptions")!)!;Check(help.Contains("Ignore whitespace: On")&&help.Contains("Ignore soft hyphens: On")&&help.Contains("pending drafts are not compared")&&help.Contains("Hidden text: Excluded"));Check(Avalonia.Automation.AutomationProperties.GetHelpText(Option("ignore-soft-hyphens"))!.Contains("U+00AD"));studio.CloseTestSession();
});
Test("Comparison normalization hidden content and footnote scope stay explicit independent and portable", () =>
{
    var studio=new StudioWindow("compare",false);studio.Show();var before=NavigationBook();var after=NavigationBook();var source=before.GetDocumentSource("book.xhtml");var first=source.Replace("</head>","<style>.comparison-hidden{display:none}</style></head>").Replace("</body>","<p class='comparison-hidden'>Hidden original</p><script>ignored original</script></body>");var second=first.Replace("Hidden original","Hidden revision").Replace("ignored original","ignored revision");Pump(before.ReplaceDocumentSourceAsync("book.xhtml",first));Pump(after.ReplaceDocumentSourceAsync("book.xhtml",second));Pump(studio.LoadBookAsync(BookSide.Original,before));Pump(studio.LoadBookAsync(BookSide.Revision,after));var list=studio.FindControl<ListBox>("StudioChanges")!;Check(list.ItemCount==0);
    Pump(studio.ExecuteAsync("include-hidden"));Check(studio.Session.Project.Options.IncludeHidden&&studio.Commands["include-hidden"].OfType<MenuItem>().Single().IsChecked&&list.ItemCount>0&&list.Items.OfType<TextChange>().All(change=>!change.BeforeText.Contains("ignored")&&!change.AfterText.Contains("ignored")));
    Pump(studio.ExecuteAsync("compare-notes"));Check(studio.Session.Project.Options.Scope==TextScope.Footnotes&&studio.Session.Project.Options.IncludeHidden&&list.ItemCount==0);Pump(studio.ExecuteAsync("compare-all"));Check(list.ItemCount>0&&studio.Session.Project.Options.IncludeHidden);Pump(studio.ExecuteAsync("ignore-whitespace"));Pump(studio.ExecuteAsync("ignore-soft-hyphens"));
    var expected=studio.Session.Project.Options;var path=Path.Combine(temp,"comparison-normalization.bookproof");Pump(studio.SaveProjectToAsync(path));studio.CloseTestSession();var reopened=new StudioWindow("edit",false);reopened.Show();Pump(reopened.LoadProjectLiveAsync(path));Check(reopened.Session.Project.Options==expected&&reopened.Commands["include-hidden"].OfType<MenuItem>().Single().IsChecked&&!reopened.Commands["ignore-whitespace"].OfType<MenuItem>().Single().IsChecked&&!reopened.Commands["ignore-soft-hyphens"].OfType<MenuItem>().Single().IsChecked&&reopened.FindControl<ListBox>("StudioChanges")!.ItemCount>0);reopened.CloseTestSession();
});

Test("Comparison normalization unavailable inputs retain options without dirtying the empty workspace", () =>
{
    var studio=new StudioWindow("edit",false);studio.Show();var expected=studio.Session.Project.Options;
    foreach(var command in new[]{"ignore-whitespace","ignore-soft-hyphens","include-hidden"})
    {Check(!studio.Commands[command].OfType<MenuItem>().Single().IsEnabled);Pump(studio.ExecuteAsync(command));Check(studio.Session.Project.Options==expected&&!studio.Session.Dirty&&studio.GlobalStatus.Text!.Contains("Open an original and revision"));}
    studio.CloseTestSession();
});

Test("Source pane identities show independent files and persistent readable roles across both sources renderers and PDF", () =>
{
    var studio=new StudioWindow("compare",false);studio.Show();var original=NavigationBook();var revision=NavigationBook();var baseline=original.Resources.ToDictionary(r=>r.Key,r=>r.Value.ToArray());Pump(studio.LoadBookAsync(BookSide.Original,original));Pump(studio.LoadBookAsync(BookSide.Revision,revision));Pump(studio.ExecuteAsync("sync-manual"));
    TextBlock Label(BookSide side,string suffix)=>studio.EditorHost.GetVisualDescendants().OfType<TextBlock>().Single(item=>item.Name==$"Studio{side}Source{suffix}");
    Border Heading(BookSide side)=>studio.EditorHost.GetVisualDescendants().OfType<Border>().Single(item=>item.Name==$"Studio{side}SourceHeader");
    foreach(var command in new[]{"view-code","view-split","view-design"})
    {
        Pump(studio.ExecuteAsync(command));Check(Label(BookSide.Original,"Role").Text=="Read-only"&&Label(BookSide.Revision,"Role").Text=="Editable"&&Label(BookSide.Original,"File").Text=="book.xhtml"&&Label(BookSide.Revision,"File").Text=="book.xhtml");
        Check(Avalonia.Automation.AutomationProperties.GetName(Heading(BookSide.Original))==$"Original · {original.Name} · book.xhtml · Read-only"&&Avalonia.Automation.AutomationProperties.GetHelpText(Heading(BookSide.Revision))!.Contains("revision draft"));
    }
    studio.ActivateBookSource(BookSide.Revision,"second.xhtml");Pump(studio.RefreshLiveAsync(false));Check(Label(BookSide.Revision,"File").Text=="second.xhtml"&&Label(BookSide.Original,"File").Text=="book.xhtml");var buffer=studio.Session.Open(BookSide.Revision,"second.xhtml");studio.Session.UpdateDraft(buffer,buffer.Draft+"<!-- roles retain draft -->");var draft=buffer.Draft;
    studio.PdfRenderer=new PdfPageCache((_,page)=>PdfPng(80+page));var bytes=File.ReadAllBytes(Path.Combine(root,"samples/source.pdf"));Pump(studio.LoadLivePdfAsync(bytes,"identity-scan.pdf"));Pump(studio.ExecuteAsync("three-way"));Check(studio.EditorHost.GetVisualDescendants().OfType<TextBlock>().Count(item=>item.Classes.Contains("studio-source-role"))==3&&Label(BookSide.Revision,"File").Text=="second.xhtml"&&Label(BookSide.Original,"File").Text=="book.xhtml");
    foreach(var theme in new[]{"theme-light","theme-dark"})
    {
        Pump(studio.ExecuteAsync(theme));studio.Width=980;Dispatcher.UIThread.RunJobs();studio.UpdateLayout();
        foreach(var role in studio.EditorHost.GetVisualDescendants().OfType<TextBlock>().Where(item=>item.Classes.Contains("studio-source-role")))Check(role.IsEffectivelyVisible&&role.Bounds.Width>35&&role.Bounds.Height>10,"Read-only/editable role was clipped at minimum width");
        if(Environment.GetEnvironmentVariable("BOOKPROOF_CAPTURE_DIR") is {Length:>0} captures){Directory.CreateDirectory(captures);studio.CaptureRenderedFrame()?.Save(Path.Combine(captures,"source-identities-"+theme+".png"),Avalonia.Media.Imaging.PngBitmapEncoderOptions.Default);}
    }
    Check(buffer.Draft==draft&&buffer.Modified&&baseline.All(r=>original.Resources[r.Key].SequenceEqual(r.Value))&&studio.Session.Project.PdfBytes!.SequenceEqual(bytes));studio.CloseTestSession();
});
Test("Source pane revision metadata and CSS resources honestly remain read-only and identities survive repeated pane rebuilds", () =>
{
    var seed=new EditingSession(new ReviewProject {After=NavigationBook()});Pump(seed.ModifyStyleAsync(BookStyles.Defaults[0] with {Properties=new() {["font-size"]="12pt"}}));var book=seed.Project.After!;var path=book.Resources.Keys.Single(path=>path.EndsWith(".css",StringComparison.OrdinalIgnoreCase));var studio=new StudioWindow("compare",false);studio.Show();Pump(studio.LoadBookAsync(BookSide.Original,NavigationBook()));Pump(studio.LoadBookAsync(BookSide.Revision,book));
    studio.ActivateBookSource(BookSide.Revision,path);Pump(studio.RefreshLiveAsync(false));var source=studio.CodeEditors["Revision:"+path];Check(source.IsReadOnly&&studio.EditorHost.GetVisualDescendants().OfType<TextBlock>().Single(item=>item.Name=="StudioRevisionSourceRole").Text=="Read-only");
    foreach(var resource in new[]{"book.xhtml","second.xhtml",book.PackagePath!,"book.xhtml"})
    {studio.ActivateBookSource(BookSide.Revision,resource);Pump(studio.RefreshLiveAsync(false));Check(studio.EditorHost.GetVisualDescendants().OfType<TextBlock>().Single(item=>item.Name=="StudioRevisionSourceFile").Text==resource&&studio.EditorHost.GetVisualDescendants().OfType<TextBlock>().Single(item=>item.Name=="StudioRevisionSourceRole").Text==(resource==book.PackagePath?"Read-only":"Editable"));}
    studio.CloseTestSession();
});

Test("Workspace layouts preserve valid and invalid drafts selections source views and custom panel slots", () =>
{
    var studio=new StudioWindow("compare",false);studio.Show();var original=NavigationBook();var book=NavigationBook();var bytes=original.Resources.ToDictionary(r=>r.Key,r=>r.Value.ToArray());Pump(studio.LoadBookAsync(BookSide.Original,original));Pump(studio.LoadBookAsync(BookSide.Revision,book));
    studio.State.ViewFor(BookSide.Original,"book.xhtml").Editor=EditorView.Code;Pump(studio.ExecuteAsync("view-split"));var buffer=studio.Session.Open(BookSide.Revision,"book.xhtml");studio.Session.UpdateDraft(buffer,buffer.Draft+"<!-- layout draft -->");var sibling=studio.Session.Open(BookSide.Revision,"second.xhtml");studio.Session.UpdateDraft(sibling,"<invalid");var draft=buffer.Draft;var version=studio.Session.ChangeVersion;var source=studio.CodeEditors["Revision:book.xhtml"];source.Select(15,5);source.TextArea.Focus();
    studio.State.NavigatorPinned=studio.State.InspectorPinned=true;studio.State.TwoWayPaneWeights=[.35,.65];studio.State.StackedSplits[BookSide.Revision]=true;studio.State.ViewFor(BookSide.Revision,"book.xhtml").SplitRatio=.4;studio.State.ViewFor(BookSide.Revision,"book.xhtml").Zoom=1.3;
    studio.Body.ColumnDefinitions[0].Width=new(300);studio.Body.ColumnDefinitions[4].Width=new(280);var host=(Grid)studio.DocumentHost.Content!;host.RowDefinitions[4].Height=new(220);studio.FindControl<TabControl>("StudioNavigator")!.SelectedIndex=1;studio.FindControl<TabControl>("StudioInspectorTabs")!.SelectedIndex=2;studio.FindControl<TabControl>("StudioToolTabs")!.SelectedIndex=2;studio.Ribbon.SelectedIndex=4;host.RowDefinitions[4].Height=new(220);
    Pump(studio.ExecuteAsync("layout-save"));var saved=studio.State.LayoutPresets[WorkspaceLayoutKind.Compare];Check(saved.Tools.NavigatorWidth==300&&saved.Tools.InspectorWidth==280&&saved.Tools.BottomHeight==220&&saved.Tools.ToolTab==2&&saved.Sources[BookSide.Original].Editor==EditorView.Code&&saved.Sources[BookSide.Revision].Editor==EditorView.Split,$"Saved tools {saved.Tools.NavigatorWidth}/{saved.Tools.InspectorWidth}/{saved.Tools.BottomHeight}/tab{saved.Tools.ToolTab}, sources {saved.Sources[BookSide.Original].Editor}/{saved.Sources[BookSide.Revision].Editor}");
    Pump(studio.ExecuteAsync("layout-edit"));Check(studio.State.Mode==WorkMode.Edit&&!studio.BottomHost.IsVisible&&host.RowDefinitions[4].Height.Value==0&&host.RowDefinitions[3].Height.Value==0&&studio.FindControl<TabControl>("StudioNavigator")!.SelectedIndex==1);
    Pump(studio.ExecuteAsync("layout-compare"));Check(studio.State.Mode==WorkMode.Compare&&!studio.State.ThreeWay&&studio.State.NavigatorPinned&&studio.State.InspectorPinned&&studio.Body.ColumnDefinitions[0].Width.Value==300&&studio.Body.ColumnDefinitions[4].Width.Value==280&&studio.BottomHost.IsVisible&&host.RowDefinitions[4].Height.Value==220&&studio.Ribbon.SelectedIndex==4);
    Check(studio.FindControl<TabControl>("StudioInspectorTabs")!.SelectedIndex==2&&studio.FindControl<TabControl>("StudioToolTabs")!.SelectedIndex==2&&studio.State.TwoWayPaneWeights.SequenceEqual(new[]{.35,.65})&&studio.State.StackedSplits[BookSide.Revision]&&studio.State.ViewFor(BookSide.Revision,"book.xhtml").SplitRatio==.4&&studio.State.ViewFor(BookSide.Revision,"book.xhtml").Zoom==1.3);
    source=studio.CodeEditors["Revision:book.xhtml"];Check(source.SelectionStart==15&&source.SelectionLength==5,"Code selection changed across layout presets");Check(buffer.Draft==draft&&buffer.Modified&&sibling.Draft=="<invalid"&&sibling.Modified&&bytes.All(r=>original.Resources[r.Key].SequenceEqual(r.Value))&&studio.Session.ChangeVersion==version+1,"Layout applied or changed book drafts");
    studio.Width=980;Dispatcher.UIThread.RunJobs();studio.UpdateLayout();Check(studio.Body.ColumnDefinitions[0].Width.Value+studio.Body.ColumnDefinitions[4].Width.Value<=478.01&&studio.EditorHost.Bounds.Width>=470,"Pinned panels starved the editor");studio.CloseTestSession();
});
Test("Workspace layouts restore PDF slots reset without deleting presets and reopen saved tools without moving scan data", () =>
{
    var studio=new StudioWindow("compare",false);studio.Show();Pump(studio.LoadBookAsync(BookSide.Original,NavigationBook()));Pump(studio.LoadBookAsync(BookSide.Revision,NavigationBook()));var bytes=File.ReadAllBytes(Path.Combine(root,"samples/source.pdf"));studio.PdfRenderer=new PdfPageCache((_,page)=>PdfPng(80+page));Pump(studio.LoadLivePdfAsync(bytes,"layout.pdf"));Pump(studio.ExecuteAsync("sync-manual"));Pump(studio.ExecuteAsync("layout-pdf"));
    Check(studio.State.ThreeWay&&studio.State.InspectorHidden);studio.State.InspectorHidden=false;studio.State.InspectorPinned=true;studio.State.ThreeWayPaneWeights=[.25,.45,.3];studio.State.PdfView.NightColors=true;Pump(studio.ExecuteAsync("view-code"));Pump(studio.ExecuteAsync("pdf-zoom-in"));var zoom=studio.State.PdfView.Zoom;studio.FindControl<TabControl>("StudioToolTabs")!.SelectedIndex=1;var host=(Grid)studio.DocumentHost.Content!;host.RowDefinitions[4].Height=new(210);Pump(studio.ExecuteAsync("layout-save"));var page=studio.Session.Project.PdfPage;
    Pump(studio.ExecuteAsync("layout-reset"));Check(studio.State.ThreeWay&&studio.State.InspectorHidden&&!studio.State.InspectorPinned&&studio.State.ViewFor(BookSide.Revision,"book.xhtml").Editor==EditorView.Design&&studio.State.LayoutPresets.ContainsKey(WorkspaceLayoutKind.PdfCompare));
    Pump(studio.ExecuteAsync("layout-pdf"));Check(!studio.State.InspectorHidden&&studio.State.InspectorPinned&&studio.State.ViewFor(BookSide.Revision,"book.xhtml").Editor==EditorView.Code&&studio.State.ThreeWayPaneWeights.SequenceEqual(new[]{.25,.45,.3})&&host.RowDefinitions[4].Height.Value==210&&studio.State.PdfView.Zoom==zoom&&studio.State.PdfView.NightColors&&studio.Session.Project.PdfPage==page&&studio.Session.Project.PdfBytes!.SequenceEqual(bytes),$"PDF restored hidden={studio.State.InspectorHidden}, pinned={studio.State.InspectorPinned}, source={studio.State.ViewFor(BookSide.Revision,"book.xhtml").Editor}, weights={string.Join(",",studio.State.ThreeWayPaneWeights)}, tools={host.RowDefinitions[4].Height.Value}, zoom={studio.State.PdfView.Zoom}, night={studio.State.PdfView.NightColors}, page={studio.Session.Project.PdfPage}/{page}");
    var path=Path.Combine(temp,"saved-workspace-layout.bookproof");Pump(studio.SaveProjectToAsync(path));studio.CloseTestSession();var reopened=new StudioWindow("edit",false);reopened.Show();reopened.PdfRenderer=new PdfPageCache((_,p)=>PdfPng(80+p));Pump(reopened.LoadProjectLiveAsync(path));Check(reopened.State.ThreeWay&&reopened.State.LayoutPresets.Count==1&&reopened.State.InspectorPinned&&!reopened.State.InspectorHidden&&reopened.FindControl<TabControl>("StudioToolTabs")!.SelectedIndex==1&&((Grid)reopened.DocumentHost.Content!).RowDefinitions[4].Height.Value==210&&reopened.State.PdfView.Zoom==zoom&&reopened.State.PdfView.NightColors&&reopened.Session.Project.PdfBytes!.SequenceEqual(bytes));
    Pump(reopened.ExecuteAsync("layout-edit"));Check(!reopened.BottomHost.IsVisible);Pump(reopened.ExecuteAsync("focus-find"));Check(reopened.BottomHost.IsVisible&&((Grid)reopened.DocumentHost.Content!).RowDefinitions[4].Height.Value>=240&&((Grid)reopened.DocumentHost.Content!).RowDefinitions[3].Height.Value==5);reopened.CloseTestSession();
});
Test("Workspace layouts explain unavailable sources and keep empty and revision-only workspaces safe", () =>
{
    var studio=new StudioWindow("edit",false);studio.Show();Pump(studio.ExecuteAsync("layout-pdf"));Check(!studio.State.ThreeWay&&studio.GlobalStatus.Text!.Contains("Open original, revision and PDF"));Pump(studio.ExecuteAsync("layout-save"));Check(studio.State.LayoutPresets.Count==0&&studio.GlobalStatus.Text!.Contains("Open a book source"));
    Pump(studio.LoadBookAsync(BookSide.Revision,NavigationBook()));Pump(studio.ExecuteAsync("layout-edit"));Pump(studio.ExecuteAsync("layout-save"));Pump(studio.ExecuteAsync("layout-reset"));Check(studio.State.Mode==WorkMode.Edit&&studio.State.LayoutPresets.ContainsKey(WorkspaceLayoutKind.Edit)&&!studio.BottomHost.IsVisible);studio.CloseTestSession();
});

Test("Shared UI palette themes primary actions and style errors while preserving author colors preview paper and CSS", () =>
{
    var studio=new StudioWindow("edit",false);studio.Show();var book=NavigationBook();Pump(studio.LoadBookAsync(BookSide.Revision,book));var buffer=studio.Session.Open(BookSide.Revision,"book.xhtml");studio.Session.UpdateDraft(buffer,buffer.Draft+"<!-- keep draft -->");var draft=buffer.Draft;var bytes=book.Resources.ToDictionary(r=>r.Key,r=>r.Value.ToArray());var style=BookStyles.Defaults[0] with {Properties=new() {["font-size"]="12pt",["color"]="#203040",["background-color"]="#f4ecd8"}};var dialog=new StyleEditorDialog(style);dialog.Show(studio);var expected=dialog.Candidate!.Css;
    var preview=dialog.FindControl<TextBlock>("StyleVisualPreview")!;var paper=dialog.FindControl<Border>("StylePreviewPaper")!;var error=dialog.FindControl<TextBlock>("StyleError")!;var apply=dialog.FindControl<Button>("StyleApply")!;var color=dialog.FindControl<TextBox>("Style-color")!;
    Avalonia.Media.Color Brush(Avalonia.Media.IBrush? brush)=>((Avalonia.Media.ISolidColorBrush)brush!).Color;
    foreach(var (preference,name) in new[]{(AppearancePreference.Light,"light"),(AppearancePreference.Dark,"dark")})
    {
        StudioAppearance.Apply(preference,false);Dispatcher.UIThread.RunJobs();dialog.UpdateLayout();color.Text="#203040";Dispatcher.UIThread.RunJobs();Check(dialog.Candidate!.Css==expected&&Brush(preview.Foreground)==Avalonia.Media.Color.Parse("#203040")&&Brush(preview.Background)==Avalonia.Media.Color.Parse("#f4ecd8"));
        Check(Brush(paper.Background)==Brush((Avalonia.Media.IBrush)studio.FindResource("Studio.Document.LightPaper")!)&&Brush(paper.BorderBrush)==Brush((Avalonia.Media.IBrush)studio.FindResource("Studio.Document.LightEdge")!));Check(Brush(apply.Background)==Brush((Avalonia.Media.IBrush)studio.FindResource(studio.ActualThemeVariant,"Studio.PrimaryBackground")!)&&Brush(apply.Foreground)==Brush((Avalonia.Media.IBrush)studio.FindResource(studio.ActualThemeVariant,"Studio.OnPrimary")!));
        color.Text="not-a-color";Dispatcher.UIThread.RunJobs();Check(dialog.Candidate==null&&!apply.IsEnabled&&!string.IsNullOrWhiteSpace(error.Text)&&Brush(error.Foreground)==Brush((Avalonia.Media.IBrush)studio.FindResource(studio.ActualThemeVariant,"Studio.Danger")!));
        if(Environment.GetEnvironmentVariable("BOOKPROOF_CAPTURE_DIR") is {Length:>0} captures){Directory.CreateDirectory(captures);dialog.UpdateLayout();using var frame=dialog.CaptureRenderedFrame();frame?.Save(Path.Combine(captures,"shared-style-palette-"+name+".png"),Avalonia.Media.Imaging.PngBitmapEncoderOptions.Default);}
    }
    color.Text="";Dispatcher.UIThread.RunJobs();Check(Brush(preview.Foreground)==Brush((Avalonia.Media.IBrush)studio.FindResource("Studio.Document.LightInk")!)&&!dialog.Candidate!.Properties.ContainsKey("color"));Check(buffer.Draft==draft&&bytes.All(r=>book.Resources[r.Key].SequenceEqual(r.Value)));dialog.Close();StudioAppearance.Apply(AppearancePreference.Light,false);studio.CloseTestSession();
});
Test("Shared UI palette reaches detached docking headers and real unsaved-project dialogs through live theme changes", () =>
{
    var host=new Window {Width=900,Height=650,Classes={"studio"}};var container=new Grid();host.Content=container;var content=new TextBox {Text="Retained floating content"};var workspace=new DockWorkspace(host,container,("theme-pane","Theme panel",content,DockRegion.Center));host.Show();
    var panes=(System.Collections.IDictionary)typeof(DockWorkspace).GetField("_panes",BindingFlags.Instance|BindingFlags.NonPublic)!.GetValue(workspace)!;var pane=panes["theme-pane"]!;typeof(DockWorkspace).GetMethod("Float",BindingFlags.Instance|BindingFlags.NonPublic)!.Invoke(workspace,[pane]);var floating=(Window)pane.GetType().GetProperty("Floating")!.GetValue(pane)!;var header=((DockPanel)floating.Content!).Children.OfType<Border>().Single();
    var studio=new StudioWindow("edit",false);studio.Show();var task=(Task<string>)typeof(StudioWindow).GetMethod("ShowUnsavedDialogAsync",BindingFlags.Instance|BindingFlags.NonPublic)!.Invoke(studio,null)!;var unsaved=studio.OwnedWindows.Single(window=>window.Name=="StudioUnsavedDialog");
    Avalonia.Media.Color Brush(Avalonia.Media.IBrush? brush)=>((Avalonia.Media.ISolidColorBrush)brush!).Color;
    foreach(var preference in new[]{AppearancePreference.Light,AppearancePreference.Dark})
    {
        StudioAppearance.Apply(preference,false);Dispatcher.UIThread.RunJobs();Check(floating.Classes.Contains("studio")&&unsaved.Classes.Contains("studio")&&Brush(header.Background)==Brush((Avalonia.Media.IBrush)studio.FindResource(studio.ActualThemeVariant,"Studio.Source")!));Check(Brush(floating.Background)==Brush(unsaved.Background)&&Brush(unsaved.Background)==Brush((Avalonia.Media.IBrush)studio.FindResource(studio.ActualThemeVariant,"Studio.Canvas")!)&&Brush(floating.Foreground)==Brush(unsaved.Foreground)&&content.Text=="Retained floating content");
    }
    unsaved.GetVisualDescendants().OfType<Button>().Single(button=>button.Content?.ToString()=="Cancel").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Pump(task);Check(task.GetAwaiter().GetResult()=="cancel");floating.Close();Check(content.Parent is TabItem);host.Close();StudioAppearance.Apply(AppearancePreference.Light,false);studio.CloseTestSession();
});

Test("Language editing targets a Code element preserves reverse Unicode selection and unrelated invalid drafts with shared Undo", () =>
{
    var studio=new StudioWindow("compare",false);studio.Show();var original=NavigationBook();var book=NavigationBook();var bytes=original.Resources.ToDictionary(r=>r.Key,r=>r.Value.ToArray());var package=book.Resources[book.PackagePath!].ToArray();Pump(studio.LoadBookAsync(BookSide.Original,original));Pump(studio.LoadBookAsync(BookSide.Revision,book));Pump(studio.ExecuteAsync("view-code"));var editor=studio.CodeEditors["Revision:book.xhtml"];var source="<html xmlns='http://www.w3.org/1999/xhtml' lang='en' xml:lang='en'><head/><body><p id='p'><span id='s'>word 😀 text</span><a href='#s'>back</a></p></body></html>";editor.Text=source;
    var buffer=studio.Session.Open(BookSide.Revision,"book.xhtml");var other=studio.Session.Open(BookSide.Revision,"second.xhtml");studio.Session.UpdateDraft(other,"<html><broken>");var pending=other.Draft;var start=source.IndexOf("😀",StringComparison.Ordinal);editor.TextArea.Selection=AvaloniaEdit.Editing.Selection.Create(editor.TextArea,start+2,start);editor.CaretOffset=start;editor.TextArea.Focus();var culture=System.Globalization.CultureInfo.CurrentUICulture;
    studio.LanguageDialogOverride=target=>{Check(target.Name=="span"&&target.Id=="s"&&target.InheritedLanguage=="en"&&!target.Document);return Task.FromResult<LanguageSetting?>(new(LanguageMode.Tag,"SR-latn"));};Pump(studio.ExecuteAsync("element-language"));
    var changed=source.Replace("<span id='s'>","<span id='s' lang=\"sr-Latn\" xml:lang=\"sr-Latn\">");Check(buffer.Draft==changed&&editor.SelectedText=="😀"&&editor.CaretOffset==editor.SelectionStart&&other.Draft==pending&&other.Error!=null,"Language edit lost the exact source target, reverse selection or unrelated draft");Check(book.Resources[book.PackagePath!].SequenceEqual(package)&&bytes.All(r=>original.Resources[r.Key].SequenceEqual(r.Value))&&ReferenceEquals(culture,System.Globalization.CultureInfo.CurrentUICulture));
    Pump(studio.ExecuteAsync("undo"));Check(buffer.Draft==source&&other.Draft==pending);Pump(studio.ExecuteAsync("redo"));Check(buffer.Draft==changed&&other.Draft==pending);studio.CloseTestSession();
});
Test("Language editing separates current HTML scope from Design element overrides and leaves package language and other files intact", () =>
{
    var studio=new StudioWindow("edit",false);studio.Show();var book=NavigationBook();var package=book.Resources[book.PackagePath!].ToArray();Pump(studio.LoadBookAsync(BookSide.Revision,book));studio.State.Scope=BookViewScope.EntireEpub;Pump(studio.RefreshLiveAsync());var buffer=studio.Session.Open(BookSide.Revision,"book.xhtml");var other=studio.Session.Open(BookSide.Revision,"second.xhtml");var source=buffer.Draft;var otherSource=other.Draft;
    studio.LanguageDialogOverride=target=>{Check(target.Document&&target.LocalName=="html");return Task.FromResult<LanguageSetting?>(new(LanguageMode.Tag,"sr-CYRL-rs"));};Pump(studio.ExecuteAsync("document-language"));var xml=System.Xml.Linq.XDocument.Parse(buffer.Draft);Check(xml.Root!.Attribute("lang")!.Value=="sr-Cyrl-RS"&&xml.Root.Attribute(System.Xml.Linq.XNamespace.Xml+"lang")!.Value=="sr-Cyrl-RS"&&other.Draft==otherSource&&studio.State.Scope==BookViewScope.EntireEpub&&studio.State.Editor==EditorView.Design);
    studio.SelectParagraph(buffer,0);SourceLanguageTarget? selectedTarget=null;studio.LanguageDialogOverride=target=>{selectedTarget=target;return Task.FromResult<LanguageSetting?>(new(LanguageMode.Tag,"en-GB"));};Pump(studio.ExecuteAsync("element-language"));using(var model=new DesignDocument(buffer.Draft)){Check(selectedTarget is {Document:false,LocalName:"h1",InheritedLanguage:"sr-Cyrl-RS"}&&model.Blocks[0].GetAttribute("lang")=="en-GB"&&model.Blocks[0].GetAttribute("xml:lang")=="en-GB",$"{studio.GlobalStatus.Text}; target={selectedTarget?.Name}, inherited={selectedTarget?.InheritedLanguage}; selection={studio.StyleSelection}; attributes="+string.Join(", ",model.Blocks[0].Attributes.Select(attribute=>attribute.Name+"="+attribute.Value)));}
    studio.LanguageDialogOverride=_=>Task.FromResult<LanguageSetting?>(new(LanguageMode.Unknown));Pump(studio.ExecuteAsync("element-language"));using(var model=new DesignDocument(buffer.Draft))Check(model.Blocks[0].HasAttribute("lang")&&model.Blocks[0].GetAttribute("lang")=="");studio.LanguageDialogOverride=_=>Task.FromResult<LanguageSetting?>(new(LanguageMode.Inherit));Pump(studio.ExecuteAsync("element-language"));using(var model=new DesignDocument(buffer.Draft))Check(!model.Blocks[0].HasAttribute("lang")&&!model.Blocks[0].HasAttribute("xml:lang"));
    Check(other.Draft==otherSource&&book.Resources[book.PackagePath!].SequenceEqual(package)&&book.GetDocumentSource("book.xhtml")==source);studio.CloseTestSession();
});
Test("Language editing cancels rejects stale Code source caret profile or resource and respects read-only and profile removal", () =>
{
    var studio=new StudioWindow("compare",false);studio.Show();var original=NavigationBook();var bytes=original.Resources.ToDictionary(r=>r.Key,r=>r.Value.ToArray());Pump(studio.LoadBookAsync(BookSide.Original,original));Pump(studio.LoadBookAsync(BookSide.Revision,NavigationBook()));Pump(studio.ExecuteAsync("view-code"));var buffer=studio.Session.Open(BookSide.Revision,"book.xhtml");var source="<html xmlns='http://www.w3.org/1999/xhtml'><head/><body><p lang='de' xml:lang='de'>text</p></body></html>";
    foreach(var change in new[]{"caret","profile","source","resource"})
    {
        studio.ActivateBookSource(BookSide.Revision,"book.xhtml");Pump(studio.ExecuteAsync("view-code"));var editor=studio.CodeEditors["Revision:book.xhtml"];editor.Text=source;editor.Select(source.IndexOf("text",StringComparison.Ordinal),0);var pending=new TaskCompletionSource<LanguageSetting?>();var entered=new TaskCompletionSource();studio.LanguageDialogOverride=_=>{entered.SetResult();return pending.Task;};var editing=studio.ExecuteAsync("element-language");Pump(entered.Task);var expected=source;
        if(change=="caret")editor.CaretOffset++;else if(change=="profile"){studio.Session.Project.Profile.AllowedAttributes.Add("data-language-test");studio.Session.Touch();}else if(change=="source"){expected=source+"<!-- newer typing -->";editor.Text=expected;}else studio.ActivateBookSource(BookSide.Revision,"second.xhtml");
        pending.SetResult(new(LanguageMode.Tag,"sr-Latn"));Pump(editing);Check(buffer.Draft==expected&&studio.GlobalStatus.Text!.Contains("changed"),change);
    }
    studio.ActivateBookSource(BookSide.Revision,"book.xhtml");Pump(studio.ExecuteAsync("view-code"));var active=studio.CodeEditors["Revision:book.xhtml"];active.Text=source;active.Select(source.IndexOf("text",StringComparison.Ordinal),0);studio.LanguageDialogOverride=_=>Task.FromResult<LanguageSetting?>(null);Pump(studio.ExecuteAsync("element-language"));Check(buffer.Draft==source);
    studio.Session.Project.Profile.AllowedAttributes.Remove("xml:lang");studio.LanguageDialogOverride=_=>Task.FromResult<LanguageSetting?>(new(LanguageMode.Tag,"sr-Latn"));Pump(studio.ExecuteAsync("element-language"));Check(buffer.Draft==source&&studio.GlobalStatus.Text!.Contains("profile"));studio.LanguageDialogOverride=_=>Task.FromResult<LanguageSetting?>(new(LanguageMode.Inherit));Pump(studio.ExecuteAsync("element-language"));Check(!System.Xml.Linq.XDocument.Parse(buffer.Draft).Descendants().Single(node=>node.Name.LocalName=="p").Attributes().Any(attribute=>attribute.Name.LocalName=="lang"));
    var invoked=false;studio.LanguageDialogOverride=_=>{invoked=true;return Task.FromResult<LanguageSetting?>(new(LanguageMode.Tag,"sr-Cyrl"));};studio.ActivateBookSource(BookSide.Original,"book.xhtml");Pump(studio.ExecuteAsync("view-code"));Pump(studio.ExecuteAsync("document-language"));Check(!invoked&&studio.SearchCommandsFor("document-language").Single().DisabledReason!=null&&bytes.All(r=>original.Resources[r.Key].SequenceEqual(r.Value)));studio.CloseTestSession();
});
Test("Language dialog validates BCP 47 makes scope explicit and offers inheritance without forbidden profile attributes", () =>
{
    var source="<html xmlns='http://www.w3.org/1999/xhtml' lang='en'><head/><body><p id='p'>text</p></body></html>";var offset=source.IndexOf("text",StringComparison.Ordinal);var target=SourceLanguage.Describe(source,offset,offset);var owner=new StudioWindow("edit",false);owner.Show();var dialog=new LanguageDialog("chapter.xhtml",target,true);var result=dialog.ShowDialog<LanguageSetting?>(owner);Dispatcher.UIThread.RunJobs();dialog.FindControl<ComboBox>("LanguageMode")!.SelectedIndex=0;var tag=dialog.FindControl<TextBox>("LanguageTag")!;tag.Text="sr_RS";dialog.FindControl<Button>("LanguageApply")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Check(dialog.IsVisible&&dialog.FindControl<TextBlock>("LanguageError")!.IsVisible&&!result.IsCompleted);
    tag.Text="SR-latn";if(Environment.GetEnvironmentVariable("BOOKPROOF_CAPTURE_DIR") is {Length:>0} captures){Directory.CreateDirectory(captures);dialog.UpdateLayout();using var frame=dialog.CaptureRenderedFrame();frame?.Save(Path.Combine(captures,"element-language.png"),Avalonia.Media.Imaging.PngBitmapEncoderOptions.Default);}dialog.FindControl<Button>("LanguageApply")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Pump(result);Check(result.GetAwaiter().GetResult()==new LanguageSetting(LanguageMode.Tag,"sr-Latn"));
    var restricted=new LanguageDialog("chapter.xhtml",target,false);var choice=restricted.ShowDialog<LanguageSetting?>(owner);Dispatcher.UIThread.RunJobs();restricted.FindControl<ComboBox>("LanguageMode")!.SelectedIndex=2;restricted.FindControl<Button>("LanguageApply")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Check(restricted.IsVisible&&restricted.FindControl<TextBlock>("LanguageError")!.IsVisible);restricted.FindControl<ComboBox>("LanguageMode")!.SelectedIndex=1;restricted.FindControl<Button>("LanguageApply")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Pump(choice);Check(choice.GetAwaiter().GetResult()==new LanguageSetting(LanguageMode.Inherit));owner.CloseTestSession();
});

Test("Local book operations search icons preview and validation never contact external resource endpoints", () =>
{
    using var probe=new LocalResourceProbe();var address=probe.Address;var revision=NavigationBook();var source=revision.GetDocumentSource("book.xhtml");
    source="<!DOCTYPE html SYSTEM '"+address+"external.dtd'>"+source.Replace("</head>",$"<link rel='stylesheet' href='{address}external.css'/><style>@import url('{address}import.css'); @font-face {{font-family:ProbeFont;src:url('{address}font.woff2')}} p {{background-image:url('{address}texture.png')}}</style><script src='{address}external.js'>document.body.setAttribute('data-bookproof-executed','yes');</script></head>").Replace("<body>",$"<body onload=\"document.body.setAttribute('data-bookproof-executed','yes')\"><img src='{address}image.png' alt='Remote probe'/>");
    var input=Path.Combine(temp,"local-network-probe.html");File.WriteAllText(input,source);var loading=Book.LoadAsync(input);Pump(loading);var original=loading.GetAwaiter().GetResult();Check(original.Documents.Single().Dom.QuerySelector("script[src]")!=null&&original.Documents.Single().Dom.Body!.GetAttribute("onload")!=null,"Remote-resource fixture was not loaded");var baseline=original.Resources.ToDictionary(r=>r.Key,r=>r.Value.ToArray());
    var studio=new StudioWindow("compare",false);studio.Show();Pump(studio.LoadBookAsync(BookSide.Original,original));Pump(studio.LoadBookAsync(BookSide.Revision,revision));studio.ActivateBookSource(BookSide.Original,"local-network-probe.html");Pump(studio.ExecuteAsync("view-code"));var originalEditor=studio.CodeEditors["Original:local-network-probe.html"];Pump(studio.SourceFeatures[originalEditor].UpdateNow());Check(studio.SourceFeatures[originalEditor].HasCurrentAnalysis,"XML source analysis must ignore the external DTD without fetching it");
    studio.State.ViewFor(BookSide.Original,"local-network-probe.html").Editor=EditorView.Design;studio.ActivateBookSource(BookSide.Revision,"book.xhtml");Pump(studio.ExecuteAsync("view-split"));studio.State.Scope=BookViewScope.EntireEpub;Pump(studio.RefreshLiveAsync());studio.UpdateLayout();using var frame=studio.CaptureRenderedFrame();Check(frame!=null&&studio.SearchCommandsFor("source reference").Any()&&((Viewbox)studio.Glyph("document")).Child is Avalonia.Controls.Shapes.Path);
    RunFind(studio,"judgement",0);Check(studio.FindControl<ListBox>("StudioFindResults")!.ItemCount>0);var buffer=studio.Session.Open(BookSide.Revision,"book.xhtml");studio.Session.UpdateDraft(buffer,buffer.Draft.Replace("OCR error","OCR corrected"));Check(buffer.Modified);Pump(studio.ExecuteAsync("apply-drafts"));Pump(studio.ExecuteAsync("undo"));Pump(studio.ExecuteAsync("redo"));Check(studio.Session.Project.After!.GetDocumentSource("book.xhtml").Contains("OCR corrected"));
    // The intentionally different baseline can produce semantic findings; this check exercises local output, not EPUB acceptance.
    studio.Session.Project.Profile.BlockExportOnErrors=false;studio.Session.Touch();Pump(studio.ExecuteAsync("validation"));var projectPath=Path.Combine(temp,"local-operations.bookproof");var exportPath=Path.Combine(temp,"local-operations.epub");var reportPath=Path.Combine(temp,"local-operations.json");Pump(studio.SaveProjectToAsync(projectPath));Pump(studio.ExportRevisionToAsync(exportPath));Pump(studio.ExportValidationReportToAsync(reportPath));Check(File.Exists(projectPath)&&File.Exists(exportPath)&&File.Exists(reportPath));
    Pump(Task.Delay(100));Check(probe.Connections==0,"Local workflows attempted resource connections: "+probe.Connections);Check(original.Documents.Single().Dom.Body!.GetAttribute("data-bookproof-executed")==null&&baseline.All(r=>original.Resources[r.Key].SequenceEqual(r.Value))&&studio.Session.Project.Before!.Documents.Single().Dom.Body!.GetAttribute("data-bookproof-executed")==null);studio.CloseTestSession();
});

Test("Source layout folding wrapping indentation and matching stay view-local and reveal targets without applying drafts", () =>
{
    var studio=new StudioWindow("compare",false);studio.Show();var original=NavigationBook();var book=NavigationBook();var bytes=original.Resources.ToDictionary(r=>r.Key,r=>r.Value.ToArray());Pump(studio.LoadBookAsync(BookSide.Original,original));Pump(studio.LoadBookAsync(BookSide.Revision,book));studio.State.ViewFor(BookSide.Original,"book.xhtml").Editor=EditorView.Code;studio.ActivateBookSource(BookSide.Revision,"second.xhtml");Pump(studio.ExecuteAsync("view-code"));
    var text="<html xmlns='http://www.w3.org/1999/xhtml'>\n  <head><title>Source features</title></head>\n  <body>\n    <section id='a'>\n      <p>"+new string('x',400)+"</p>\n    </section>\n  </body>\n</html>";var editor=studio.CodeEditors["Revision:second.xhtml"];editor.Text=text;var buffer=studio.Session.Open(BookSide.Revision,"second.xhtml");var other=studio.Session.Open(BookSide.Revision,"book.xhtml");studio.Session.UpdateDraft(other,other.Draft+"<!-- unrelated -->");var pending=other.Draft;
    studio.SourceViewDialogOverride=current=>Task.FromResult<SourceViewChoice?>(current with {WordWrap=true,IndentationSize=2,TabsToSpaces=true,Folding=true,Guides=true});Pump(studio.ExecuteAsync("source-view-preferences"));studio.UpdateLayout();editor=studio.CodeEditors["Revision:second.xhtml"];var features=studio.SourceFeatures[editor];Pump(features.UpdateNow());
    Check(features.HasCurrentAnalysis&&features.Manager!.AllFoldings.Count()>=3&&editor.WordWrap&&editor.Options.IndentationSize==2&&editor.Options.ConvertTabsToSpaces);Check(!studio.CodeEditors["Original:book.xhtml"].WordWrap&&studio.CodeEditors["Original:book.xhtml"].Options.IndentationSize==4);
    editor.CaretOffset=text.IndexOf("<section",StringComparison.Ordinal)+2;Pump(studio.ExecuteAsync("source-toggle-fold"));var sectionStart=text.IndexOf("<section id='a'>",StringComparison.Ordinal)+"<section id='a'>".Length;Check(features.Manager!.AllFoldings.Single(fold=>fold.StartOffset==sectionStart).IsFolded,"Toggle on a start tag must fold its own content");
    editor.Document.Insert(0,"\n");editor.Document.Insert(0,"\n");Pump(features.UpdateNow());Check(features.Manager.AllFoldings.Single(fold=>fold.StartOffset==sectionStart+2).IsFolded,"Burst edits before a collapsed region must retain its tracked offset");Pump(studio.ExecuteAsync("undo"));Pump(studio.ExecuteAsync("undo"));Check(buffer.Draft==text);Pump(features.UpdateNow());
    Pump(studio.ExecuteAsync("source-collapse-folds"));Check(features.Manager.AllFoldings.All(fold=>fold.IsFolded));
    studio.SourceLineDialogOverride=_=>Task.FromResult<SourceLineChoice?>(new(5,1));Pump(studio.ExecuteAsync("source-go-line"));Check(editor.TextArea.Caret.Line==5&&features.Manager.GetFoldingsContaining(editor.CaretOffset).All(fold=>!fold.IsFolded));var offset=editor.CaretOffset;editor.TextArea.Focus();
    studio.KeyPress(Key.Tab,RawInputModifiers.None,PhysicalKey.Tab,null);studio.KeyRelease(Key.Tab,RawInputModifiers.None,PhysicalKey.Tab,null);Dispatcher.UIThread.RunJobs();Check(buffer.Draft==text.Insert(offset,"  "),"Native Tab must use two spaces in the shared draft");Pump(studio.ExecuteAsync("undo"));Check(buffer.Draft==text);
    editor.Select(offset,0);editor.TextArea.Focus();studio.KeyPress(Key.Tab,RawInputModifiers.Shift,PhysicalKey.Tab,null);studio.KeyRelease(Key.Tab,RawInputModifiers.Shift,PhysicalKey.Tab,null);Dispatcher.UIThread.RunJobs();Check(buffer.Draft==text.Remove(offset,2),"Native Shift+Tab must outdent by the configured size");Pump(studio.ExecuteAsync("undo"));Check(buffer.Draft==text);Pump(features.UpdateNow());
    foreach(var theme in new[]{"theme-light","theme-dark"})
    {
        Pump(studio.ExecuteAsync(theme));editor.CaretOffset=text.IndexOf("section",StringComparison.Ordinal)+1;studio.UpdateLayout();using var frame=studio.CaptureRenderedFrame();Check(frame!=null&&features.GuideSegmentsDrawn>0&&features.BracketRectanglesDrawn>=2,"Missing actual indentation/matching decorations");
        if(Environment.GetEnvironmentVariable("BOOKPROOF_CAPTURE_DIR") is {Length:>0} captures){Directory.CreateDirectory(captures);frame!.Save(Path.Combine(captures,"source-options-"+theme+".png"),Avalonia.Media.Imaging.PngBitmapEncoderOptions.Default);}
        var margin=editor.TextArea.LeftMargins.OfType<AvaloniaEdit.Folding.FoldingMargin>().Single();Check(((Avalonia.Media.ISolidColorBrush)margin.FoldingMarkerBrush).Color==((Avalonia.Media.ISolidColorBrush)studio.FindResource(studio.ActualThemeVariant,"Studio.Muted")!).Color);
    }
    Check(buffer.Draft==text&&other.Draft==pending&&book.GetDocumentSource("second.xhtml")!=text&&bytes.All(r=>original.Resources[r.Key].SequenceEqual(r.Value)));
    editor.Text="<html><broken>";Pump(features.UpdateNow());Check(features.AnalysisError!=null&&!features.HasCurrentAnalysis&&!features.Manager.AllFoldings.Any()&&buffer.Diagnostic!=null&&buffer.ValidPreview==text&&other.Draft==pending&&studio.SourcePositionStatus.Text!.Contains("unavailable"));
    Pump(studio.ExecuteAsync("view-design"));Check(!studio.SourceFeatures.ContainsKey(editor));Pump(features.UpdateNow());features.Fold("source-collapse-folds");Check(buffer.Draft=="<html><broken>"&&other.Draft==pending);Pump(studio.ExecuteAsync("theme-light"));studio.CloseTestSession();
});
Test("Source layout CSS folds and keyboard bracket navigation work in read-only resources with independent preferences", () =>
{
    var seed=new EditingSession(new ReviewProject {After=NavigationBook()});Pump(seed.ModifyStyleAsync(BookStyles.Defaults[0] with {Properties=new() {["font-size"]="12pt"}}));var book=seed.Project.After!;var path=book.Resources.Keys.Single(path=>path.EndsWith(".css",StringComparison.OrdinalIgnoreCase));var css="@media print {\n  .a[data-x='('] {\n    content: \"{}\";\n    margin:calc((2px + 1px));\n  }\n}\n/* ignored {} */";book.Resources[path]=System.Text.Encoding.UTF8.GetBytes(css);
    var studio=new StudioWindow("edit",false);studio.Show();Pump(studio.LoadBookAsync(BookSide.Revision,book));Pump(studio.ExecuteAsync("stylesheet"));studio.SourceViewDialogOverride=current=>Task.FromResult<SourceViewChoice?>(current with {Folding=true,IndentationSize=8,TabsToSpaces=false});Pump(studio.ExecuteAsync("source-view-preferences"));var editor=studio.CodeEditors["Revision:"+path];var features=studio.SourceFeatures[editor];Pump(features.UpdateNow());Check(features.HasCurrentAnalysis&&features.Manager!.AllFoldings.Count()==2&&editor.IsReadOnly&&editor.Options.IndentationSize==8&&!editor.Options.ConvertTabsToSpaces);
    var opening=css.IndexOf("calc(",StringComparison.Ordinal)+4;editor.Select(opening,0);editor.TextArea.Focus();studio.KeyPress(Key.B,RawInputModifiers.Control|RawInputModifiers.Shift,PhysicalKey.B,"b");studio.KeyRelease(Key.B,RawInputModifiers.Control|RawInputModifiers.Shift,PhysicalKey.B,"b");Pump(studio.SourceNavigationTask);Check(editor.SelectedText==")"&&editor.SelectionStart==css.IndexOf("));",StringComparison.Ordinal)+1&&studio.GlobalStatus.Text=="Paired CSS bracket");Pump(studio.ExecuteAsync("source-match-bracket"));Check(editor.SelectionStart==opening);
    var before=studio.Session.Open(BookSide.Revision,path).Draft;editor.TextArea.Focus();studio.KeyPress(Key.Tab,RawInputModifiers.None,PhysicalKey.Tab,null);studio.KeyRelease(Key.Tab,RawInputModifiers.None,PhysicalKey.Tab,null);Dispatcher.UIThread.RunJobs();Check(editor.Text==before&&!studio.Session.HasDrafts&&book.Resources[path].SequenceEqual(System.Text.Encoding.UTF8.GetBytes(css))&&studio.SearchCommandsFor("source-replace").Single().DisabledReason!=null);
    studio.ActivateBookSource(BookSide.Revision,"book.xhtml");Pump(studio.ExecuteAsync("view-code"));Check(studio.CodeEditors["Revision:book.xhtml"].Options.IndentationSize==4&&studio.CodeEditors["Revision:book.xhtml"].Options.ConvertTabsToSpaces&&!studio.State.ViewFor(BookSide.Revision,"book.xhtml").SourceFolding);studio.CloseTestSession();
});
Test("Source layout preferences expose bounded choices and word wrap works in whole EPUB Code without altering flow or scope", () =>
{
    var studio=new StudioWindow("edit",false);studio.Show();var book=NavigationBook();Pump(studio.LoadBookAsync(BookSide.Revision,book));var state=studio.State.ViewFor(BookSide.Revision,"book.xhtml");state.SourceWordWrap=true;state.SourceFolding=true;state.SourceIndentationGuides=true;state.SourceMatchBrackets=false;studio.State.Flow=DocumentFlow.Continuous;studio.State.Scope=BookViewScope.EntireEpub;Pump(studio.ExecuteAsync("view-code"));var editor=studio.CodeEditors["Revision:book.xhtml"];editor.Text=editor.Text.Replace("judgement",new string('w',800));studio.UpdateLayout();editor.TextArea.TextView.EnsureVisualLines();Check(editor.WordWrap&&editor.TextArea.TextView.VisualLines.Any(line=>line.TextLines.Count>1)&&studio.State.Flow==DocumentFlow.Continuous&&studio.State.Scope==BookViewScope.EntireEpub);
    var dialog=new SourceViewDialog(new(13,1,false,WordWrap:true,IndentationSize:8,TabsToSpaces:false,Folding:true,Guides:true,MatchBrackets:false));dialog.Show(studio);Check(dialog.FindControl<CheckBox>("SourceWordWrap")!.IsChecked==true&&dialog.FindControl<ComboBox>("SourceIndentationSize")!.SelectedItem is 8&&dialog.FindControl<CheckBox>("SourceFolding")!.IsChecked==true&&dialog.FindControl<CheckBox>("SourceMatchBrackets")!.IsChecked==false&&dialog.Content is Grid&&dialog.GetVisualDescendants().OfType<ScrollViewer>().Any());if(Environment.GetEnvironmentVariable("BOOKPROOF_CAPTURE_DIR") is {Length:>0} captures){Directory.CreateDirectory(captures);dialog.CaptureRenderedFrame()?.Save(Path.Combine(captures,"source-preferences.png"),Avalonia.Media.Imaging.PngBitmapEncoderOptions.Default);}dialog.Height=420;dialog.UpdateLayout();var apply=dialog.FindControl<Button>("SourceViewApply")!;Check(apply.IsEffectivelyVisible&&apply.TranslatePoint(new Point(0,apply.Bounds.Height),dialog)!.Value.Y<=dialog.Bounds.Height,"Apply must remain reachable without scrolling");dialog.Close();studio.CloseTestSession();
});

Test("Source layout guides clip to the physical viewport inside an unbounded whole EPUB source stack", () =>
{
    var book=NavigationBook();var source="<html xmlns='http://www.w3.org/1999/xhtml'>\n<head><title>Guides</title></head>\n<body>\n"+string.Join("\n",Enumerable.Range(1,500).Select(index=>$"    <p>Indented source line {index}</p>"))+"\n</body></html>";Pump(book.ReplaceDocumentSourceAsync("second.xhtml",source));
    var studio=new StudioWindow("edit",false);studio.Show();Pump(studio.LoadBookAsync(BookSide.Revision,book));studio.State.Scope=BookViewScope.EntireEpub;studio.State.ViewFor(BookSide.Revision,"second.xhtml").SourceIndentationGuides=true;studio.ActivateBookSource(BookSide.Revision,"second.xhtml");Pump(studio.ExecuteAsync("view-code"));studio.SourceLineDialogOverride=_=>Task.FromResult<SourceLineChoice?>(new(100,1));Pump(studio.ExecuteAsync("source-go-line"));studio.UpdateLayout();using var frame=studio.CaptureRenderedFrame();var editor=studio.CodeEditors["Revision:second.xhtml"];var features=studio.SourceFeatures[editor];Check(features.GuideSegmentsDrawn>0&&features.GuideSegmentsDrawn<100,"Guide draw work must follow the physical viewport, not all 500 document lines: "+features.GuideSegmentsDrawn);Check(!studio.Session.HasDrafts&&book.GetDocumentSource("second.xhtml")==source);studio.CloseTestSession();
});

Test("Portable Edit-only projects retain applied text source selection and optional PDF after moving away from deleted inputs", () =>
{
    foreach(var withPdf in new[]{false,true})
    {
        var inputs=Path.Combine(temp,"portable-inputs-"+withPdf);Directory.CreateDirectory(inputs);var input=Path.Combine(inputs,"revision.epub");var fixture=NavigationBook();var exporting=fixture.ExportBytesAsync();Pump(exporting);File.WriteAllBytes(input,exporting.GetAwaiter().GetResult());var reading=Book.LoadAsync(input);Pump(reading);
        var studio=new StudioWindow("edit",false);studio.Show();studio.PdfRenderer=new PdfPageCache((_,_)=>PdfPng(60));Pump(studio.LoadBookAsync(BookSide.Revision,reading.GetAwaiter().GetResult()));byte[]? pdf=null;
        if(withPdf){pdf=File.ReadAllBytes(Path.Combine(root,"samples/source.pdf"));var pdfPath=Path.Combine(inputs,"scan.pdf");File.WriteAllBytes(pdfPath,pdf);Pump(studio.LoadLivePdfAsync(pdf,"scan.pdf",sourcePath:pdfPath));}
        studio.ActivateBookSource(BookSide.Revision,"second.xhtml");Pump(studio.ExecuteAsync("view-code"));var editor=studio.CodeEditors["Revision:second.xhtml"];editor.Text=editor.Text.Replace("Paragraph 0:","Portable correction:");var text=editor.Text;editor.Select(30,7);PumpPosition(studio);
        var initial=Path.Combine(inputs,"session.bookproof");Pump(studio.SaveProjectToAsync(initial));var resources=studio.Session.Project.After!.Resources.ToDictionary(r=>r.Key,r=>r.Value.ToArray());studio.CloseTestSession();var moved=Path.Combine(temp,"portable-edit-"+withPdf+".bookproof");File.Move(initial,moved);Directory.Delete(inputs,true);
        var restored=new StudioWindow("compare",false);restored.Show();restored.PdfRenderer=new PdfPageCache((_,_)=>PdfPng(60));Pump(restored.LoadProjectLiveAsync(moved));Check(restored.State.Mode==WorkMode.Edit&&restored.Session.Project.Before==null&&restored.State.ActiveSide==BookSide.Revision&&restored.State.ActivePath=="second.xhtml"&&restored.State.Editor==EditorView.Code&&!restored.Session.HasDrafts&&!restored.Session.Dirty);
        var reopened=restored.CodeEditors["Revision:second.xhtml"];Check(reopened.Text==text&&reopened.SelectionStart==30&&reopened.SelectionLength==7&&resources.All(r=>restored.Session.Project.After!.Resources[r.Key].SequenceEqual(r.Value)));
        Check(withPdf?restored.Session.Project.PdfBytes!.SequenceEqual(pdf!)&&restored.Session.Project.PdfName=="scan.pdf":restored.Session.Project.PdfBytes==null);restored.CloseTestSession();
    }
});

Test("Project compatibility validates candidates before prompting or discarding the current session", () =>
{
    var studio=new StudioWindow("edit",false);studio.Show();Pump(studio.LoadBookAsync(BookSide.Revision,NavigationBook()));Pump(studio.ExecuteAsync("view-code"));var session=studio.Session;var buffer=session.Open(BookSide.Revision,"book.xhtml");session.UpdateDraft(buffer,buffer.Draft+"<!-- keep current edits -->");var draft=buffer.Draft;var editor=studio.CodeEditors["Revision:book.xhtml"];editor.Select(8,3);var prompts=0;studio.ConfirmChoiceOverride=()=>{prompts++;return Task.FromResult("discard");};
    var candidate=new ReviewProject {After=NavigationBook()};var path=Path.Combine(temp,"incompatible-candidate.bookproof");Pump(candidate.SaveAsync(path));
    using(var zip=System.IO.Compression.ZipFile.Open(path,System.IO.Compression.ZipArchiveMode.Update))
    {var entry=zip.GetEntry("project.json")!;System.Text.Json.Nodes.JsonObject node;using(var input=entry.Open())node=System.Text.Json.Nodes.JsonNode.Parse(input)!.AsObject();node["Version"]=999;entry.Delete();using var output=zip.CreateEntry("project.json").Open();output.Write(System.Text.Encoding.UTF8.GetBytes(node.ToJsonString()));}
    var unchanged=File.ReadAllBytes(path);var rejected=false;try{Pump(studio.LoadProjectLiveAsync(path,confirmReplacement:true));}catch(InvalidDataException ex){rejected=ex.Message.Contains("versions 1 and 2");}Check(rejected&&prompts==0&&ReferenceEquals(studio.Session,session)&&ReferenceEquals(studio.CodeEditors["Revision:book.xhtml"],editor)&&buffer.Draft==draft&&buffer.Modified&&editor.SelectionStart==8&&editor.SelectionLength==3&&unchanged.SequenceEqual(File.ReadAllBytes(path)));
    foreach(var field in new[]{"AllowedCssProperties","null-anchor","unknown-scope"})
    {
        Pump(candidate.SaveAsync(path));using(var zip=System.IO.Compression.ZipFile.Open(path,System.IO.Compression.ZipArchiveMode.Update))
        {var entry=zip.GetEntry("project.json")!;System.Text.Json.Nodes.JsonNode node;using(var input=entry.Open())node=System.Text.Json.Nodes.JsonNode.Parse(input)!;if(field=="null-anchor")node["Mapping"]!["Anchors"]=new System.Text.Json.Nodes.JsonArray((System.Text.Json.Nodes.JsonNode?)null);else if(field=="unknown-scope")node["Options"]!["Scope"]=999;else node["Profile"]![field]=null;entry.Delete();using var output=zip.CreateEntry("project.json").Open();output.Write(System.Text.Encoding.UTF8.GetBytes(node.ToJsonString()));}
        unchanged=File.ReadAllBytes(path);rejected=false;try{Pump(studio.LoadProjectLiveAsync(path,confirmReplacement:true));}catch(InvalidDataException ex){rejected=ex.Message.Contains(field=="null-anchor"?"calibration anchor":field=="unknown-scope"?"comparison scope":field);}Check(rejected&&prompts==0&&ReferenceEquals(studio.Session,session)&&ReferenceEquals(studio.CodeEditors["Revision:book.xhtml"],editor)&&buffer.Draft==draft&&buffer.Modified&&editor.SelectionStart==8&&editor.SelectionLength==3&&unchanged.SequenceEqual(File.ReadAllBytes(path)));
    }
    candidate.PdfBytes=new byte[]{1,2,3};Pump(candidate.SaveAsync(path));rejected=false;try{Pump(studio.LoadProjectLiveAsync(path,confirmReplacement:true));}catch(Exception){rejected=true;}Check(rejected&&prompts==0&&ReferenceEquals(studio.Session,session)&&buffer.Draft==draft);
    candidate.PdfBytes=null;Pump(candidate.SaveAsync(path));studio.ConfirmChoiceOverride=()=>{prompts++;return Task.FromResult("cancel");};Pump(studio.LoadProjectLiveAsync(path,confirmReplacement:true));Check(prompts==1&&ReferenceEquals(studio.Session,session)&&buffer.Draft==draft);
    studio.ConfirmChoiceOverride=()=>Task.FromResult("discard");Pump(studio.LoadProjectLiveAsync(path,confirmReplacement:true));Check(!ReferenceEquals(studio.Session,session)&&!studio.Session.HasDrafts);studio.CloseTestSession();
});
Test("Project compatibility workspace recovery explains copy-only Save and blocks overwrite before applying drafts", () =>
{
    var path=Path.Combine(temp,"recovered-workspace.bookproof");var copy=Path.Combine(temp,"recovered-copy.bookproof");var project=new ReviewProject {After=NavigationBook(),Reviewed=["retained"]};Pump(project.SaveAsync(path));
    using(var zip=System.IO.Compression.ZipFile.Open(path,System.IO.Compression.ZipArchiveMode.Update))
    {var entry=zip.GetEntry("project.json")!;System.Text.Json.Nodes.JsonObject node;using(var input=entry.Open())node=System.Text.Json.Nodes.JsonNode.Parse(input)!.AsObject();node["Workspace"]!["Version"]=999;entry.Delete();using var output=zip.CreateEntry("project.json").Open();output.Write(System.Text.Encoding.UTF8.GetBytes(node.ToJsonString()));}
    var original=File.ReadAllBytes(path);var studio=new StudioWindow("edit",false);studio.Show();Pump(studio.LoadProjectLiveAsync(path));Check(studio.Session.Project.RequiresCompatibilityCopy&&studio.Session.Project.Reviewed.Contains("retained")&&studio.GlobalStatus.Text!.Contains("different filename"));var baseline=studio.Session.Project.After!.GetDocumentSource("book.xhtml");var buffer=studio.Session.Open(BookSide.Revision,"book.xhtml");studio.Session.UpdateDraft(buffer,baseline+"<!-- retained edit -->");var draft=buffer.Draft;
    var rejected=false;try{Pump(studio.SaveProjectToAsync(path));}catch(InvalidOperationException ex){rejected=ex.Message.Contains("compatibility copy");}Check(rejected&&buffer.Modified&&buffer.Draft==draft&&studio.Session.Project.After.GetDocumentSource("book.xhtml")==baseline&&original.SequenceEqual(File.ReadAllBytes(path)));
    Pump(studio.SaveProjectToAsync(copy));Check(!studio.Session.HasDrafts&&!studio.Session.Dirty&&original.SequenceEqual(File.ReadAllBytes(path)));var loading=ReviewProject.LoadAsync(copy);Pump(loading);var loaded=loading.GetAwaiter().GetResult();Check(!loaded.RequiresCompatibilityCopy&&loaded.Reviewed.SetEquals(studio.Session.Project.Reviewed)&&loaded.After!.GetDocumentSource("book.xhtml").Contains("retained edit"));studio.CloseTestSession();
});

Test("Project compatibility retains recovered input protection for EPUB and JSON outputs after saving a copy", () =>
{
    foreach(var extension in new[]{".epub",".json"})
    {
        var path=Path.Combine(temp,"protected-recovery"+extension);var project=new ReviewProject {After=NavigationBook()};Pump(project.SaveAsync(path));
        using(var zip=System.IO.Compression.ZipFile.Open(path,System.IO.Compression.ZipArchiveMode.Update))
        {var entry=zip.GetEntry("project.json")!;System.Text.Json.Nodes.JsonObject node;using(var input=entry.Open())node=System.Text.Json.Nodes.JsonNode.Parse(input)!.AsObject();node["Workspace"]!["Version"]=999;entry.Delete();using var output=zip.CreateEntry("project.json").Open();output.Write(System.Text.Encoding.UTF8.GetBytes(node.ToJsonString()));}
        var original=File.ReadAllBytes(path);var studio=new StudioWindow("edit",false);studio.Show();Pump(studio.LoadProjectLiveAsync(path));var copy=path+"-copy.bookproof";Pump(studio.SaveProjectToAsync(copy));Pump(studio.ExecuteAsync("validation"));var buffer=studio.Session.Open(BookSide.Revision,"book.xhtml");var committed=buffer.Draft;studio.Session.UpdateDraft(buffer,committed+"<!-- do not apply on blocked output -->");var draft=buffer.Draft;
        var rejected=false;try{Pump(extension==".epub"?studio.ExportRevisionToAsync(path):studio.ExportValidationReportToAsync(path));}catch(InvalidOperationException ex){rejected=ex.Message.Contains(extension==".epub"?"separate reviewed copy":"different path");}
        Check(rejected&&buffer.Modified&&buffer.Draft==draft&&studio.Session.Project.After!.GetDocumentSource("book.xhtml")==committed&&original.SequenceEqual(File.ReadAllBytes(path)));studio.CloseTestSession();
    }
});

Test("Source navigation keyboard line dialog tag pairing and raw Find retain exact drafts and reject stale carets", () =>
{
    var studio=new StudioWindow("edit",false);studio.Show();Pump(studio.LoadBookAsync(BookSide.Revision,NavigationBook()));Pump(studio.ExecuteAsync("view-code"));var editor=studio.CodeEditors["Revision:book.xhtml"];var buffer=studio.Session.Open(BookSide.Revision,"book.xhtml");var source=editor.Text;
    studio.SourceLineDialogOverride=_=>Task.FromResult<SourceLineChoice?>(new(2,1));editor.TextArea.Focus();studio.KeyPress(Key.G,RawInputModifiers.Control,PhysicalKey.G,"g");studio.KeyRelease(Key.G,RawInputModifiers.Control,PhysicalKey.G,"g");Pump(studio.SourceNavigationTask);Check(editor.TextArea.Caret.Line==2&&editor.TextArea.Caret.Column==1);
    var pending=new TaskCompletionSource<SourceLineChoice?>();studio.SourceLineDialogOverride=_=>pending.Task;var navigation=studio.ExecuteAsync("source-go-line");editor.CaretOffset=0;pending.SetResult(new(3,1));Pump(navigation);Check(editor.CaretOffset==0&&studio.GlobalStatus.Text!.Contains("changed"));
    var opening=source.IndexOf("<title",StringComparison.Ordinal);var closing=source.IndexOf("</title>",StringComparison.Ordinal);editor.Select(opening,0);Pump(studio.ExecuteAsync("source-match-tag"));Check(editor.SelectedText=="</title>"&&editor.SelectionStart==closing,"Closing tag selection was lost");Pump(studio.ExecuteAsync("source-match-tag"));Check(editor.SelectionStart==opening&&editor.SelectedText.StartsWith("<title"));
    studio.FindControl<ComboBox>("StudioFindScope")!.SelectedIndex=1;studio.FindControl<ComboBox>("StudioFindRepresentation")!.SelectedIndex=1;
    editor.TextArea.Focus();studio.KeyPress(Key.H,RawInputModifiers.Control,PhysicalKey.H,"h");studio.KeyRelease(Key.H,RawInputModifiers.Control,PhysicalKey.H,"h");Pump(studio.SourceNavigationTask);Check(studio.FindControl<ComboBox>("StudioFindScope")!.SelectedIndex==0&&studio.FindControl<ComboBox>("StudioFindRepresentation")!.SelectedIndex==0&&studio.FindControl<TextBox>("StudioReplace")!.IsFocused);
    editor.Text="<html><broken>";editor.CaretOffset=8;Pump(studio.ExecuteAsync("source-match-tag"));Check(editor.Text=="<html><broken>"&&buffer.Error!=null&&studio.GlobalStatus.Text!.StartsWith("Source navigation unavailable"));Check(studio.Session.Project.After!.GetDocumentSource("book.xhtml")==source);studio.CloseTestSession();
});
Test("Source navigation local references open current target drafts across tabs and protect originals and external resources", () =>
{
    var studio=new StudioWindow("compare",false);studio.Show();var original=NavigationBook();var book=NavigationBook();var bytes=original.Resources.ToDictionary(r=>r.Key,r=>r.Value.ToArray());Pump(studio.LoadBookAsync(BookSide.Original,original));Pump(studio.LoadBookAsync(BookSide.Revision,book));studio.ActivateBookSource(BookSide.Revision,"nav.xhtml");Pump(studio.ExecuteAsync("view-code"));
    var target=studio.Session.Open(BookSide.Revision,"second.xhtml");studio.Session.UpdateDraft(target,target.Draft.Replace("<body>","<body>\n<p>Unsaved new prefix</p>"));var draft=target.Draft;var nav=studio.CodeEditors["Revision:nav.xhtml"];var navText=nav.Text;nav.CaretOffset=nav.Text.IndexOf("second.xhtml",StringComparison.Ordinal)+2;nav.TextArea.Focus();studio.KeyPress(Key.F12,RawInputModifiers.None,PhysicalKey.F12,null);studio.KeyRelease(Key.F12,RawInputModifiers.None,PhysicalKey.F12,null);Pump(studio.SourceNavigationTask);
    Check(studio.State.ActiveSide==BookSide.Revision&&studio.State.ActivePath=="second.xhtml"&&studio.State.Editor==EditorView.Code);var editor=studio.CodeEditors["Revision:second.xhtml"];Check(editor.SelectedText.Contains("target-heading")&&editor.SelectionStart==draft.IndexOf("<h2",StringComparison.Ordinal)&&target.Draft==draft);
    studio.ActivateBookSource(BookSide.Revision,"nav.xhtml");Pump(studio.ExecuteAsync("view-code"));nav=studio.CodeEditors["Revision:nav.xhtml"];nav.Text=navText.Replace("second.xhtml#target-heading","https://example.com/remote");nav.CaretOffset=nav.Text.IndexOf("https:",StringComparison.Ordinal);Pump(studio.ExecuteAsync("source-open-reference"));Check(studio.State.ActivePath=="nav.xhtml"&&studio.GlobalStatus.Text!.Contains("Only references"));
    nav.Text=navText;nav.CaretOffset=nav.Text.IndexOf("second.xhtml",StringComparison.Ordinal);studio.Session.UpdateDraft(target,draft+"<broken>");var invalid=target.Draft;Pump(studio.ExecuteAsync("source-open-reference"));Check(studio.State.ActivePath=="nav.xhtml"&&target.Draft==invalid&&studio.GlobalStatus.Text!.Contains("invalid draft"));
    studio.Session.UpdateDraft(target,draft.Replace("id=\"target-paragraph\"","id=\"target-heading\"").Replace("id='target-paragraph'","id='target-heading'"));Pump(studio.ExecuteAsync("source-open-reference"));Check(studio.State.ActivePath=="nav.xhtml"&&studio.GlobalStatus.Text!.Contains("ambiguous"));
    studio.ActivateBookSource(BookSide.Original,"nav.xhtml");Pump(studio.ExecuteAsync("view-code"));nav=studio.CodeEditors["Original:nav.xhtml"];nav.CaretOffset=nav.Text.IndexOf("second.xhtml",StringComparison.Ordinal);Check(studio.SearchCommandsFor("source-replace").Single().DisabledReason!=null);Pump(studio.ExecuteAsync("source-open-reference"));Check(studio.State.ActiveSide==BookSide.Original&&studio.State.ActivePath=="second.xhtml"&&studio.CodeEditors["Original:second.xhtml"].IsReadOnly&&bytes.All(r=>original.Resources[r.Key].SequenceEqual(r.Value))&&target.Modified);studio.CloseTestSession();
});
Test("Source navigation line dialog uses bounded source coordinates and cancellation leaves the editor unchanged", () =>
{
    var studio=new StudioWindow("edit",false);studio.Show();Pump(studio.LoadBookAsync(BookSide.Revision,NavigationBook()));Pump(studio.ExecuteAsync("view-code"));var editor=studio.CodeEditors["Revision:book.xhtml"];editor.Select(3,2);var before=editor.Text;studio.SourceLineDialogOverride=_=>Task.FromResult<SourceLineChoice?>(null);Pump(studio.ExecuteAsync("source-go-line"));Check(editor.SelectionStart==3&&editor.SelectionLength==2&&editor.Text==before);
    var dialog=new SourceLineDialog("book.xhtml",new[]{10,3},new(1,8));dialog.Show(studio);var line=dialog.FindControl<NumericUpDown>("SourceGoLine")!;var column=dialog.FindControl<NumericUpDown>("SourceGoColumn")!;line.Value=2;Check(column.Maximum==4&&column.Value<=4);dialog.Close();Pump(studio.ExecuteAsync("view-design"));Check(studio.SearchCommandsFor("source-go-line").Single().DisabledReason!=null);studio.CloseTestSession();
});

Test("Source syntax selection caret and search colors switch live without changing drafts editor identity or shared grammars", () =>
{
    var fixture=new EditingSession(new ReviewProject {After=NavigationBook()});Pump(fixture.ModifyStyleAsync(BookStyles.Defaults[0] with {Properties=new() {["font-family"]="Georgia",["font-size"]="12pt"}}));var book=fixture.Project.After!;var cssPath=book.Resources.Keys.Single(path=>path.EndsWith(".css",StringComparison.OrdinalIgnoreCase));
    var studio=new StudioWindow("compare",false);studio.Show();Pump(studio.LoadBookAsync(BookSide.Original,NavigationBook()));Pump(studio.LoadBookAsync(BookSide.Revision,book));studio.State.ViewFor(BookSide.Original,"book.xhtml").Editor=EditorView.Code;Pump(studio.ExecuteAsync("view-split"));
    Check(studio.CodeEditors.TryGetValue("Revision:book.xhtml",out var xml),studio.GlobalStatus.Text!);var original=studio.CodeEditors["Original:book.xhtml"];var buffer=studio.Session.Open(BookSide.Revision,"book.xhtml");xml!.Text+="<!-- pending invalid source";xml.Select(20,5);xml.CaretOffset=25;xml.TextArea.Focus();var draft=buffer.Draft;var revision=buffer.Revision;var bytes=book.Resources.ToDictionary(r=>r.Key,r=>r.Value.ToArray());
    var global=AvaloniaEdit.Highlighting.HighlightingManager.Instance.GetDefinition("XML");var globalColor=global.GetNamedColor("AttributeValue").Foreground!.GetColor(null);AvaloniaEdit.Highlighting.IHighlightingDefinition? light=null;
    foreach(var theme in new[]{"theme-light","theme-dark","theme-light"})
    {
        Pump(studio.ExecuteAsync(theme));studio.UpdateLayout();Check(ReferenceEquals(xml,studio.CodeEditors["Revision:book.xhtml"])&&buffer.Draft==draft&&buffer.Revision==revision&&xml.SelectionStart==20&&xml.SelectionLength==5&&xml.CaretOffset==25&&original.IsReadOnly&&buffer.CanUndo);
        CheckPalette(xml);CheckPalette(original);Check(global.GetNamedColor("AttributeValue").Foreground!.GetColor(null)==globalColor,"Theme changed the shared library grammar");
        if(theme=="theme-light"){if(light!=null)Check(ReferenceEquals(light,xml.SyntaxHighlighting));light=xml.SyntaxHighlighting;}else Check(!ReferenceEquals(light,xml.SyntaxHighlighting));
    }
    var retired=xml.SyntaxHighlighting;studio.ActivateBookSource(BookSide.Revision,cssPath);Pump(studio.ExecuteAsync("view-code"));var css=studio.CodeEditors["Revision:"+cssPath];Check(css.IsReadOnly&&css.SyntaxHighlighting.Name=="CSS");
    foreach(var theme in new[]{"theme-dark","theme-light"}){Pump(studio.ExecuteAsync(theme));CheckPalette(css);Check(ReferenceEquals(retired,xml.SyntaxHighlighting),"Retired editor retained its theme handler");}
    Check(buffer.Draft==draft&&bytes.All(item=>book.Resources[item.Key].SequenceEqual(item.Value)));studio.CloseTestSession();
    void CheckPalette(AvaloniaEdit.TextEditor editor)
    {
        Avalonia.Media.Color Color(Avalonia.Media.IBrush? brush)=>((Avalonia.Media.ISolidColorBrush)brush!).Color;
        var background=Color(editor.Background);Check(Color(editor.Foreground).A==255&&Contrast(Color(editor.Foreground),background)>=4.5);
        foreach(var color in editor.SyntaxHighlighting.NamedHighlightingColors)Check(color.Foreground?.GetColor(null) is {} foreground&&foreground.A==255&&Contrast(foreground,background)>=4.5,$"Low source contrast: {editor.SyntaxHighlighting.Name}/{color.Name} in {studio.ActualThemeVariant}");
        Check(Contrast(Color(editor.TextArea.SelectionForeground),Color(editor.TextArea.SelectionBrush))>=4.5&&Contrast(Color(editor.TextArea.CaretBrush),background)>=3&&Contrast(Color(editor.LineNumbersForeground),background)>=4.5);
        Check(Contrast(Color(editor.Foreground),Color(editor.SearchResultsBrush))>=4.5&&Color(editor.TextArea.Caret.CaretBrush)==Color(editor.TextArea.CaretBrush));
        Check(Contrast(Color(editor.TextArea.TextView.LinkTextForegroundBrush),background)>=4.5,"Native hyperlink overlay bypassed the source palette");
    }
    double Contrast(Avalonia.Media.Color first,Avalonia.Media.Color second)
    {
        double Linear(byte value){var channel=value/255d;return channel<=.04045?channel/12.92:Math.Pow((channel+.055)/1.055,2.4);}
        double Light(Avalonia.Media.Color color)=>.2126*Linear(color.R)+.7152*Linear(color.G)+.0722*Linear(color.B);
        var a=Light(first);var b=Light(second);return (Math.Max(a,b)+.05)/(Math.Min(a,b)+.05);
    }
});
Test("Optional themed source overview samples large files navigates lines and persists without source mutation", () =>
{
    var book=NavigationBook();var source="<html xmlns='http://www.w3.org/1999/xhtml'><head/><body>\n"+string.Join("\n",Enumerable.Range(1,1800).Select(index=>$"<p>Source overview paragraph {index}.</p>"))+"\n</body></html>";Pump(book.ReplaceDocumentSourceAsync("book.xhtml",source));
    var studio=new StudioWindow("edit",false);studio.Show();studio.State.ViewFor(BookSide.Revision,"book.xhtml").Editor=EditorView.Code;studio.State.Scope=BookViewScope.CurrentHtml;Pump(studio.LoadBookAsync(BookSide.Revision,book));
    var bytes=book.Resources.ToDictionary(item=>item.Key,item=>item.Value.ToArray());var buffer=studio.Session.Open(BookSide.Revision,"book.xhtml");Check(!studio.EditorHost.GetVisualDescendants().OfType<SourceOverview>().Any());
    studio.SourceViewDialogOverride=current=>Task.FromResult<SourceViewChoice?>(current with {Overview=true});Pump(studio.ExecuteAsync("source-view-preferences"));studio.UpdateLayout();
    var map=studio.EditorHost.GetVisualDescendants().OfType<SourceOverview>().Single();var editor=studio.CodeEditors["Revision:book.xhtml"];Check(map.Tag is DocumentLocation {Side:BookSide.Revision,Path:"book.xhtml"}&&map.Bounds.Width==16&&map.Bounds.Height<=320&&map.Bounds.Height>0);
    var peer=Avalonia.Automation.Peers.ControlAutomationPeer.CreatePeerForElement(map);Check(peer!=null&&peer.GetName().Contains("book.xhtml")&&peer.GetHelpText().Contains("source line"),"Source overview must expose its descriptions through an automation peer");
    foreach(var theme in new[]{"theme-dark","theme-light"})
    {
        Pump(studio.ExecuteAsync(theme));studio.UpdateLayout();using var frame=studio.CaptureRenderedFrame();Check(frame!=null&&map.SamplesDrawn>0&&map.SamplesDrawn<=512);
        Check(map.Surface is Avalonia.Media.ISolidColorBrush&&map.Density is Avalonia.Media.ISolidColorBrush&&map.Accent is Avalonia.Media.ISolidColorBrush&&map.Error is Avalonia.Media.ISolidColorBrush);
        map.RaiseEvent(new KeyEventArgs {RoutedEvent=InputElement.KeyDownEvent,Key=Key.End});Check(editor.TextArea.Caret.Line==editor.Document.LineCount&&editor.IsKeyboardFocusWithin);
        map.RaiseEvent(new KeyEventArgs {RoutedEvent=InputElement.KeyDownEvent,Key=Key.Home});Check(editor.CaretOffset==0);
        var point=map.TranslatePoint(new Point(8,map.Bounds.Height/2),studio)!.Value;studio.MouseDown(point,MouseButton.Left);studio.MouseUp(point,MouseButton.Left);Dispatcher.UIThread.RunJobs();Check(Math.Abs(editor.TextArea.Caret.Line-editor.Document.LineCount/2)<=2);
        var color=((Avalonia.Media.ISolidColorBrush)map.Density!).Color;studio.DocumentHost.IsEnabled=false;studio.UpdateLayout();Check(((Avalonia.Media.ISolidColorBrush)map.Density!).Color!=color&&editor.Opacity<1);var caret=editor.CaretOffset;map.RaiseEvent(new KeyEventArgs {RoutedEvent=InputElement.KeyDownEvent,Key=Key.End});Check(editor.CaretOffset==caret);studio.DocumentHost.IsEnabled=true;
    }
    editor.Text+="<broken>";Check(Avalonia.Automation.AutomationProperties.GetName(map)!.Contains("syntax error at line")&&buffer.Error!=null);editor.Text=source;Check(buffer.Error==null&&!buffer.Modified);
    var projectPath=Path.Combine(temp,"source-overview.bookproof");Pump(studio.SaveProjectToAsync(projectPath));Pump(studio.LoadProjectLiveAsync(projectPath));
    Check(studio.State.ViewFor(BookSide.Revision,"book.xhtml").ShowSourceOverview&&studio.EditorHost.GetVisualDescendants().OfType<SourceOverview>().Count()==1&&bytes.All(item=>studio.Session.Project.After!.Resources[item.Key].SequenceEqual(item.Value)));
    var current=studio.CodeEditors["Revision:book.xhtml"];var offset=current.CaretOffset;map.RaiseEvent(new KeyEventArgs {RoutedEvent=InputElement.KeyDownEvent,Key=Key.End});Check(current.CaretOffset==offset,"Retired overview navigated the reopened editor");
    studio.SourceViewDialogOverride=choice=>Task.FromResult<SourceViewChoice?>(choice with {Overview=false});Pump(studio.ExecuteAsync("source-view-preferences"));Check(!studio.EditorHost.GetVisualDescendants().OfType<SourceOverview>().Any()&&!studio.Session.HasDrafts);studio.CloseTestSession();
});
Test("Themed diff text validation icons and read-only source overview retain semantic roles across theme changes", () =>
{
    var studio=(StudioWindow)BookProof.App.App.CreateMainWindow(["--demo"]);studio.Show();Dispatcher.UIThread.RunJobs();Pump(studio.StartupTask);Pump(studio.ExecuteAsync("sync-manual"));
    Avalonia.Media.Color? previousBackground=null;
    foreach(var theme in new[]{"theme-light","theme-dark"})
    {
        Pump(studio.ExecuteAsync(theme));studio.UpdateLayout();var runs=studio.EditorHost.GetVisualDescendants().OfType<SelectableTextBlock>().SelectMany(text=>text.Inlines?.OfType<Run>()??[]).Where(run=>run.Background is Avalonia.Media.ISolidColorBrush).ToArray();
        Check(runs.Length>0&&runs.Any(run=>run.TextDecorations==Avalonia.Media.TextDecorations.Strikethrough)&&runs.Any(run=>run.TextDecorations==Avalonia.Media.TextDecorations.Underline));
        foreach(var run in runs)
        {
            Check(run.Foreground is Avalonia.Media.ISolidColorBrush&&run.Background is Avalonia.Media.ISolidColorBrush);
            var ink=((Avalonia.Media.ISolidColorBrush)run.Foreground!).Color;var paper=((Avalonia.Media.ISolidColorBrush)run.Background!).Color;
            double Linear(byte value){var channel=value/255d;return channel<=.04045?channel/12.92:Math.Pow((channel+.055)/1.055,2.4);}
            double Light(Avalonia.Media.Color color)=>.2126*Linear(color.R)+.7152*Linear(color.G)+.0722*Linear(color.B);
            var a=Light(ink);var b=Light(paper);Check((Math.Max(a,b)+.05)/(Math.Min(a,b)+.05)>=4.5,"Low rendered diff contrast");
        }
        var background=((Avalonia.Media.ISolidColorBrush)runs[0].Background!).Color;if(previousBackground is {} old)Check(old!=background,"Diff did not recolor live");previousBackground=background;
        Check(studio.FindControl<ListBox>("StudioProblems")!.Items.OfType<InspectionRow>().Any(row=>row.Severity=="Warning")&&studio.GlobalStatus.Foreground is Avalonia.Media.ISolidColorBrush);
    }
    var original=studio.Session.Project.Before!;var bytes=original.Resources.ToDictionary(item=>item.Key,item=>item.Value.ToArray());studio.ActivateBookSource(BookSide.Original,"original.html");Pump(studio.ExecuteAsync("view-code"));studio.SourceViewDialogOverride=choice=>Task.FromResult<SourceViewChoice?>(choice with {Overview=true});Pump(studio.ExecuteAsync("source-view-preferences"));
    var map=studio.EditorHost.GetVisualDescendants().OfType<SourceOverview>().Single();map.RaiseEvent(new KeyEventArgs {RoutedEvent=InputElement.KeyDownEvent,Key=Key.End});Check(studio.CodeEditors["Original:original.html"].IsReadOnly&&Avalonia.Automation.AutomationProperties.GetName(map)!.Contains("read-only")&&bytes.All(item=>original.Resources[item.Key].SequenceEqual(item.Value))&&!studio.Session.HasDrafts);studio.CloseTestSession();
});
Test("Inspector PDF preview shares the current raster retains collapsed state and leaves Edit source drafts intact", () =>
{
    var studio=new StudioWindow("edit",false);studio.Show();Pump(studio.LoadBookAsync(BookSide.Revision,NavigationBook()));Pump(studio.ExecuteAsync("view-code"));
    var expander=studio.FindControl<Expander>("StudioInspectorPdf")!;var preview=studio.FindControl<PdfReferenceImage>("StudioInspectorPdfImage")!;var status=studio.FindControl<TextBlock>("StudioInspectorPdfStatus")!;
    Check(!expander.IsExpanded&&preview.Source==null);expander.IsExpanded=true;studio.UpdateLayout();Check(preview.Source==null&&status.Text!.Contains("No PDF")&&!studio.FindControl<Button>("StudioInspectorPdfNext")!.IsEnabled);
    var buffer=studio.Session.Open(BookSide.Revision,"book.xhtml");studio.Session.UpdateDraft(buffer,buffer.Draft+"<!-- preview draft -->");var draft=buffer.Draft;var bytes=File.ReadAllBytes(Path.Combine(root,"samples/source.pdf"));var calls=0;
    studio.PdfRenderer=new PdfPageCache((_,page)=>{Interlocked.Increment(ref calls);return PdfPng(80+page);});Pump(studio.LoadLivePdfAsync(bytes,"inspector.pdf"));
    var editor=studio.CodeEditors["Revision:book.xhtml"];editor.Select(15,5);editor.CaretOffset=20;var raster=preview.Source;Check(raster!=null&&status.Text!.Contains("PDF page 1 of "+studio.LivePdfCount)&&calls==1);
    var version=studio.Session.ChangeVersion;expander.IsExpanded=false;Check(preview.Source==null);expander.IsExpanded=true;Check(ReferenceEquals(raster,preview.Source)&&calls==1&&studio.Session.ChangeVersion==version&&editor.SelectionLength==5);
    studio.FindControl<Button>("StudioInspectorPdfNext")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Pump(studio.PdfRenderTask);Check(studio.Session.Project.PdfPage==2&&!studio.State.PdfFocused&&studio.State.Mode==WorkMode.Edit&&studio.State.ActivePath=="book.xhtml"&&ReferenceEquals(editor,studio.CodeEditors["Revision:book.xhtml"])&&buffer.Draft==draft);
    Pump(studio.ExecuteAsync("pdf-night-colors"));Check(status.Text!.Contains("Night colors")&&Avalonia.Automation.AutomationProperties.GetName(preview)!.Contains("display only"));
    Pump(studio.ExecuteAsync("three-way"));var full=studio.EditorHost.GetVisualDescendants().OfType<PdfReferenceImage>().Single();Check(expander.IsExpanded&&ReferenceEquals(full.Source,preview.Source));
    studio.PdfRegionDialogOverride=region=>Task.FromResult<PdfReferenceRegion?>(region);Pump(studio.ExecuteAsync("pdf-reference-region"));Check(preview.Region!=null&&preview.Region==full.Region&&studio.Session.Project.PdfVerifications.Count==0);
    Pump(studio.ExecuteAsync("pdf-previous"));Check(ReferenceEquals(preview.Source,full.Source)&&preview.Region==null);Pump(studio.ExecuteAsync("pdf-next"));Check(preview.Region!=null&&preview.Region==full.Region);
    expander.IsExpanded=false;studio.ActivateBookSource(BookSide.Revision,"book.xhtml");Pump(studio.ExecuteAsync("view-split"));Check(studio.State.Editor==EditorView.Split&&!expander.IsExpanded&&preview.Source==null&&buffer.Draft==draft&&studio.Session.Project.PdfBytes!.SequenceEqual(bytes));
    studio.CloseTestSession();Check(preview.Source==null);
});
Test("Inspector PDF preview hides stale pages offers retry and clears when opening a project without a scan", () =>
{
    var studio=new StudioWindow("edit",false);studio.Show();Pump(studio.LoadBookAsync(BookSide.Revision,NavigationBook()));var expander=studio.FindControl<Expander>("StudioInspectorPdf")!;expander.IsExpanded=true;
    var preview=studio.FindControl<PdfReferenceImage>("StudioInspectorPdfImage")!;var status=studio.FindControl<TextBlock>("StudioInspectorPdfStatus")!;var release=new ManualResetEventSlim();var started=new ManualResetEventSlim();var block=true;
    studio.PdfRenderer=new PdfPageCache((_,page)=>{if(page==2&&block){started.Set();if(!release.Wait(TimeSpan.FromSeconds(10)))throw new TimeoutException("Preview worker was not released");throw new IOException("Preview render failure");}return PdfPng(70+page);});
    Pump(studio.LoadLivePdfAsync(File.ReadAllBytes(Path.Combine(root,"samples/source.pdf")),"preview-errors.pdf"));Check(preview.Source!=null);
    var pending=studio.ExecuteAsync("pdf-next");WaitForUi(()=>started.IsSet);Check(preview.Source==null&&!preview.IsVisible&&status.Text!.Contains("Rendering PDF page 2"));release.Set();Pump(pending);
    Check(preview.Source==null&&status.Text!.Contains("Preview render failure")&&studio.FindControl<Button>("StudioInspectorPdfRetry")!.IsVisible);block=false;
    studio.FindControl<Button>("StudioInspectorPdfRetry")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Pump(studio.PdfRenderTask);Check(preview.Source!=null&&!studio.FindControl<Button>("StudioInspectorPdfRetry")!.IsVisible&&status.Text!.Contains("PDF page 2"));
    var withoutPdf=new ReviewProject {After=NavigationBook()};var path=Path.Combine(temp,"inspector-without-pdf.bookproof");Pump(withoutPdf.SaveAsync(path));Pump(studio.LoadProjectLiveAsync(path));
    Check(preview.Source==null&&!preview.IsVisible&&status.Text!.Contains("No PDF")&&expander.IsExpanded&&!studio.FindControl<Button>("StudioInspectorPdfNext")!.IsEnabled);studio.CloseTestSession();
});
Test("PDF night display transforms a copy while original raster colors dimensions and cache input remain intact", () =>
{
    var png=PdfColorPng();var copy=png.ToArray();using var original=PdfDisplayBitmap.Create(png,false);using var night=PdfDisplayBitmap.Create(png,true);
    Check(original.PixelSize==night.PixelSize&&night.PixelSize==new PixelSize(4,1)&&png.SequenceEqual(copy));Check(PdfPixel(original,0)==SkiaSharp.SKColors.Black&&PdfPixel(original,1)==SkiaSharp.SKColors.White);
    var paper=PdfPixel(night,1);var ink=PdfPixel(night,0);Check(Math.Abs(paper.Red-27)<=1&&Math.Abs(paper.Green-36)<=1&&Math.Abs(paper.Blue-43)<=1,$"Night paper was {paper}");Check(Math.Abs(ink.Red-217)<=1&&Math.Abs(ink.Green-227)<=1&&Math.Abs(ink.Blue-234)<=1,$"Night ink was {ink}");
    using var restored=PdfDisplayBitmap.Create(png,false);for(var x=0;x<4;x++)Check(PdfPixel(restored,x)==PdfPixel(original,x));
});
Test("PDF night colors stay independent of app and EPUB paper themes retain drafts and reopen with the project", () =>
{
    var studio=(StudioWindow)BookProof.App.App.CreateMainWindow(["--demo"]);studio.Show();Dispatcher.UIThread.RunJobs();Pump(studio.StartupTask);Pump(studio.ExecuteAsync("three-way"));Pump(studio.ExecuteAsync("sync-manual"));studio.ActivateBookSource(BookSide.Revision,"book.xhtml");Pump(studio.ExecuteAsync("view-code"));var bytes=studio.Session.Project.PdfBytes!.ToArray();var book=studio.Session.Project.After!;var baseline=book.Resources.ToDictionary(r=>r.Key,r=>r.Value.ToArray());
    var calls=0;var png=PdfColorPng();studio.PdfRenderer.Dispose();studio.PdfRenderer=new((_,_)=>{Interlocked.Increment(ref calls);return png;});studio.PdfRenderer.Bind(studio.Session.Project.PdfBytes);Pump(studio.ExecuteAsync("pdf-retry"));
    var image=studio.EditorHost.GetVisualDescendants().OfType<PdfReferenceImage>().Single();var original=image.Source;Pump(studio.ExecuteAsync("theme-dark"));Check(!studio.State.PdfView.NightColors&&ReferenceEquals(original,image.Source));Pump(studio.ExecuteAsync("paper-theme"));image=studio.EditorHost.GetVisualDescendants().OfType<PdfReferenceImage>().Single();Check(!studio.State.PdfView.NightColors&&ReferenceEquals(original,image.Source));
    var source=studio.CodeEditors["Revision:book.xhtml"];var buffer=studio.Session.Open(BookSide.Revision,"book.xhtml");source.Text+="<!-- retained during PDF appearance -->";var draft=buffer.Draft;source.TextArea.Focus();var page=studio.Session.Project.PdfPage;var cached=studio.PdfRenderer.CachedBytes;var zoom=studio.State.PdfView.Zoom;
    var command=studio.ExecuteAsync("pdf-night-colors");Pump(command);Check(studio.State.PdfView.NightColors&&calls==1&&studio.PdfRenderer.CachedBytes==cached&&studio.Session.Project.PdfPage==page&&studio.State.PdfView.Zoom==zoom);Check(ReferenceEquals(source,studio.CodeEditors["Revision:book.xhtml"])&&source.IsKeyboardFocusWithin&&buffer.Draft==draft&&baseline.All(r=>book.Resources[r.Key].SequenceEqual(r.Value))&&studio.Session.Project.PdfBytes!.SequenceEqual(bytes));
    Check(PdfPixel((Avalonia.Media.Imaging.Bitmap)image.Source!,1).Red<=28&&Avalonia.Automation.AutomationProperties.GetName(image)!.Contains("display only")&&studio.Commands["pdf-night-colors"].OfType<MenuItem>().Single().IsChecked==true);
    var item=studio.Commands["pdf-night-colors"].OfType<MenuItem>().Single();item.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));Pump(studio.PdfRenderTask);Check(!studio.State.PdfView.NightColors,$"Menu did not disable night (enabled {item.IsEnabled}, effective {item.IsEffectivelyEnabled}): {studio.GlobalStatus.Text}");Check(PdfPixel((Avalonia.Media.Imaging.Bitmap)image.Source!,1)==SkiaSharp.SKColors.White,$"Menu left night pixel: {PdfPixel((Avalonia.Media.Imaging.Bitmap)image.Source!,1)}; {studio.GlobalStatus.Text}");Check(calls==1,$"Appearance requested {calls} native page renders");Check(buffer.Draft==draft,"Menu changed the source draft");
    Pump(studio.ExecuteAsync("pdf-night-colors"));var path=Path.Combine(temp,"pdf-night.bookproof");Pump(studio.SaveProjectToAsync(path));Pump(studio.LoadProjectLiveAsync(path));Check(studio.State.PdfView.NightColors&&studio.Session.Project.PdfBytes!.SequenceEqual(bytes)&&studio.Session.Project.After!.GetDocumentSource("book.xhtml")==draft&&studio.Commands["pdf-night-colors"].OfType<MenuItem>().Single().IsChecked==true);
    var regionDialogs=0;studio.PdfRegionDialogOverride=region=>{regionDialogs++;return Task.FromResult<PdfReferenceRegion?>(region);};studio.Commands["pdf-reference-region"].OfType<MenuItem>().Single().RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));Dispatcher.UIThread.RunJobs();Check(regionDialogs==1&&studio.Session.Project.PdfRegions.Count==1&&studio.State.PdfView.NightColors);image=studio.EditorHost.GetVisualDescendants().OfType<PdfReferenceImage>().Single();Check(Avalonia.Automation.AutomationProperties.GetHelpText(image)!.Contains("Night colors")&&Avalonia.Automation.AutomationProperties.GetHelpText(image)!.Contains("Manual reference rectangle"));
    Pump(studio.LoadLivePdfAsync(bytes.ToArray(),"replacement-scan.pdf"));Check(!studio.State.PdfView.NightColors&&studio.Session.Project.PdfBytes!.SequenceEqual(bytes));studio.CloseTestSession();
});
Test("PDF night display cannot be replaced by a late original-color page request", () =>
{
    var studio=(StudioWindow)BookProof.App.App.CreateMainWindow(["--demo"]);studio.Show();Dispatcher.UIThread.RunJobs();Pump(studio.StartupTask);Pump(studio.ExecuteAsync("three-way"));Pump(studio.ExecuteAsync("sync-manual"));
    studio.Session.Project.PdfPage=1;using var gate=new ManualResetEventSlim();var entered=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);studio.PdfRenderer.Dispose();studio.PdfRenderer=new((_,page)=>{if(page==2){entered.TrySetResult();gate.Wait();}return PdfColorPng();});studio.PdfRenderer.Bind(studio.Session.Project.PdfBytes);Pump(studio.ExecuteAsync("pdf-retry"));
    var input=studio.EditorHost.GetVisualDescendants().OfType<NumericUpDown>().Single();input.Value=2;Dispatcher.UIThread.RunJobs();var old=studio.PdfRenderTask;Pump(entered.Task);var night=studio.ExecuteAsync("pdf-night-colors");input.Value=1;Dispatcher.UIThread.RunJobs();Pump(studio.PdfRenderTask);var image=studio.EditorHost.GetVisualDescendants().OfType<PdfReferenceImage>().Single();Check(studio.State.PdfView.NightColors&&PdfPixel((Avalonia.Media.Imaging.Bitmap)image.Source!,1).Red<=28);gate.Set();Pump(old);Pump(night);Check(studio.Session.Project.PdfPage==1&&studio.State.PdfView.NightColors&&PdfPixel((Avalonia.Media.Imaging.Bitmap)image.Source!,1).Red<=28);studio.CloseTestSession();
});

Test("Brand logo uses an independent vector asset with live themed contrast at compact sizes", () =>
{
    var studio=new StudioWindow("edit",false);studio.Show();var logo=studio.FindControl<Border>("StudioBrandMark")!;var mark=logo.GetVisualDescendants().OfType<Avalonia.Controls.Shapes.Path>().Single();var geometry=mark.Data;var light=default(Avalonia.Media.Color);var dark=default(Avalonia.Media.Color);
    double Luminance(Avalonia.Media.Color color){double Linear(byte value){var x=value/255d;return x<=.04045?x/12.92:Math.Pow((x+.055)/1.055,2.4);}return .2126*Linear(color.R)+.7152*Linear(color.G)+.0722*Linear(color.B);}
    double Contrast(Avalonia.Media.Color a,Avalonia.Media.Color b){var x=Luminance(a);var y=Luminance(b);return (Math.Max(x,y)+.05)/(Math.Min(x,y)+.05);}
    foreach(var theme in new[]{"light","dark","light"})
    {
        Pump(studio.ExecuteAsync("theme-"+theme));Dispatcher.UIThread.RunJobs();studio.UpdateLayout();var ink=(Avalonia.Media.ISolidColorBrush)mark.Fill!;var background=(Avalonia.Media.ISolidColorBrush)logo.Background!;var canvas=(Avalonia.Media.ISolidColorBrush)studio.Background!;
        Check(ink.Opacity==1&&background.Opacity==1&&ink.Color.A==255&&background.Color.A==255&&Contrast(ink.Color,background.Color)>=4.5&&Contrast(background.Color,canvas.Color)>=3,$"Brand contrast failed in {theme}");Check(ReferenceEquals(geometry,mark.Data)&&!mark.Classes.Contains("studio-icon")&&mark.Stroke==null&&Avalonia.Automation.AutomationProperties.GetAccessibilityView(logo)==Avalonia.Automation.AccessibilityView.Raw&&!logo.GetVisualDescendants().OfType<TextBlock>().Any());
        if(theme=="light")light=ink.Color;else dark=ink.Color;
        foreach(var size in new[]{16,20,24,26}){logo.Width=logo.Height=size;studio.UpdateLayout();Check(logo.Bounds.Width==size&&logo.Bounds.Height==size&&mark.Bounds.Width>0&&mark.Bounds.Height>0);}
        if(Environment.GetEnvironmentVariable("BOOKPROOF_CAPTURE_DIR") is {Length:>0} captures){Directory.CreateDirectory(captures);studio.CaptureRenderedFrame()?.Save(Path.Combine(captures,"brand-"+theme+".png"),Avalonia.Media.Imaging.PngBitmapEncoderOptions.Default);}
    }
    Check(light!=dark);studio.CloseTestSession();
});

Test("Appearance persists and native System restores OS tracking", () =>
{
    StudioAppearance.SettingsPath = Path.Combine(temp, "appearance.json");
    var studio = new StudioWindow("compare", false);
    studio.Show();
    Pump(studio.ExecuteAsync("theme-dark"));
    Check(studio.ActualThemeVariant == Avalonia.Styling.ThemeVariant.Dark);
    StudioAppearance.Apply(AppearancePreference.Light, false);
    StudioAppearance.Load();
    Check(StudioAppearance.Current == AppearancePreference.Dark);
    Pump(studio.ExecuteAsync("theme-system"));
    Check(Application.Current!.RequestedThemeVariant == Avalonia.Styling.ThemeVariant.Default);
    studio.CloseTestSession();
    StudioAppearance.Apply(AppearancePreference.Light, false);
});

window.CloseTestSession();
Directory.Delete(temp, true);
Console.WriteLine($"\n{passed} GUI checks passed; {failed} failed.");
return failed == 0 ? 0 : 1;

T Find<T>(string name) where T : Control => window.FindControl<T>(name) ?? throw new Exception("Missing control " + name);
void Check(bool condition, string message = "Assertion failed") { if (!condition) throw new Exception(message); }
IEnumerable<TreeViewItem> TreeNodes(ItemsControl parent)
{
    foreach(var node in parent.Items.OfType<TreeViewItem>())
    {yield return node;foreach(var child in TreeNodes(node))yield return child;}
}
Book NavigationBook()=>Task.Run(async()=>
{
    var book=await Book.LoadAsync(Path.Combine(root,"samples/revision.epub"));var package=Book.ReadXml(book.Resources[book.PackagePath!]);var ns=package.Root!.Name.Namespace;
    package.Descendants(ns+"manifest").Single().Add(new System.Xml.Linq.XElement(ns+"item",new System.Xml.Linq.XAttribute("id","second"),new System.Xml.Linq.XAttribute("href","second.xhtml"),new System.Xml.Linq.XAttribute("media-type","application/xhtml+xml")));
    package.Descendants(ns+"spine").Single().Add(new System.Xml.Linq.XElement(ns+"itemref",new System.Xml.Linq.XAttribute("idref","second")));
    book.Resources[book.PackagePath!]=System.Text.Encoding.UTF8.GetBytes(package.ToString());
    var paragraphs=string.Join("\n",Enumerable.Range(0,45).Select(i=>$"<p>Paragraph {i}: Enough text to place the target beyond the initial viewport.</p>"));
    book.Resources["second.xhtml"]=System.Text.Encoding.UTF8.GetBytes("<html xmlns='http://www.w3.org/1999/xhtml'><head><title>Navigation</title></head><body>\n<h1 id='start'>Shared title</h1>\n"+paragraphs+"\n<h2 id='target-heading'>Shared title</h2>\n<p id='target-paragraph'>Target <span id='inline-anchor'>inline anchor</span>.</p></body></html>");
    book.Resources["nav.xhtml"]=System.Text.Encoding.UTF8.GetBytes("<html xmlns='http://www.w3.org/1999/xhtml'><head><title>Contents</title></head><body><h1 id='toc-heading'>Contents</h1><nav id='contents'><ol><li><a href='second.xhtml#target-heading'>Second chapter</a></li></ol></nav></body></html>");
    return await Book.LoadBytesAsync(book.Name,await book.ExportBytesAsync());
}).GetAwaiter().GetResult();
void PumpPosition(StudioWindow studio)
{
    for(var i=0;i<20;i++){var current=studio.PositionStatusTask;Pump(current);if(ReferenceEquals(current,studio.PositionStatusTask))return;}
    throw new Exception("Position status did not settle after queued view updates.");
}
void ScrollSource(AvaloniaEdit.TextEditor editor,double y)
{
    var scroll=editor.TextArea.GetVisualAncestors().OfType<ScrollViewer>().First(s=>s.GetVisualAncestors().Contains(editor));scroll.Offset=new(scroll.Offset.X,y);
}
byte[] PdfPng(int width)
{
    using var bitmap=new SkiaSharp.SKBitmap(width,40);using var canvas=new SkiaSharp.SKCanvas(bitmap);canvas.Clear(SkiaSharp.SKColors.White);
    using var encoded=bitmap.Encode(SkiaSharp.SKEncodedImageFormat.Png,100);return encoded.ToArray();
}
byte[] PdfColorPng()
{
    using var bitmap=new SkiaSharp.SKBitmap(4,1);bitmap.SetPixel(0,0,SkiaSharp.SKColors.Black);bitmap.SetPixel(1,0,SkiaSharp.SKColors.White);bitmap.SetPixel(2,0,SkiaSharp.SKColors.Red);bitmap.SetPixel(3,0,new SkiaSharp.SKColor(100,120,140));using var data=bitmap.Encode(SkiaSharp.SKEncodedImageFormat.Png,100);return data.ToArray();
}
SkiaSharp.SKColor PdfPixel(Avalonia.Media.Imaging.Bitmap bitmap,int x)
{using var stream=new MemoryStream();bitmap.Save(stream,Avalonia.Media.Imaging.PngBitmapEncoderOptions.Default);using var decoded=SkiaSharp.SKBitmap.Decode(stream.ToArray());return decoded.GetPixel(x,0);}
void RunFind(StudioWindow studio,string query,int scope)
{
    Pump(studio.ExecuteAsync("find"));studio.FindControl<ComboBox>("StudioFindScope")!.SelectedIndex=scope;
    studio.FindControl<TextBox>("StudioFind")!.Text=query;Dispatcher.UIThread.RunJobs();Pump(studio.ExecuteAsync("find-run"));
}
void Test(string name, Action body)
{
    var filter=Environment.GetEnvironmentVariable("BOOKPROOF_TEST_FILTER");
    if(!string.IsNullOrWhiteSpace(filter)&&!name.Contains(filter,StringComparison.OrdinalIgnoreCase))return;
    try { body(); passed++; Console.WriteLine("PASS " + name); }
    catch (Exception ex) { failed++; Console.WriteLine("FAIL " + name + ": " + ex); }
}
void Pump(Task task)
{
    var watch = System.Diagnostics.Stopwatch.StartNew();
    while (!task.IsCompleted && watch.Elapsed < TimeSpan.FromSeconds(20)) { Dispatcher.UIThread.RunJobs(); Thread.Sleep(1); }
    if (!task.IsCompleted) throw new TimeoutException("UI task did not complete");
    task.GetAwaiter().GetResult(); Dispatcher.UIThread.RunJobs();
}

void WaitForUi(Func<bool> ready)
{
    var watch=System.Diagnostics.Stopwatch.StartNew();
    while(!ready()&&watch.Elapsed<TimeSpan.FromSeconds(20)){Dispatcher.UIThread.RunJobs();Thread.Sleep(1);}
    Check(ready(),"The expected UI state did not arrive.");
}
