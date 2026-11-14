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

var failed = 0;
var passed = 0;
var temp = Path.Combine(Path.GetTempPath(), "bookproof-ui-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(temp);
Environment.SetEnvironmentVariable("XDG_DATA_HOME", temp);
BookProof.App.App.ConfigureFonts(AppBuilder.Configure<BookProof.App.App>().UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false }).UseSkia()).SetupWithoutStarting();
var root = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../"));
var project = new ReviewProject
{
    Before = Task.Run(() => Book.LoadAsync(Path.Combine(root, "samples/original.html"))).GetAwaiter().GetResult(),
    After = Task.Run(() => Book.LoadAsync(Path.Combine(root, "samples/revision.epub"))).GetAwaiter().GetResult(),
};
var window = new MainWindow();
Set("_project", project);
window.Show();
Pump((Task)Call("RefreshAsync")!);

Test("Compact ribbon collapses and expands", () =>
{
    var ribbon = Find<TabControl>("Ribbon");
    Call("ToggleRibbon_Click", null, new RoutedEventArgs());
    Check(ribbon.Classes.Contains("collapsed"));
    Call("ToggleRibbon_Click", null, new RoutedEventArgs());
    Check(!ribbon.Classes.Contains("collapsed"));
});
Test("EPUB tree opens a heading at its source offset", () =>
{
    var tree = Find<TreeView>("FileTree");
    var reading = (TreeViewItem)tree.Items[0]!;
    var file = (TreeViewItem)reading.Items[0]!;
    var heading = (TreeViewItem)file.Items[0]!;
    tree.SelectedItem = heading;
    Dispatcher.UIThread.RunJobs();
    var tabs = Find<TabControl>("HtmlTabs");
    var editor = (TextBox)((TabItem)tabs.SelectedItem!).Content!;
    Check(!editor.IsReadOnly && editor.Text![editor.CaretIndex..].StartsWith("<h1"), "Heading navigation missed source tag");
});
Test("Source tabs keep drafts while navigating and apply with Undo", () =>
{
    var tabs = Find<TabControl>("HtmlTabs");
    var mainTab = (TabItem)tabs.SelectedItem!;
    var editor = (TextBox)mainTab.Content!;
    editor.Text = editor.Text!.Replace("OCR error", "OCR correction");
    Call("OpenSource", false, "nav.xhtml", null);
    Check(tabs.ItemCount == 2);
    tabs.SelectedItem = mainTab;
    Check(editor.Text!.Contains("OCR correction"));
    var previous = Get<ReviewProject>("_project").After;
    Pump((Task)Call("ApplyHtmlDraftsAsync")!);
    Check(previous != Get<ReviewProject>("_project").After);
    Check(Get<ReviewProject>("_project").After!.GetDocumentSource("book.xhtml").Contains("OCR correction"));
    Check(Get<Stack<byte[]>>("_undo").Count == 1);
    var before = Task.Run(() => Book.LoadBytesAsync("undo.epub", Get<Stack<byte[]>>("_undo").Peek())).GetAwaiter().GetResult();
    Check(before.GetDocumentSource("book.xhtml").Contains("OCR error"));
});
Test("An invalid draft leaves every document unchanged and keeps drafts open", () =>
{
    var before = Get<ReviewProject>("_project").After!;
    var originalMain = before.GetDocumentSource("book.xhtml");
    Call("OpenSource", false, "book.xhtml", null);
    var tabs = Find<TabControl>("HtmlTabs");
    var mainTab = (TabItem)tabs.SelectedItem!;
    ((TextBox)mainTab.Content!).Text = originalMain.Replace("OCR correction", "Pending correction");
    Call("OpenSource", false, "nav.xhtml", null);
    var navTab = (TabItem)tabs.SelectedItem!;
    ((TextBox)navTab.Content!).Text = "<html><broken>";
    var rejected = false;
    try { Pump((Task)Call("ApplyHtmlDraftsAsync")!); } catch (InvalidDataException) { rejected = true; }
    Check(rejected && ReferenceEquals(before, Get<ReviewProject>("_project").After));
    Check(before.GetDocumentSource("book.xhtml") == originalMain);
    Check(((TextBox)mainTab.Content!).Text!.Contains("Pending correction"));
    Call("DiscardHtml_Click", null, new RoutedEventArgs());
    tabs.SelectedItem = mainTab;
    Call("DiscardHtml_Click", null, new RoutedEventArgs());
});
Test("Original and non-content resources open read only", () =>
{
    Call("OpenSource", true, "original.html", null);
    var tabs = Find<TabControl>("HtmlTabs");
    Check(((TextBox)((TabItem)tabs.SelectedItem!).Content!).IsReadOnly);
    Call("OpenSource", false, "book.opf", null);
    Check(((TextBox)((TabItem)tabs.SelectedItem!).Content!).IsReadOnly);
});
Test("Docking and floating preserve editor content and state", () =>
{
    var workspace = Get<DockWorkspace>("_workspace");
    var panes = (System.Collections.IDictionary)workspace.GetType().GetField("_panes", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(workspace)!;
    var pane = panes["html"]!;
    var panel = Find<Border>("HtmlPanel");
    var tabs = Find<TabControl>("HtmlTabs");
    var count = tabs.ItemCount;
    workspace.GetType().GetMethod("Dock", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(workspace, [pane, DockRegion.Right, null]);
    Check(panel.Parent is TabItem && tabs.ItemCount == count);
    workspace.GetType().GetMethod("Float", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(workspace, [pane]);
    Dispatcher.UIThread.RunJobs();
    var floating = (Window)pane.GetType().GetProperty("Floating")!.GetValue(pane)!;
    Check(floating.IsVisible && tabs.ItemCount == count);
    floating.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.F1, KeyModifiers = KeyModifiers.Control });
    Check(Find<TabControl>("Ribbon").Classes.Contains("collapsed"), "Floating window did not forward workspace shortcuts");
    floating.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.F1, KeyModifiers = KeyModifiers.Control });
    floating.Close();
    Dispatcher.UIThread.RunJobs();
    Check(pane.GetType().GetProperty("Floating")!.GetValue(pane) == null, "Closing float did not redock");
    Check(panel.Parent is TabItem && tabs.ItemCount == count);
    workspace.Reset();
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

Set("_closingApproved", true);
window.Close();
Directory.Delete(temp, true);
Console.WriteLine($"\n{passed} GUI checks passed; {failed} failed.");
return failed == 0 ? 0 : 1;

T Find<T>(string name) where T : Control => window.FindControl<T>(name) ?? throw new Exception("Missing control " + name);
void Set(string name, object value) => typeof(MainWindow).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(window, value);
T Get<T>(string name) => (T)typeof(MainWindow).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(window)!;
object? Call(string name, params object?[] args) => typeof(MainWindow).GetMethod(name, BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(window, args);
void Check(bool condition, string message = "Assertion failed") { if (!condition) throw new Exception(message); }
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
