using System.IO.Compression;
using System.Text;
using System.Xml.Linq;
using BookProof.Core;

var passed = 0;
var failed = 0;
async Task Test(string name, Func<Task> body)
{
    try { await body(); Console.WriteLine("PASS " + name); passed++; }
    catch (Exception e) { Console.WriteLine("FAIL " + name + ": " + e); failed++; }
}
void Check(bool condition, string message = "Assertion failed") { if (!condition) throw new Exception(message); }
Task<Book> Html(string body, string head = "", string name = "test.html") => Book.LoadBytesAsync(name, Encoding.UTF8.GetBytes($"<html xmlns:epub='http://www.idpf.org/2007/ops'><head><title>Test</title>{head}</head><body>{body}</body></html>"));
Comparison Compare(Book a, Book b, TextScope scope = TextScope.MainText) => ComparisonEngine.Compare(a, b, new CompareOptions(Scope: scope));
var note = "<aside id='n1' epub:type='footnote'><a href='#r1'>1</a><p>Tekst fusnote.</p></aside>";
var reference = "<a id='r1' href='#n1' epub:type='noteref'>[1]</a>";

await Test("Docking state normalizes clones and preserves logical groups hidden floating pins and selected identities", () =>
{
    var state=WorkspaceDockingState.Normalize(null);state.Panes["find"]=new() {Region=ToolDockRegion.Right,Order=999,Floating=true,Pinned=true,Bounds=new() {HasPosition=true,X=double.NaN,Y=-99999999,Width=double.PositiveInfinity,Height=-1,Scale=99}};state.Panes["future-tool"]=new();state.Selected[ToolDockRegion.Right]="find";state.Selected[ToolDockRegion.Left]="book";var restored=WorkspaceDockingState.Normalize(state);
    Check(restored.Panes.Count==7&&restored.Panes["find"].Region==ToolDockRegion.Right&&restored.Panes["find"].Order==100&&restored.Panes["find"].Floating&&restored.Panes["find"].Pinned&&restored.Panes["find"].Bounds.X==0&&restored.Panes["find"].Bounds.Width==850&&restored.Panes["find"].Bounds.Height==250&&restored.Panes["find"].Bounds.Scale==8&&!restored.Selected.ContainsKey(ToolDockRegion.Right)&&restored.Selected[ToolDockRegion.Left]=="book");restored.Panes["find"].Bounds.X=40;Check(double.IsNaN(state.Panes["find"].Bounds.X));Check(WorkspaceDockingState.Normalize(new() {Version=999}).Panes["find"].Region==ToolDockRegion.Bottom);return Task.CompletedTask;
});
await Test("Floating tool bounds remain reachable after monitor removal negative origins and DPI changes without mutating saved coordinates", () =>
{
    var saved=new FloatingToolBounds {HasPosition=true,X=6000,Y=-4000,Width=1800,Height=1400,Scale=1};var fitted=WorkspaceDockingState.KeepReachable(saved,[new(0,40,1600,860,2)]);Check(fitted.X==0&&fitted.Y==40&&fitted.Width==800&&fitted.Height==430&&fitted.Scale==2&&saved.X==6000&&saved.Width==1800);
    var left=WorkspaceDockingState.KeepReachable(new() {HasPosition=true,X=-1200,Y=20,Width=600,Height=400},[new(0,0,1920,1080),new(-1280,0,1280,1024)]);Check(left.X==-1200&&left.Y==20);var fallback=WorkspaceDockingState.KeepReachable(new() {X=double.NaN,Y=double.PositiveInfinity},[]);Check(double.IsFinite(fallback.X)&&double.IsFinite(fallback.Y)&&fallback.Width<=1920&&fallback.Height<=1080);return Task.CompletedTask;
});
await Test("Future docking versions retain protected original project bytes and restore safe tool defaults", async () =>
{
    var project=new ReviewProject();project.Workspace.Docking=WorkspaceDockingState.Normalize(null);var path=Path.Combine(Path.GetTempPath(),Guid.NewGuid()+".bookproof");try
    {
        await project.SaveAsync(path);using(var zip=ZipFile.Open(path,ZipArchiveMode.Update)){var entry=zip.GetEntry("project.json")!;System.Text.Json.Nodes.JsonNode node;using(var input=entry.Open())node=System.Text.Json.Nodes.JsonNode.Parse(input)!;node["Workspace"]!["Docking"]!["Version"]=999;entry.Delete();using var output=zip.CreateEntry("project.json").Open();output.Write(Encoding.UTF8.GetBytes(node.ToJsonString()));}var bytes=await File.ReadAllBytesAsync(path);var loaded=await ReviewProject.LoadAsync(path);Check(loaded.RequiresCompatibilityCopy&&loaded.LoadWarnings.Any(warning=>warning.Contains("docking"))&&loaded.Workspace.Docking!.Version==WorkspaceDockingState.CurrentVersion);var rejected=false;try{await loaded.SaveAsync(path);}catch(InvalidOperationException){rejected=true;}Check(rejected&&(await File.ReadAllBytesAsync(path)).SequenceEqual(bytes));
    }
    finally{File.Delete(path);}
});

await Test("Explicit empty document lists preserve closed views while retaining resources and inactive editor context", async () =>
{
    var book=await Html("<p>Retained book.</p>",name:"closed.html");var state=new WorkspaceState {Mode=WorkMode.Compare,ActiveSide=BookSide.Original,ActivePath=null};state.OpenDocuments[BookSide.Original]=[];state.ViewFor(BookSide.Original,"closed.html").SelectionStart=4;state.ViewFor(BookSide.Original,"closed.html").SelectionEnd=10;var path=Path.Combine(Path.GetTempPath(),Guid.NewGuid()+".bookproof");
    try{await new ReviewProject {Before=book,Workspace=state}.SaveAsync(path);var loaded=await ReviewProject.LoadAsync(path);Check(loaded.Workspace.ActivePath==null&&loaded.Workspace.OpenDocuments[BookSide.Original].Count==0&&loaded.Workspace.ResourceFor(BookSide.Original,loaded.Before!)==null&&loaded.Workspace.ViewFor(BookSide.Original,"closed.html").SelectionStart==4&&loaded.Before!.GetDocumentSource("closed.html")==book.GetDocumentSource("closed.html"));loaded.Workspace.ActivePath="closed.html";Check(loaded.Workspace.OpenDocumentPathsFor(BookSide.Original,loaded.Before!).SequenceEqual(new[]{"closed.html"}));}finally{File.Delete(path);}
});

await Test("Versioned project manifests retain review proof calibration profile and independent editor locations together", async () =>
{
    var samples=Path.GetFullPath(Path.Combine(AppContext.BaseDirectory,"../../../../../samples"));var before=await Book.LoadAsync(Path.Combine(samples,"original.html"));var after=await Book.LoadAsync(Path.Combine(samples,"revision.epub"));var pdf=await File.ReadAllBytesAsync(Path.Combine(samples,"source.pdf"));var options=new CompareOptions(false,false,true,TextScope.All);var comparison=ComparisonEngine.Compare(before,after,options);var change=comparison.Changes.First();var marker=comparison.Before.Pages.First();var region=new PdfReferenceRegion(Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(pdf)),2,.1,.2,.3,.4);var proof=new PdfVerification(change.Fingerprint,region.SourceHash,2,change.BeforeStart,change.BeforeLength,change.AfterStart,change.AfterLength,"original.html","book.xhtml","versioned-calibration",region,DateTimeOffset.Parse("2026-11-16T12:00:00Z"),TextScope.All);
    var project=new ReviewProject {Before=before,After=after,PdfBytes=pdf,PdfName="versioned-scan.pdf",PdfPage=2,Options=options,Reviewed=[change.Fingerprint],PdfRegions=[region],PdfVerifications=[proof],PageMapping=new() {Offset=3,Anchors=[new(marker.Key,2)]}};project.Profile.AllowedClasses.Add("editorial-note");project.Profile.AllowedCssProperties.Remove("letter-spacing");project.Profile.AllowInlineStyles=true;
    var state=project.Workspace;state.Mode=WorkMode.Compare;state.ThreeWay=true;state.ActiveSide=BookSide.Revision;state.ActivePath="book.xhtml";state.Editor=EditorView.Split;state.ViewFor(BookSide.Original,"original.html").Editor=EditorView.Code;
    var view=state.ViewFor(BookSide.Revision,"book.xhtml");view.Editor=EditorView.Split;view.ActiveSubview=EditorView.Code;view.Selection=new(new(BookSide.Revision,"book.xhtml"){SourceOffset=20},new(BookSide.Revision,"book.xhtml"){SourceOffset=8});view.CodeReading=new(new(BookSide.Revision,"book.xhtml"){SourceOffset=8},.25);view.DesignReading=new(new(BookSide.Revision,"book.xhtml","page1",0),.5);state.ViewFor(BookSide.Revision,"nav.xhtml").Editor=EditorView.Code;state.OpenDocuments[BookSide.Revision]=["nav.xhtml","book.xhtml","nav.xhtml","missing.xhtml"];state.PdfView=new() {Page=2,Zoom=1.3,FitWidth=false,ViewportX=.2,ViewportY=.4};
    var path=Path.Combine(Path.GetTempPath(),Guid.NewGuid()+".bookproof");try
    {
        await project.SaveAsync(path);using(var zip=ZipFile.OpenRead(path))using(var json=System.Text.Json.JsonDocument.Parse(zip.GetEntry("project.json")!.Open()))Check(json.RootElement.GetProperty("Version").GetInt32()==ReviewProject.CurrentVersion&&json.RootElement.GetProperty("Workspace").GetProperty("Version").GetInt32()==WorkspaceState.CurrentVersion);
        var loaded=await ReviewProject.LoadAsync(path);Check(!loaded.RequiresCompatibilityCopy&&loaded.LoadWarnings.Count==0&&loaded.Reviewed.SetEquals(project.Reviewed)&&loaded.PdfVerifications.Single()==proof&&loaded.PdfRegions.Single()==region&&loaded.PageMapping.Offset==3&&loaded.PageMapping.Anchors.SequenceEqual(project.PageMapping.Anchors)&&loaded.Profile.AllowedClasses.SetEquals(project.Profile.AllowedClasses)&&loaded.Profile.AllowedCssProperties.SetEquals(project.Profile.AllowedCssProperties)&&loaded.Profile.AllowInlineStyles&&loaded.Options==options);
        var restored=loaded.Workspace.ViewFor(BookSide.Revision,"book.xhtml");Check(restored.Editor==EditorView.Split&&restored.ActiveSubview==EditorView.Code&&restored.Selection!.Anchor.SourceOffset==20&&restored.Selection.Active.SourceOffset==8&&restored.CodeReading?.Fraction==.25&&restored.DesignReading?.Fraction==.5&&loaded.Workspace.Documents.ContainsKey("Revision:nav.xhtml")&&loaded.Workspace.OpenDocuments[BookSide.Revision].SequenceEqual(new[]{"nav.xhtml","book.xhtml"})&&loaded.Workspace.PdfView.ViewportY==.4&&loaded.Workspace.PdfView.Zoom==1.3);
        Check(loaded.PdfBytes!.SequenceEqual(pdf)&&before.Resources.All(r=>loaded.Before!.Resources[r.Key].SequenceEqual(r.Value))&&after.Resources.All(r=>loaded.After!.Resources[r.Key].SequenceEqual(r.Value))&&ComparisonEngine.Compare(loaded.Before!,loaded.After!,loaded.Options).Changes.Select(item=>item.Fingerprint).SequenceEqual(comparison.Changes.Select(item=>item.Fingerprint)));
    }
    finally{File.Delete(path);}
});
await Test("Versioned review state rejects invalid profile collections calibration entries and comparison scope before changing files", async () =>
{
    foreach(var field in new[]{"AllowedElements","AllowedAttributes","AllowedClasses","AllowedCssProperties","AllowedMetadata","AllowedMetadataProperties","null-anchor","unknown-scope"})
    {
        var path=Path.Combine(Path.GetTempPath(),Guid.NewGuid()+".bookproof");try
        {
            await new ReviewProject().SaveAsync(path);using(var zip=ZipFile.Open(path,ZipArchiveMode.Update)){var entry=zip.GetEntry("project.json")!;System.Text.Json.Nodes.JsonNode json;using(var stream=entry.Open())json=System.Text.Json.Nodes.JsonNode.Parse(stream)!;if(field=="null-anchor")json["Mapping"]!["Anchors"]=new System.Text.Json.Nodes.JsonArray((System.Text.Json.Nodes.JsonNode?)null);else if(field=="unknown-scope")json["Options"]!["Scope"]=999;else json["Profile"]![field]=null;entry.Delete();using var output=zip.CreateEntry("project.json").Open();output.Write(Encoding.UTF8.GetBytes(json.ToJsonString()));}
            var bytes=await File.ReadAllBytesAsync(path);var rejected=false;try{await ReviewProject.LoadAsync(path);}catch(InvalidDataException ex){rejected=ex.Message.Contains(field=="null-anchor"?"calibration anchor":field=="unknown-scope"?"comparison scope":field)&&ex.Message.Contains("not been opened or changed");}Check(rejected&&(await File.ReadAllBytesAsync(path)).SequenceEqual(bytes),field);
        }
        finally{File.Delete(path);}
    }
});

await Test("Workspace layout slots normalize and isolate sizes tabs source renderers and defaults without touching document state", async () =>
{
    var state=new WorkspaceState {Mode=WorkMode.Compare,Flow=DocumentFlow.Continuous,Scope=BookViewScope.EntireEpub};var preset=WorkspaceLayouts.Default(WorkspaceLayoutKind.Compare);preset.NavigatorPinned=true;preset.Tools.NavigatorWidth=999;preset.Tools.InspectorWidth=double.NaN;preset.Tools.BottomHeight=-5;preset.Tools.ToolTab=99;preset.TwoWayWeights=[1,3];preset.Sources[BookSide.Revision]=new() {Editor=EditorView.Split,Stacked=true,SplitRatio=99};state.LayoutPresets[WorkspaceLayoutKind.Compare]=preset;
    var normal=WorkspaceLayouts.NormalizePresets(state.LayoutPresets);var copy=normal[WorkspaceLayoutKind.Compare];Check(copy.Tools.NavigatorWidth==520&&copy.Tools.InspectorWidth==250&&copy.Tools.BottomHeight==90&&copy.Tools.ToolTab==3&&copy.TwoWayWeights.SequenceEqual(new[]{.25,.75})&&copy.Sources[BookSide.Revision].SplitRatio==.85);copy.Tools.NavigatorWidth=200;copy.Sources[BookSide.Revision].Editor=EditorView.Code;Check(preset.Tools.NavigatorWidth==999&&preset.Sources[BookSide.Revision].Editor==EditorView.Split);
    Check(!WorkspaceLayouts.Default(WorkspaceLayoutKind.Edit).Tools.BottomVisible&&WorkspaceLayouts.Default(WorkspaceLayoutKind.Edit).Tools.NavigatorTab==1&&WorkspaceLayouts.Default(WorkspaceLayoutKind.PdfCompare).InspectorHidden&&WorkspaceLayouts.Current(state)==WorkspaceLayoutKind.Compare);state.ThreeWay=true;Check(WorkspaceLayouts.Current(state)==WorkspaceLayoutKind.PdfCompare);state.Mode=WorkMode.Edit;Check(WorkspaceLayouts.Current(state)==WorkspaceLayoutKind.Edit);
    var samples=Path.GetFullPath(Path.Combine(AppContext.BaseDirectory,"../../../../../samples"));var book=await Book.LoadAsync(Path.Combine(samples,"revision.epub"));var original=book.Resources.ToDictionary(r=>r.Key,r=>r.Value.ToArray());state.ToolLayout=new() {NavigatorWidth=310,InspectorWidth=280,BottomHeight=230,NavigatorTab=1,InspectorTab=2,ToolTab=2};state.ViewFor(BookSide.Revision,"book.xhtml").Zoom=1.7;var path=Path.Combine(Path.GetTempPath(),Guid.NewGuid()+".bookproof");
    // Serialize normalized values: nonfinite view inputs are never written into a project.
    state.LayoutPresets=WorkspaceLayouts.NormalizePresets(state.LayoutPresets);try{await new ReviewProject {After=book,Workspace=state}.SaveAsync(path);var loaded=await ReviewProject.LoadAsync(path);Check(!loaded.RequiresCompatibilityCopy&&loaded.Workspace.ToolLayout!.NavigatorWidth==310&&loaded.Workspace.ToolLayout.ToolTab==2&&loaded.Workspace.LayoutPresets[WorkspaceLayoutKind.Compare].Sources[BookSide.Revision].Stacked&&loaded.Workspace.ViewFor(BookSide.Revision,"book.xhtml").Zoom==1.7&&original.All(r=>loaded.After!.Resources[r.Key].SequenceEqual(r.Value)));}finally{File.Delete(path);}
});
await Test("Future saved layout versions recover safely and protect the unmodified original project", async () =>
{
    var samples=Path.GetFullPath(Path.Combine(AppContext.BaseDirectory,"../../../../../samples"));var project=new ReviewProject {After=await Book.LoadAsync(Path.Combine(samples,"revision.epub"))};project.Workspace.LayoutPresets[WorkspaceLayoutKind.Edit]=WorkspaceLayouts.Default(WorkspaceLayoutKind.Edit);var path=Path.Combine(Path.GetTempPath(),Guid.NewGuid()+".bookproof");
    try
    {
        await project.SaveAsync(path);using(var zip=ZipFile.Open(path,ZipArchiveMode.Update)){var entry=zip.GetEntry("project.json")!;System.Text.Json.Nodes.JsonNode json;using(var input=entry.Open())json=System.Text.Json.Nodes.JsonNode.Parse(input)!;json["Workspace"]!["LayoutPresets"]!["Edit"]!["Version"]=999;entry.Delete();using var output=zip.CreateEntry("project.json").Open();output.Write(Encoding.UTF8.GetBytes(json.ToJsonString()));}
        var original=await File.ReadAllBytesAsync(path);var loaded=await ReviewProject.LoadAsync(path);Check(loaded.RequiresCompatibilityCopy&&loaded.LoadWarnings.Any(message=>message.Contains("saved workspace layout"))&&!loaded.Workspace.LayoutPresets[WorkspaceLayoutKind.Edit].Tools.BottomVisible);var rejected=false;try{await loaded.SaveAsync(path);}catch(InvalidOperationException){rejected=true;}Check(rejected&&(await File.ReadAllBytesAsync(path)).SequenceEqual(original));
    }
    finally{File.Delete(path);}
});
await Test("Language tags normalize BCP 47 scripts regions extensions and grandfathered forms without changing culture", () =>
{
    var culture=System.Globalization.CultureInfo.CurrentCulture;var ui=System.Globalization.CultureInfo.CurrentUICulture;
    foreach(var (input,expected) in new[]{("SR-latn-rs","sr-Latn-RS"),("sr-CYRL","sr-Cyrl"),("zh-hant-tw","zh-Hant-TW"),("es-419","es-419"),("sl-rozaj-biske-1994","sl-rozaj-biske-1994"),("EN-us-U-CA-gregory-X-PROOF","en-US-u-ca-gregory-x-proof"),("x-Editor","x-editor"),("I-KLINGON","i-klingon"),("SGN-be-fr","sgn-BE-FR"),("de-CH-1901","de-CH-1901")})Check(LanguageTag.Normalize(input)==expected,input);
    foreach(var input in new[]{"","sr_RS","sr--Latn","en-"," sr-Latn","sr-Latn ","en-ＵＳ","e","x","en-u","en-u-ca-u-nu","sl-rozaj-ROZAJ","en-x","x-editorial","en-x-editorial","en-a-1","en-US-a-foo-a-bar",new string('a',256)}){var rejected=false;try{LanguageTag.Normalize(input);}catch(InvalidDataException){rejected=true;}Check(rejected,input);}
    Check(ReferenceEquals(culture,System.Globalization.CultureInfo.CurrentCulture)&&ReferenceEquals(ui,System.Globalization.CultureInfo.CurrentUICulture));return Task.CompletedTask;
});
await Test("Element language patches preserve IDs references comments bytes and exact Unicode selection while retaining inherited language", () =>
{
    var source="<h:html xmlns:h='http://www.w3.org/1999/xhtml' lang='en' xml:lang='en'>\r\n<h:head/><h:body><h:p id='p' class='body-text' lang = 'de' xml:lang=\"de\"><h:span id='s'>word 😀 &amp; text</h:span><h:a href='#s'>back</h:a></h:p><!-- <fake lang='pl'/> --></h:body></h:html>";var offset=source.IndexOf("😀",StringComparison.Ordinal);var target=SourceLanguage.Describe(source,offset+2,offset);Check(target.Name=="h:span"&&target.Id=="s"&&target.Language==null&&target.InheritedLanguage=="de"&&!target.Document&&target.Line==2);
    var preview=SourceLanguage.Preview(source,target,new(LanguageMode.Tag,"SR-latn"),new());var opening="<h:span id='s' lang=\"sr-Latn\" xml:lang=\"sr-Latn\">";Check(preview.After==source.Replace("<h:span id='s'>",opening)&&preview.Changes.Count==1&&preview.After.Substring(preview.MapOffset(offset),2)=="😀");
    var changed=SourceLanguage.Describe(preview.After,preview.MapOffset(offset),preview.MapOffset(offset));Check(changed.Language=="sr-Latn"&&changed.XmlLanguage=="sr-Latn"&&changed.InheritedLanguage=="de");var inherited=SourceLanguage.Preview(preview.After,changed,new(LanguageMode.Inherit),new());var inheritedTarget=SourceLanguage.Describe(inherited.After,inherited.MapOffset(preview.MapOffset(offset)),inherited.MapOffset(preview.MapOffset(offset)));Check(inheritedTarget.Language==null&&inheritedTarget.XmlLanguage==null&&inheritedTarget.InheritedLanguage=="de"&&inherited.After.Contains("id='s'")&&inherited.After.Contains("<!-- <fake lang='pl'/> -->"));
    using var json=System.Text.Json.JsonDocument.Parse(System.Text.Json.JsonSerializer.Serialize(target));Check(!json.RootElement.TryGetProperty("Source",out _));return Task.CompletedTask;
});
await Test("Document unknown and inherit language scopes preserve child overrides and active profile and stale-source guards", () =>
{
    var source="<html xmlns='http://www.w3.org/1999/xhtml' lang='en' xml:lang='en'><head/><body><p id='p' lang='de' xml:lang='de'>text</p><img id='image' src='image.png' alt='Image'/></body></html>";var root=SourceLanguage.Describe(source,0,0,true);var preview=SourceLanguage.Preview(source,root,new(LanguageMode.Tag,"sr-cYRL"),new());var xml=XDocument.Parse(preview.After);XNamespace ns="http://www.w3.org/1999/xhtml";Check(root.Document&&xml.Root!.Attribute("lang")!.Value=="sr-Cyrl"&&xml.Root.Attribute(XNamespace.Xml+"lang")!.Value=="sr-Cyrl"&&xml.Descendants(ns+"p").Single().Attribute("lang")!.Value=="de");
    var image=SourceLanguage.Describe(source,source.IndexOf("<img",StringComparison.Ordinal),source.IndexOf("<img",StringComparison.Ordinal));var unknown=SourceLanguage.Preview(source,image,new(LanguageMode.Unknown),new());Check(unknown.After.Contains("alt='Image' lang=\"\" xml:lang=\"\"/>")&&XDocument.Parse(unknown.After).Descendants(ns+"img").Single().Attribute("lang")!.Value=="");
    var paragraph=SourceLanguage.Describe(source,source.IndexOf("text",StringComparison.Ordinal),source.IndexOf("text",StringComparison.Ordinal));var profile=new ValidationProfile();profile.AllowedAttributes.Remove("xml:lang");var rejected=false;try{SourceLanguage.Preview(source,paragraph,new(LanguageMode.Tag,"sr-Latn"),profile);}catch(InvalidDataException){rejected=true;}Check(rejected);var inherited=SourceLanguage.Preview(source,paragraph,new(LanguageMode.Inherit),profile);Check(!XDocument.Parse(inherited.After).Descendants(ns+"p").Single().Attributes().Any(attribute=>attribute.Name.LocalName=="lang"));
    rejected=false;try{SourceLanguage.Preview(source+"<!-- newer -->",paragraph,new(LanguageMode.Tag,"en"),new());}catch(InvalidOperationException){rejected=true;}Check(rejected);
    var unchanged=SourceLanguage.Preview(source,root,new(LanguageMode.Tag,"en"),new());Check(unchanged.Changes.Count==0&&unchanged.After==source);var canceled=false;try{SourceLanguage.Describe(source,0,0,ct:new CancellationToken(true));}catch(OperationCanceledException){canceled=true;}Check(canceled);return Task.CompletedTask;
});
await Test("Source layout maps multiline XML folds and exact paired names through quotes namespaces comments and CRLF", () =>
{
    var text="<r xmlns:q='urn:q'>\r\n<q:p a='>'>\n<!-- <fake/> -->text<![CDATA[<fake>]]></q:p>\r<x/>\n</r>";var result=SourceLayout.Analyze(text);Check(result.Folds.Count==2&&result.Pairs.Count==2&&!result.Truncated);
    var start=text.IndexOf("<q:p",StringComparison.Ordinal)+1;var close=text.IndexOf("</q:p>",StringComparison.Ordinal)+2;Check(result.MatchAt(start)==new SourceSpan(close,3)&&result.MatchAt(close)==new SourceSpan(start,3));Check(result.PairAt(text.IndexOf("fake",StringComparison.Ordinal))==null);
    var fold=result.Folds.Single(fold=>fold.Label=="q:p");Check(text.Substring(fold.Offset,fold.Length)=="\n<!-- <fake/> -->text<![CDATA[<fake>]]>"&&result.Folds.All(fold=>fold.Offset>=0&&fold.Offset+fold.Length<=text.Length));
    var rejected=false;try{SourceLayout.Analyze("<r>\n<p></r>");}catch(System.Xml.XmlException){rejected=true;}Check(rejected);return Task.CompletedTask;
});
await Test("Source layout CSS delimiters exclude escaped text comments strings and URL payloads and avoid mismatched pairs", () =>
{
    var css="/* { ignored } */\n.x {\n content:'{} [()]';\n color:rgb(1,2,3);\n &[data='('] { x:y; }\n background:url(images/a{b}[c].png);\n escaped\\{name:1;\n}";var result=SourceLayout.Analyze(css,true);Check(result.Pairs.Count==5&&result.Folds.Count==1,"CSS pairs: "+result.Pairs.Count);
    var start=css.IndexOf(".x {",StringComparison.Ordinal)+3;Check(result.MatchAt(start)==new SourceSpan(css.LastIndexOf('}'),1));Check(result.PairAt(css.IndexOf("{b}",StringComparison.Ordinal))==null);Check(result.PairAt(css.IndexOf("{}",StringComparison.Ordinal))==null);
    Check(SourceLayout.Analyze(".x{[)}",true).Pairs.Count==0);Check(SourceLayout.Analyze(".x{ content:'unclosed {}",true).Pairs.Count==0);Check(SourceLayout.Analyze(".x{ /* unclosed {}",true).Pairs.Count==0);
    var url=css.IndexOf("url(",StringComparison.Ordinal)+3;Check(result.MatchAt(url)==new SourceSpan(css.IndexOf(");",url,StringComparison.Ordinal),1));return Task.CompletedTask;
});
await Test("Source layout bounds region storage cancels work and restores resource-local editing preferences", async () =>
{
    var large="<r>"+string.Concat(Enumerable.Repeat("<p>\ntext\n</p>",SourceLayout.MaximumRegions+5))+"</r>";var result=SourceLayout.Analyze(large);Check(result.Truncated&&result.Folds.Count==SourceLayout.MaximumRegions&&result.Pairs.Count==SourceLayout.MaximumRegions);
    var canceled=false;try{SourceLayout.Analyze(large,ct:new CancellationToken(true));}catch(OperationCanceledException){canceled=true;}Check(canceled);
    var samples=Path.GetFullPath(Path.Combine(AppContext.BaseDirectory,"../../../../../samples"));var book=await Book.LoadAsync(Path.Combine(samples,"revision.epub"));var state=new WorkspaceState();var view=state.ViewFor(BookSide.Revision,"book.xhtml");view.SourceWordWrap=true;view.SourceIndentationSize=999;view.SourceTabsToSpaces=false;view.SourceFolding=true;view.SourceIndentationGuides=true;view.SourceMatchBrackets=false;
    var restored=WorkspaceState.Restore(state,null,book,false).ViewFor(BookSide.Revision,"book.xhtml");Check(restored.SourceWordWrap&&restored.SourceIndentationSize==8&&!restored.SourceTabsToSpaces&&restored.SourceFolding&&restored.SourceIndentationGuides&&!restored.SourceMatchBrackets);Check(view.SourceIndentationSize==999);
    var legacy=System.Text.Json.JsonSerializer.Deserialize<WorkspaceState>("{\"Version\":1,\"Documents\":{\"Revision:book.xhtml\":{}}}")!;var defaults=WorkspaceState.Restore(legacy,null,book,false).ViewFor(BookSide.Revision,"book.xhtml");Check(!defaults.SourceWordWrap&&defaults.SourceIndentationSize==4&&defaults.SourceTabsToSpaces&&!defaults.SourceFolding&&!defaults.SourceIndentationGuides&&defaults.SourceMatchBrackets);
    var path=Path.Combine(Path.GetTempPath(),Guid.NewGuid()+".bookproof");try{await new ReviewProject {After=book,Workspace=state}.SaveAsync(path);var project=await ReviewProject.LoadAsync(path);var saved=project.Workspace.ViewFor(BookSide.Revision,"book.xhtml");Check(!project.RequiresCompatibilityCopy&&saved.SourceWordWrap&&saved.SourceIndentationSize==8&&!saved.SourceTabsToSpaces&&saved.SourceFolding&&saved.SourceIndentationGuides&&!saved.SourceMatchBrackets);}finally{File.Delete(path);}
});
await Test("Portable projects reopen moved HTML EPUB optional PDF and Edit-only sessions after all input files are removed", async () =>
{
    var directory=Path.Combine(Path.GetTempPath(),Guid.NewGuid().ToString());var inputs=Path.Combine(directory,"inputs");var packages=Path.Combine(directory,"packages");var moved=Path.Combine(directory,"moved");Directory.CreateDirectory(Path.Combine(inputs,"assets"));Directory.CreateDirectory(packages);Directory.CreateDirectory(moved);
    try
    {
        var samples=Path.GetFullPath(Path.Combine(AppContext.BaseDirectory,"../../../../../samples"));
        await File.WriteAllTextAsync(Path.Combine(inputs,"baseline.html"),"<html><head><title>Portable baseline</title><link rel='stylesheet' href='assets/book.css'/></head><body><p class='hidden'>Hidden original</p><p id='text'>Portable čćж original</p><img src='assets/pixel.png' alt='Pixel'/></body></html>");await File.WriteAllTextAsync(Path.Combine(inputs,"assets/book.css"),".hidden { display:none; }");await File.WriteAllBytesAsync(Path.Combine(inputs,"assets/pixel.png"),Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mP8/x8AAwMCAO+jRZkAAAAASUVORK5CYII="));File.Copy(Path.Combine(samples,"revision.epub"),Path.Combine(inputs,"baseline.epub"));File.Copy(Path.Combine(samples,"revision.epub"),Path.Combine(inputs,"revision.epub"));File.Copy(Path.Combine(samples,"source.pdf"),Path.Combine(inputs,"scan.pdf"));
        var html=await Book.LoadAsync(Path.Combine(inputs,"baseline.html"));var epub=await Book.LoadAsync(Path.Combine(inputs,"baseline.epub"));var revision=await Book.LoadAsync(Path.Combine(inputs,"revision.epub"));var pdf=await File.ReadAllBytesAsync(Path.Combine(inputs,"scan.pdf"));
        var cases=new[]{("html-compare",html,true,false),("html-pdf",html,true,true),("epub-compare",epub,true,false),("epub-pdf",epub,true,true),("edit-only",(Book?)null,true,false),("edit-pdf",(Book?)null,true,true),("original-only",html,false,false)};
        var expected=new Dictionary<string,ReviewProject>();
        foreach(var (name,before,hasRevision,hasPdf) in cases)
        {
            var project=new ReviewProject {Before=before,After=hasRevision?revision:null,PdfBytes=hasPdf?pdf:null,PdfName=hasPdf?"scan.pdf":null,Workspace=new() {Mode=before==null?WorkMode.Edit:WorkMode.Compare,ActiveSide=hasRevision?BookSide.Revision:BookSide.Original},Reviewed=["proof-state"]};expected.Add(name,project);await project.SaveAsync(Path.Combine(packages,name+".bookproof"));
        }
        Directory.Delete(inputs,true);
        foreach(var (name,project) in expected)
        {
            var path=Path.Combine(moved,name+".bookproof");File.Move(Path.Combine(packages,name+".bookproof"),path);var loaded=await ReviewProject.LoadAsync(path);Check(!loaded.RequiresCompatibilityCopy&&loaded.LoadWarnings.Count==0&&loaded.Reviewed.Contains("proof-state"),name);
            foreach(var pair in new[]{(project.Before,loaded.Before),(project.After,loaded.After)})
            {
                Check((pair.Item1==null)==(pair.Item2==null),name);if(pair.Item1==null)continue;Check(pair.Item2!.Name==pair.Item1.Name&&pair.Item2.IsEpub==pair.Item1.IsEpub&&pair.Item2.SourcePath==null&&pair.Item1.Resources.Count==pair.Item2.Resources.Count&&pair.Item1.Resources.All(r=>pair.Item2.Resources[r.Key].SequenceEqual(r.Value)),name+" resource bytes");
            }
            Check(project.PdfBytes==null?loaded.PdfBytes==null:loaded.PdfBytes!.SequenceEqual(pdf)&&loaded.PdfName=="scan.pdf",name+" PDF");
            if(project.Before==html)Check(!TextProjection.Build(loaded.Before!,new CompareOptions()).Text.Contains("Hidden original")&&loaded.Before!.Resources.ContainsKey("assets/pixel.png"));
            if(project.Before==null)Check(loaded.Workspace.Mode==WorkMode.Edit&&loaded.Workspace.ActiveSide==BookSide.Revision&&loaded.Before==null);
            using var zip=ZipFile.OpenRead(path);Check((zip.GetEntry("before.bin")!=null)==(project.Before!=null)&&(zip.GetEntry("after.bin")!=null)==(project.After!=null)&&(zip.GetEntry("source.pdf")!=null)==(project.PdfBytes!=null),name+" payloads");
        }
    }
    finally{Directory.Delete(directory,true);}
});
await Test("Project compatibility rejects unsupported ambiguous and malformed manifests without changing files", async () =>
{
    var project=new ReviewProject {After=await Html("<p>Book</p>")};var path=Path.Combine(Path.GetTempPath(),Guid.NewGuid()+".bookproof");
    try
    {
        foreach(var kind in new[]{"future","zero","missing","string","null-state","unknown-state","malformed","duplicate-field","duplicate-nested","duplicate-entry","unsafe-entry"})
        {
            await project.SaveAsync(path);
            using(var zip=ZipFile.Open(path,ZipArchiveMode.Update))
            {
                var entry=zip.GetEntry("project.json")!;System.Text.Json.Nodes.JsonObject node;using(var input=entry.Open())node=System.Text.Json.Nodes.JsonNode.Parse(input)!.AsObject();
                if(kind=="future")node["Version"]=999;else if(kind=="zero")node["Version"]=0;else if(kind=="missing")node.Remove("Version");else if(kind=="string")node["Version"]="2";else if(kind=="null-state")node["Profile"]=null;else if(kind=="unknown-state")node["Profile"]!["FutureRule"]=true;
                var json=node.ToJsonString();if(kind=="malformed")json="{";if(kind=="duplicate-field")json=json.Insert(1,"\"version\":2,");if(kind=="duplicate-nested")json=json.Replace("\"Profile\":{","\"Profile\":{\"AllowInlineStyles\":false,");entry.Delete();using(var output=zip.CreateEntry("project.json").Open())output.Write(Encoding.UTF8.GetBytes(json));
                if(kind is "duplicate-entry" or "unsafe-entry"){using var output=zip.CreateEntry(kind=="duplicate-entry"?"project.json":"../outside.txt").Open();output.WriteByte(42);}
            }
            var original=await File.ReadAllBytesAsync(path);var rejected=false;try{await ReviewProject.LoadAsync(path);}catch(InvalidDataException ex){rejected=true;Check(ex.Message.Length>30&&(!kind.Equals("future")||ex.Message.Contains("999")&&ex.Message.Contains("versions 1 and 2")),ex.Message);}
            Check(rejected&&(await File.ReadAllBytesAsync(path)).SequenceEqual(original),kind);
        }
    }
    finally{File.Delete(path);}
});
await Test("Project compatibility retains unknown top-level settings and attachments through repeated saves", async () =>
{
    var project=new ReviewProject {After=await Html("<p id='x'>Book</p>"),Reviewed=["reviewed"],PageMapping=new() {Offset=4}};var directory=Path.Combine(Path.GetTempPath(),Guid.NewGuid().ToString());Directory.CreateDirectory(directory);var path=Path.Combine(directory,"input.bookproof");var copy=Path.Combine(directory,"copy.bookproof");var attachment=new byte[]{0,1,255,17};
    try
    {
        await project.SaveAsync(path);using(var zip=ZipFile.Open(path,ZipArchiveMode.Update))
        {
            var entry=zip.GetEntry("project.json")!;System.Text.Json.Nodes.JsonObject node;using(var input=entry.Open())node=System.Text.Json.Nodes.JsonNode.Parse(input)!.AsObject();node["FutureOptionalData"]=System.Text.Json.Nodes.JsonNode.Parse("{\"nested\":[1,\"Unicode čćж\",null]}");entry.Delete();using(var output=zip.CreateEntry("project.json").Open())output.Write(Encoding.UTF8.GetBytes(node.ToJsonString()));using(var output=zip.CreateEntry("extensions/future.bin").Open())output.Write(attachment);
        }
        var loaded=await ReviewProject.LoadAsync(path);Check(!loaded.RequiresCompatibilityCopy&&loaded.LoadWarnings.Count==0);await loaded.SaveAsync(copy);loaded=await ReviewProject.LoadAsync(copy);await loaded.SaveAsync(copy);
        using var saved=ZipFile.OpenRead(copy);using var document=System.Text.Json.JsonDocument.Parse(saved.GetEntry("project.json")!.Open());Check(document.RootElement.GetProperty("Version").GetInt32()==ReviewProject.CurrentVersion&&document.RootElement.GetProperty("FutureOptionalData").GetProperty("nested")[1].GetString()=="Unicode čćж");using var stream=saved.GetEntry("extensions/future.bin")!.Open();using var memory=new MemoryStream();stream.CopyTo(memory);Check(memory.ToArray().SequenceEqual(attachment));Check(loaded.Reviewed.Contains("reviewed")&&loaded.PageMapping.Offset==4&&loaded.After!.Resources.All(r=>project.After.Resources[r.Key].SequenceEqual(r.Value)));
    }
    finally{Directory.Delete(directory,true);}
});
await Test("Project compatibility recovery protects its input and symlink aliases while allowing an explicit copy", async () =>
{
    var directory=Path.Combine(Path.GetTempPath(),Guid.NewGuid().ToString());Directory.CreateDirectory(directory);var path=Path.Combine(directory,"future-workspace.bookproof");var copy=Path.Combine(directory,"copy.bookproof");
    try
    {
        var project=new ReviewProject {After=await Html("<p>Book</p>"),Reviewed=["retained"]};await project.SaveAsync(path);using(var zip=ZipFile.Open(path,ZipArchiveMode.Update))
        {
            var entry=zip.GetEntry("project.json")!;System.Text.Json.Nodes.JsonObject node;using(var input=entry.Open())node=System.Text.Json.Nodes.JsonNode.Parse(input)!.AsObject();node["Workspace"]!["UnknownViewPreference"]=17;entry.Delete();using var output=zip.CreateEntry("project.json").Open();output.Write(Encoding.UTF8.GetBytes(node.ToJsonString()));
        }
        var original=await File.ReadAllBytesAsync(path);var loaded=await ReviewProject.LoadAsync(path);Check(loaded.RequiresCompatibilityCopy&&loaded.LoadWarnings.Last().Contains("different filename")&&loaded.Reviewed.Contains("retained"));
        var destinations=new List<string>{path,Path.Combine(directory,".",Path.GetFileName(path))};if(!OperatingSystem.IsWindows()){var alias=Path.Combine(directory,"alias.bookproof");File.CreateSymbolicLink(alias,path);destinations.Add(alias);}
        foreach(var destination in destinations){var rejected=false;try{await loaded.SaveAsync(destination);}catch(InvalidOperationException ex){rejected=ex.Message.Contains("compatibility copy");}Check(rejected&&(await File.ReadAllBytesAsync(path)).SequenceEqual(original)&&!Directory.GetFiles(directory,"*.tmp").Any());}
        await loaded.SaveAsync(copy);var restored=await ReviewProject.LoadAsync(copy);Check(!restored.RequiresCompatibilityCopy&&restored.Reviewed.Contains("retained")&&(await File.ReadAllBytesAsync(path)).SequenceEqual(original));
    }
    finally{Directory.Delete(directory,true);}
});
await Test("Source navigation resolves exact lines Unicode and paired XML tags without modifying source", () =>
{
    var text="<r>\r\n<p title='>'>😀<b>text</b></p>\r<x/>\n</r>";
    Check(SourceNavigation.AtLine(text,2,1).Offset==5);Check(SourceNavigation.AtLine(text,2,15).Column==14,"Caret must not split an emoji scalar");
    Check(SourceNavigation.AtLine(text,3).Offset==text.IndexOf("<x/>",StringComparison.Ordinal));
    foreach(var position in new[]{(0,1),(5,1),(1,99)}){var rejected=false;try{SourceNavigation.AtLine(text,position.Item1,position.Item2);}catch(InvalidDataException){rejected=true;}Check(rejected);}
    var open=text.IndexOf("<p",StringComparison.Ordinal);var close=text.IndexOf("</p>",StringComparison.Ordinal);var paired=SourceNavigation.MatchingTag(text,open+3);Check(paired.Range==new SourceSpan(close,4)&&paired.Name=="p");
    Check(SourceNavigation.MatchingTag(text,close).Range==new SourceSpan(open,text.IndexOf("😀",StringComparison.Ordinal)-open));
    var empty=SourceNavigation.MatchingTag(text,text.IndexOf("<x/>",StringComparison.Ordinal));Check(empty.Empty&&text.Substring(empty.Range.Offset,empty.Range.Length)=="<x/>");
    var nested="<q:r xmlns:q='urn:test'><!-- <bad/> --><![CDATA[<bad/>]]><q:r>x</q:r></q:r>";var target=SourceNavigation.MatchingTag(nested,nested.IndexOf(">x<",StringComparison.Ordinal)+1);Check(target.Name=="q:r"&&nested.Substring(target.Range.Offset,target.Range.Length)=="</q:r>");
    var invalid=false;try{SourceNavigation.MatchingTag("<r><b></r>",3);}catch(System.Xml.XmlException){invalid=true;}Check(invalid);
    var canceled=false;try{SourceNavigation.MatchingTag(text,0,new CancellationToken(true));}catch(OperationCanceledException){canceled=true;}Check(canceled);return Task.CompletedTask;
});
await Test("Source navigation parses XML HTML and CSS references rather than comment or string lookalikes", () =>
{
    var xml="<r>\r\n<a href = 'next.xhtml?x=1&amp;y=2#n' title='>'>go</a><!-- href='fake' --></r>";
    var link=SourceNavigation.ReferenceAt(xml,xml.IndexOf("next",StringComparison.Ordinal));Check(link.Value=="next.xhtml?x=1&y=2#n"&&xml.Substring(link.Range.Offset,link.Range.Length)=="next.xhtml?x=1&amp;y=2#n");
    var html="<HTML><body><A HREF=next.xhtml#p>next<script>const x=\"href='fake'\";</script>";
    Check(SourceNavigation.ReferenceAt(html,html.IndexOf("next.xhtml",StringComparison.Ordinal),html:true).Value=="next.xhtml#p");
    var css="/* url(fake) */ a{content:'url(fake)';background:url( '../images/a b.png' )} @import \"theme.css\";";
    Check(SourceNavigation.ReferenceAt(css,css.IndexOf("../images",StringComparison.Ordinal),css:true).Value=="../images/a b.png");Check(SourceNavigation.ReferenceAt(css,css.IndexOf("theme.css",StringComparison.Ordinal),css:true).Value=="theme.css");
    foreach(var tuple in new[]{("<r xml:base='other/'><a href='next'/></r>","next",false,false),("<a href='one' href='two'>x","one",false,true),(css,"fake",true,false),(html,"fake",false,true),("a{background:url(a\\20 b.png)}","a\\20",true,false)})
    {var rejected=false;try{SourceNavigation.ReferenceAt(tuple.Item1,tuple.Item1.IndexOf(tuple.Item2,StringComparison.Ordinal),tuple.Item3,tuple.Item4);}catch(InvalidDataException){rejected=true;}Check(rejected,tuple.Item1);}
    return Task.CompletedTask;
});
await Test("Source navigation resolves only loaded book resources and unambiguous current IDs", async () =>
{
    var book=await Html("<p id='a'>Text</p>");var path=book.AllDocuments.Single().Path;book.Resources["folder/other file.xhtml"]=Encoding.UTF8.GetBytes("<r id='a b'/>");
    Check(SourceNavigation.Resolve(book,path,"#a")==new LocalSourceTarget(path,"a"));Check(SourceNavigation.Resolve(book,path,"folder/other%20file.xhtml#a%20b")==new LocalSourceTarget("folder/other file.xhtml","a b"));
    foreach(var value in new[]{"https://example.com/","//example.com/x","data:text/plain,x","javascript:alert(1)","file:///tmp/a","../escape.xhtml","/root.xhtml","missing.xhtml"," #a","folder%2F..%2F..%2Fescape"})
    {var rejected=false;try{SourceNavigation.Resolve(book,path,value);}catch(InvalidDataException){rejected=true;}Check(rejected,value);}
    var text="<r>\r\n<p id='a b' title='>'>Text</p></r>";var range=SourceNavigation.FindId(text,"a b");Check(text.Substring(range.Offset,range.Length)=="<p id='a b' title='>'>");
    Check(SourceNavigation.FindId("<HTML><P ID=foo>hello","foo",html:true).Offset==6);
    foreach(var source in new[]{"<r/>","<r><p id='a'/><p id='a'/></r>"}){var rejected=false;try{SourceNavigation.FindId(source,"a");}catch(InvalidDataException){rejected=true;}Check(rejected);}
});
await Test("Workspace axes and source locations stay independent", () =>
{
    var state = WorkspaceState.ForPreview("pdf");
    var original = state.ViewFor(BookSide.Original, "a.xhtml");
    original.Position = new(BookSide.Original, "a.xhtml", "p12", 8);
    original.SelectionStart = 9;
    state.Editor = EditorView.Code;
    Check(state.Mode == WorkMode.Compare && state.ThreeWay);
    Check(state.Scope == BookViewScope.EntireEpub && state.Flow == DocumentFlow.Continuous);
    state.Mode = WorkMode.Edit;
    state.Scope = BookViewScope.CurrentHtml;
    Check(ReferenceEquals(original, state.ViewFor(BookSide.Original, "a.xhtml")));
    Check(state.ViewFor(BookSide.Revision, "a.xhtml").SelectionStart == 0);
    Check(original.Position.ElementId == "p12" && original.SelectionStart == 9);
    Check(WorkspaceState.ForPreview("split").Editor == EditorView.Split);
    return Task.CompletedTask;
});
await Test("Markup and chapter splits do not create lexical changes", async () =>
{
    var a = await Html("<p>Ovo je <i>isti</i> tekst.</p>");
    var b = await Html("<section class='chapter'><h1>Ovo je <em>isti</em> tekst.</h1></section>");
    Check(Compare(a,b).Changes.Count == 0);
});
await Test("Inline tag boundaries do not split words", async () => Check(Compare(await Html("<p>filo<i>zofija</i></p>"), await Html("<p>filozofija</p>")).Changes.Count == 0));
await Test("NFC and decomposed Unicode compare equal", async () => Check(Compare(await Html("<p>c\u0301</p>"), await Html("<p>ć</p>")).Changes.Count == 0));
await Test("NBSP, wrapping and ordinary spaces compare equal", async () => Check(Compare(await Html("<p>Ovo&nbsp;je\n tekst.</p>"), await Html("<p>Ovo je tekst.</p>")).Changes.Count == 0));
await Test("Negation, punctuation, case and numbers remain significant", async () =>
{
    foreach (var pair in new[] { ("nije tačno", "jeste tačno"), ("A, B", "A B"), ("Kant", "kant"), ("1790", "1791"), ("č", "ć") })
        Check(Compare(await Html("<p>"+pair.Item1+"</p>"), await Html("<p>"+pair.Item2+"</p>")).Changes.Count > 0, pair.ToString());
});
await Test("Soft hyphens are configurable", async () =>
{
    var a=await Html("<p>filo\u00adzofija</p>"); var b=await Html("<p>filozofija</p>");
    Check(Compare(a,b).Changes.Count==0);
    Check(ComparisonEngine.Compare(a,b,new CompareOptions(IgnoreSoftHyphens:false)).Changes.Count>0);
});
await Test("Page marker inside a word neither inserts space nor loses identity", async () =>
{
    var a=await Html("<p>filo<a id='page12' role='doc-pagebreak' aria-label='12'></a>zofija</p>");
    var b=await Html("<p>filozofija</p>"); var c=Compare(a,b);
    Check(c.Changes.Count==0); Check(c.Before.Pages.Count==1); Check(c.Before.Pages[0].Label=="12");
    Check(Inspector.CompareSemantics(a,b).Any(x=>x.Name=="Page marker removed" && x.Severity=="Error"));
});
await Test("Moving footnote bodies leaves main and note text unchanged", async () =>
{
    var a=await Html($"<p>Prvo{reference}.</p>{note}<p>Drugo.</p>");
    var b=await Html($"<p>Prvo{reference}.</p><p>Drugo.</p>{note}");
    Check(Compare(a,b).Changes.Count==0); Check(Compare(a,b,TextScope.Footnotes).Changes.Count==0); Check(Compare(a,b,TextScope.All).Changes.Count==0);
});
await Test("Footnote body correction is isolated from main text", async () =>
{
    var a=await Html($"<p>Prvo{reference}.</p>{note}"); var b=await Html($"<p>Prvo{reference}.</p>{note.Replace("Tekst", "Sadržaj")}");
    Check(Compare(a,b).Changes.Count==0); Check(Compare(a,b,TextScope.Footnotes).Changes.Count==1);
});
await Test("Broken references, missing backlinks and orphan notes are reported", async () =>
{
    var a=await Html("<p><a epub:type='noteref' href='#absent'>1</a></p>"+note);
    var rows=Inspector.Inspect(a,new ValidationProfile());
    Check(rows.Any(x=>x.Name=="Broken footnote reference"));Check(rows.Any(x=>x.Name=="Unreferenced footnote"));
    var b=await Html(reference+note.Replace("href='#r1'", "href='#elsewhere'"));
    Check(Inspector.Inspect(b,new ValidationProfile()).Any(x=>x.Name=="Missing footnote backlink"));
});
await Test("CSS-hidden content can be explicitly included", async () =>
{
    var a=await Html("<p>Vidljivo</p><p class='gone'>Sakriveno</p>","<style>.gone{display:none}</style>");
    Check(!TextProjection.Build(a,new CompareOptions()).Text.Contains("Sakriveno"));
    Check(TextProjection.Build(a,new CompareOptions(IncludeHidden:true)).Text.Contains("Sakriveno"));
});
await Test("Script content is excluded and flagged", async () =>
{
    var a=await Html("<p>Text</p><script>alert('junk')</script>");
    Check(!TextProjection.Build(a,new CompareOptions()).Text.Contains("alert"));
    Check(Inspector.Inspect(a,new ValidationProfile()).Any(x=>x.Severity=="Error" && x.Name=="Unapproved element"));
});
await Test("Replacing a diff preserves inline elements", async () =>
{
    var a=await Html("<p>Ovo je <i>dobar</i> tekst.</p>");var b=await Html("<p>Ovo je <i>loš</i> tekst.</p>");
    var c=Compare(a,b); var change=c.Changes.Single(); TextEditor.Replace(c.After,change.AfterStart,change.AfterLength,change.BeforeText);
    Check(Compare(a,b).Changes.Count==0);Check(b.Documents[0].Dom.QuerySelector("i")?.TextContent=="dobar");
    XDocument.Parse(b.Documents[0].Serialize());
});
await Test("Restoring deleted words retains spaces", async () =>
{
    var a=await Html("<p>We have two books.</p>");var b=await Html("<p>We have books.</p>");var c=Compare(a,b);var change=c.Changes.Single();
    TextEditor.Replace(c.After,change.AfterStart,change.AfterLength,change.BeforeText);Check(Compare(a,b).Changes.Count==0,b.Documents[0].Dom.Body!.TextContent);
});
await Test("PDF mapping supports offsets, repeated labels and piecewise anchors", () =>
{
    var pages=new List<PageMarker>{new("a#p1","1","a",0,0),new("b#p1","1","b",10,1),new("b#p2","2","b",20,2),new("b#p3","3","b",30,3)};
    var map=new PageMapping{Offset=4};Check(map.Resolve(pages[2],pages)==6);
    map.Calibrate(pages[1],10);Check(map.Resolve(pages[2],pages)==11);
    map.Calibrate(pages[3],15);Check(map.Resolve(pages[3],pages)==15);Check(map.Resolve(pages[0],pages)==5);
    return Task.CompletedTask;
});
await Test("Archive traversal is rejected", async () =>
{
    using var stream=new MemoryStream();using(var zip=new ZipArchive(stream,ZipArchiveMode.Create,true)){var entry=zip.CreateEntry("../evil");using var s=entry.Open();s.WriteByte(1);}
    try{await Book.LoadBytesAsync("bad.epub",stream.ToArray());throw new Exception("Accepted traversal");}catch(InvalidDataException){}
});
await Test("Review project round-trip keeps books, review state and mapping", async () =>
{
    var a=await Html("<p>Before</p>");var b=await Html("<p>After</p>");
    var p=new ReviewProject{Before=a,After=b,Reviewed=["test"],PageMapping=new PageMapping{Offset=4}};
    var temp=Path.Combine(Path.GetTempPath(),Guid.NewGuid()+".bookproof");
    try{await p.SaveAsync(temp);var loaded=await ReviewProject.LoadAsync(temp);Check(loaded.Reviewed.Contains("test"));Check(loaded.PageMapping.Offset==4);Check(Compare(loaded.Before!,loaded.After!).Changes.Count==1);}finally{File.Delete(temp);}
});
await Test("Randomized word edits preserve the unchanged-book invariant", async () =>
{
    var random=new Random(42);
    for(var n=0;n<80;n++)
    {
        var words=Enumerable.Range(0,random.Next(1,90)).Select(_=>"w"+random.Next(15)).ToList();
        var edited=words.ToList();edited.Insert(random.Next(edited.Count+1),"newword");
        var a=await Html("<p>"+string.Join(' ',words)+"</p>");var b=await Html("<p>"+string.Join(' ',edited)+"</p>");
        var c=Compare(a,b);Check(c.Changes.Count>0);foreach(var h in c.Changes.OrderByDescending(x=>x.AfterStart))TextEditor.Replace(c.After,h.AfterStart,h.AfterLength,h.BeforeText);
        Check(Compare(a,b).Changes.Count==0);
    }
});

await Test("Footnotes retain source page mapping", async () =>
{
    var a=await Html("<p><a id='p5' role='doc-pagebreak' aria-label='5'></a>Text"+reference+".</p>"+note);
    var p=TextProjection.Build(a,new CompareOptions(Scope:TextScope.Footnotes));Check(p.PageAt(1)?.Label=="5");
});
await Test("Moving a page marker is reported even with identical text", async () =>
{
    var marker="<a id='p1' role='doc-pagebreak' aria-label='1'></a>";
    var a=await Html("<p>one "+marker+"two three four five six seven eight nine ten eleven twelve</p>");
    var b=await Html("<p>one two three four five six seven "+marker+"eight nine ten eleven twelve</p>");
    Check(Compare(a,b).Changes.Count==0);Check(Inspector.CompareSemantics(a,b).Any(x=>x.Name=="Page context changed"));
});
await Test("Changed note associations are audited outside lexical comparison", async () =>
{
    var a=await Html("<p>Text"+reference+".</p>"+note);
    var b=await Html("<p>Text"+reference+".</p>"+note.Replace("Tekst", "Drugi tekst"));
    Check(Inspector.CompareSemantics(a,b).Any(x=>x.Name=="Footnote text / association changed"));
});
await Test("Declared legacy encodings are decoded without mojibake", async () =>
{
    Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
    var bytes=Encoding.GetEncoding(1250).GetBytes("<html><head><meta charset='windows-1250'></head><body><p>č ć š ž đ</p></body></html>");
    var b=await Book.LoadBytesAsync("old.html",bytes);Check(TextProjection.Build(b,new CompareOptions()).Text.Contains("č ć š ž đ"));
});
await Test("Edited EPUB remains XML and preserves unedited resources", async () =>
{
    var dir=Path.GetFullPath(Path.Combine(AppContext.BaseDirectory,"../../../../../samples"));
    var b=await Book.LoadAsync(Path.Combine(dir,"revision.epub"));var before=b.Resources.ToDictionary(x=>x.Key,x=>x.Value);
    var p=TextProjection.Build(b,new CompareOptions());var token=p.Tokens.First(x=>x.Value=="error");TextEditor.Replace(p,token.Start,token.Length,"correction");
    var bytes=await b.ExportBytesAsync();var loaded=await Book.LoadBytesAsync("edited.epub",bytes);
    XDocument.Parse(Book.Decode(loaded.Resources["book.xhtml"]));Check(Book.Decode(loaded.Resources["book.xhtml"]).Contains("correction"));
    Check(before.Where(x=>x.Key!="book.xhtml").All(x=>loaded.Resources[x.Key].SequenceEqual(x.Value)));
    Check(!Book.Decode(loaded.Resources["book.xhtml"]).Contains("data-bookproof-injected"));
});
await Test("HTML linked stylesheet survives a portable project", async () =>
{
    var dir=Path.Combine(Path.GetTempPath(),Guid.NewGuid().ToString("N"));Directory.CreateDirectory(dir);
    try
    {
        await File.WriteAllTextAsync(Path.Combine(dir,"test.html"),"<html><head><link rel='stylesheet' href='style.css'></head><body><p class='gone'>hidden</p><p>visible</p></body></html>");
        await File.WriteAllTextAsync(Path.Combine(dir,"style.css"),".gone{display:none}");
        var b=await Book.LoadAsync(Path.Combine(dir,"test.html"));var project=new ReviewProject{Before=b};var path=Path.Combine(dir,"test.bookproof");await project.SaveAsync(path);
        var restored=await ReviewProject.LoadAsync(path);Check(restored.Before!.Resources.ContainsKey("style.css"));Check(!TextProjection.Build(restored.Before,new CompareOptions()).Text.Contains("hidden"));
    }
    finally{Directory.Delete(dir,true);}
});
await Test("Footnotes outside the spine are inspected, compared and exportable", async () =>
{
    using var memory=new MemoryStream();
    using(var zip=new ZipArchive(memory,ZipArchiveMode.Create,true))
    {
        var data=new Dictionary<string,string>{
            ["mimetype"]="application/epub+zip",
            ["META-INF/container.xml"]="<container><rootfiles><rootfile full-path='book.opf'/></rootfiles></container>",
            ["book.opf"]="<package><metadata/><manifest><item id='main' href='main.xhtml' media-type='application/xhtml+xml'/><item id='notes' href='notes.xhtml' media-type='application/xhtml+xml'/></manifest><spine><itemref idref='main'/></spine></package>",
            ["main.xhtml"]="<html xmlns:epub='http://www.idpf.org/2007/ops'><body><p>Main<a id='r' href='notes.xhtml#n' epub:type='noteref'>1</a></p></body></html>",
            ["notes.xhtml"]="<html xmlns:epub='http://www.idpf.org/2007/ops'><body><aside id='n' epub:type='footnote'><a href='main.xhtml#r'>1</a><p>Note text</p></aside></body></html>"};
        foreach(var (path,dataText) in data){using var stream=zip.CreateEntry(path).Open();stream.Write(Encoding.UTF8.GetBytes(dataText));}
    }
    var b=await Book.LoadBytesAsync("notes.epub",memory.ToArray());Check(b.Documents.Count==1&&b.AuxiliaryDocuments.Count==1);
    Check(!Inspector.Inspect(b,new ValidationProfile()).Any(x=>x.Name=="Broken footnote reference"));
    var p=TextProjection.Build(b,new CompareOptions(Scope:TextScope.Footnotes));Check(p.Text.Contains("Note text"));
    var token=p.Tokens.First(x=>x.Value=="Note");TextEditor.Replace(p,token.Start,token.Length,"Edited");
    var reloaded=await Book.LoadBytesAsync("notes.epub",await b.ExportBytesAsync());Check(TextProjection.Build(reloaded,new CompareOptions(Scope:TextScope.Footnotes)).Text.Contains("Edited text"));
});
await Test("HTML source edits refresh projections and preserve all other EPUB resources", async () =>
{
    var dir=Path.GetFullPath(Path.Combine(AppContext.BaseDirectory,"../../../../../samples"));
    var book=await Book.LoadAsync(Path.Combine(dir,"revision.epub"));
    var original=book.Resources.ToDictionary(x=>x.Key,x=>x.Value.ToArray());
    var source=book.GetDocumentSource("book.xhtml").Replace("OCR error", "OCR correction");
    await book.ReplaceDocumentSourceAsync("book.xhtml",source);
    Check(TextProjection.Build(book,new CompareOptions()).Text.Contains("OCR correction"));
    var reload=await Book.LoadBytesAsync("edited.epub",await book.ExportBytesAsync());
    Check(reload.GetDocumentSource("book.xhtml")==source,"Applied source formatting was lost");
    Check(original.Where(x=>x.Key!="book.xhtml").All(x=>reload.Resources[x.Key].SequenceEqual(x.Value)),"Unrelated resources changed");
    var projection=TextProjection.Build(book,new CompareOptions());
    var token=projection.Tokens.First(x=>x.Value=="correction");TextEditor.Replace(projection,token.Start,token.Length,"fixed");
    Check(book.GetDocumentSource("book.xhtml").Contains("OCR fixed"),"Text corrections did not use the replacement DOM");
    XDocument.Parse(book.GetDocumentSource("book.xhtml"));
});
await Test("Malformed XHTML and non-content source edits are rejected atomically", async () =>
{
    var dir=Path.GetFullPath(Path.Combine(AppContext.BaseDirectory,"../../../../../samples"));
    var book=await Book.LoadAsync(Path.Combine(dir,"revision.epub"));
    var source=book.GetDocumentSource("book.xhtml");var dom=book.Documents[0].Dom;
    foreach(var invalid in new[]{"<html xmlns='http://www.w3.org/1999/xhtml'><body><p>Unclosed</body></html>","<html><body><p>Missing namespace</p></body></html>"})
    {
        var rejected=false;try{await book.ReplaceDocumentSourceAsync("book.xhtml",invalid);}catch(Exception e)when(e is System.Xml.XmlException or InvalidDataException){rejected=true;}
        Check(rejected);Check(ReferenceEquals(book.Documents[0].Dom,dom));Check(book.GetDocumentSource("book.xhtml")==source);
    }
    var resourceRejected=false;try{await book.ReplaceDocumentSourceAsync("book.opf",source);}catch(InvalidOperationException){resourceRejected=true;}
    Check(resourceRejected);
});
await Test("Source outline offsets target tags, including duplicate headings and CRLF", () =>
{
    var source="<!-- <h1>Fake</h1> -->\r\n<html><body><h1>Ćirilica</h1>\r\n<h1>Ćirilica</h1><p id='p2' title='a > b'>Text</p></body></html>";
    var outline=Book.GetSourceOutline(source);
    Check(outline.Count==3);
    Check(outline[0].Offset==source.IndexOf("<h1>Ćirilica",StringComparison.Ordinal));
    Check(outline[1].Offset==source.LastIndexOf("<h1>Ćirilica",StringComparison.Ordinal));
    Check(source[outline[2].Offset..].StartsWith("<p id='p2'"));Check(outline[2].Id=="p2");
    return Task.CompletedTask;
});
await Test("Auxiliary XHTML source edits survive project save and export", async () =>
{
    var dir=Path.GetFullPath(Path.Combine(AppContext.BaseDirectory,"../../../../../samples"));
    var book=await Book.LoadAsync(Path.Combine(dir,"revision.epub"));
    var source=book.GetDocumentSource("nav.xhtml").Replace("A small editorial test", "Navigation title");
    await book.ReplaceDocumentSourceAsync("nav.xhtml",source);
    var project=new ReviewProject{After=book};var temp=Path.Combine(Path.GetTempPath(),Guid.NewGuid()+".bookproof");
    try{await project.SaveAsync(temp);var loaded=await ReviewProject.LoadAsync(temp);Check(loaded.After!.GetDocumentSource("nav.xhtml")==source);Check(loaded.After.AuxiliaryDocuments.Count==1);}
    finally{File.Delete(temp);}
});
await Test("HTML source edits normalize legacy encoding declarations for UTF-8 export", async () =>
{
    var book=await Html("<p>Old</p>");
    await book.ReplaceDocumentSourceAsync("test.html","<html><head><meta charset='windows-1250'></head><body><p>č ć ш</p></body></html>");
    var reloaded=await Book.LoadBytesAsync("test.html",await book.ExportBytesAsync());
    Check(reloaded.Documents[0].Dom.Body!.TextContent=="č ć ш");
});
await Test("Design edits preserve inline tags, links and page marker identities", () =>
{
    using var design = new DesignDocument("<html xmlns='http://www.w3.org/1999/xhtml'><body><p id='p1'>Ovo je <em>loš</em> tekst <a id='r1' href='#n1'>1</a><span id='pg7' role='doc-pagebreak'></span>.</p></body></html>");
    design.ReplaceBlockText(design.Blocks[0], "Ovo je dobar tekst 1.");
    var xml = XDocument.Parse(design.Source);
    Check(design.Source.Contains("<em>dobar</em>"));
    Check(xml.Descendants().Any(e => (string?)e.Attribute("id") == "pg7"));
    Check(xml.Descendants().Any(e => (string?)e.Attribute("href") == "#n1"));
    Check(design.Blocks[0].TextContent == "Ovo je dobar tekst 1.");
    return Task.CompletedTask;
});
await Test("Shared drafts are atomic, retain invalid source and support Undo/Redo", async () =>
{
    var samples=Path.GetFullPath(Path.Combine(AppContext.BaseDirectory,"../../../../../samples"));
    var book=await Book.LoadAsync(Path.Combine(samples,"revision.epub"));
    var session=new EditingSession();session.SetBook(BookSide.Revision,book);
    Check(session.Workspace.Mode==WorkMode.Edit && session.Project.Before==null);
    var buffer=session.Open(BookSide.Revision,"book.xhtml");
    var nav=session.Open(BookSide.Revision,"nav.xhtml");
    var original=buffer.Baseline;
    session.UpdateDraft(buffer,original.Replace("OCR error","Edited text"));
    session.UpdateDraft(nav,"<html><broken>");
    Check(nav.Error!=null && nav.ValidPreview==nav.Baseline);
    var rejected=false;try{await session.ApplyDraftsAsync();}catch(InvalidDataException){rejected=true;}
    Check(rejected && ReferenceEquals(session.Project.After,book));
    Check(buffer.Draft.Contains("Edited text"));nav.Discard();
    await session.ApplyDraftsAsync();
    Check(session.Project.After!.GetDocumentSource("book.xhtml").Contains("Edited text"));
    await session.UndoAsync();Check(buffer.Draft==original);
    await session.RedoAsync();Check(buffer.Draft.Contains("Edited text"));
    Check(book.Resources.Where(x=>x.Key!="book.xhtml").All(x=>x.Value.SequenceEqual(session.Project.After!.Resources[x.Key])));
});
await Test("Rejected correction leaves revision and Undo history unchanged", async () =>
{
    var samples=Path.GetFullPath(Path.Combine(AppContext.BaseDirectory,"../../../../../samples"));
    var before=await Book.LoadAsync(Path.Combine(samples,"original.html"));
    var after=await Book.LoadAsync(Path.Combine(samples,"revision.epub"));
    var session=new EditingSession(new ReviewProject{Before=before,After=after});
    var comparison=ComparisonEngine.Compare(before,after,session.Project.Options);
    var rejected=false;
    try{await session.ReplaceChangeAsync(comparison,comparison.Changes[0],"\0");}
    catch(Exception e)when(e is System.Xml.XmlException or ArgumentException or InvalidDataException){rejected=true;}
    Check(rejected&&ReferenceEquals(after,session.Project.After)&&!session.CanUndo);
    Check(!after.AllDocuments.Any(d=>d.Dirty));
});
await Test("PDF mapping never clamps invalid or overflowing indices into a plausible page", () =>
{
    var first=new PageMarker("a#one","1","a",0,0);var second=new PageMarker("a#two","2","a",10,1);
    var pages=new[]{first,second};var map=new PageMapping{Offset=-4};
    Check(map.Resolve(first,pages)==null);
    map.Offset=int.MaxValue;Check(map.Resolve(second,pages)==null);
    map.Calibrate(first,int.MaxValue);Check(map.Resolve(second,pages)==null);
    return Task.CompletedTask;
});
await Test("Named styles export one clean reusable CSS rule and preserve imported resources", async () =>
{
    using var memory=new MemoryStream();
    using(var zip=new ZipArchive(memory,ZipArchiveMode.Create,true))
    {
        var entries=new Dictionary<string,string> {
            ["mimetype"]="application/epub+zip",
            ["META-INF/container.xml"]="<container><rootfiles><rootfile full-path='OPS/package.opf'/></rootfiles></container>",
            ["OPS/package.opf"]="<package xmlns='http://www.idpf.org/2007/opf'><metadata/><manifest><item id='main' href='Text/main.xhtml' media-type='application/xhtml+xml'/><item id='css' href='Styles/bookproof.css' media-type='text/css'/></manifest><spine><itemref idref='main'/></spine></package>",
            ["OPS/Text/main.xhtml"]="<html xmlns='http://www.w3.org/1999/xhtml'><head><title>Book</title><link rel='stylesheet' href='../Styles/bookproof.css'/></head><body><p id='p1' class='prose'>Sample <em>text</em>.</p></body></html>",
            ["OPS/Styles/bookproof.css"]=".prose { color: #223344; } /* imported */"
        };
        foreach(var (entryPath,value) in entries) { using var stream=zip.CreateEntry(entryPath).Open();stream.Write(Encoding.UTF8.GetBytes(value)); }
    }
    var book=await Book.LoadBytesAsync("styles.epub",memory.ToArray());
    var imported=book.Resources["OPS/Styles/bookproof.css"].ToArray();
    var session=new EditingSession(new ReviewProject { After=book });
    var style=BookStyles.Copy(BookStyles.Defaults[0]);style.Properties["color"]="#334455";style.Properties["background-color"]="#fff3cc";
    await session.ModifyStyleAsync(style);
    var cssBuffer=session.Open(BookSide.Revision,"OPS/Styles/bookproof-1.css");
    style.Properties["font-size"]="1.1em";await session.ModifyStyleAsync(style);
    Check(cssBuffer.Draft.Contains("font-size: 1.1em;"),"Open stylesheet source stayed stale after Modify style");
    var reloaded=await Book.LoadBytesAsync("export.epub",await session.Project.After!.ExportBytesAsync());
    Check(imported.SequenceEqual(reloaded.Resources["OPS/Styles/bookproof.css"]));
    var path="OPS/Styles/bookproof-1.css";Check(reloaded.Resources.ContainsKey(path));
    var css=Encoding.UTF8.GetString(reloaded.Resources[path]);
    var parsed=new AngleSharp.Css.Parser.CssParser().ParseStyleSheet(css);
    Check(parsed.Rules.Count()==1&&css.Contains("font-size: 1.1em;")&&css.Contains("background-color: #fff3cc;"));
    Check(BookStyles.Catalog(reloaded).Single(s=>s.Id=="body").Properties["color"]=="#334455");
    var xml=XDocument.Parse(reloaded.GetDocumentSource("OPS/Text/main.xhtml"));
    Check(xml.Descendants().Count(e=>e.Name.LocalName=="link"&&(string?)e.Attribute("href")=="../Styles/bookproof-1.css")==1);
    Check(!xml.Descendants().Any(e=>e.Attribute("style")!=null));
    var manifest=Book.ReadXml(reloaded.Resources[reloaded.PackagePath!]);
    Check(manifest.Descendants().Count(e=>(string?)e.Attribute("href")=="Styles/bookproof-1.css")==1);
    Check(BookStyles.Catalog(reloaded).Any(s=>s.Id=="class:prose"));
    await session.UndoAsync();Check(BookStyles.Catalog(session.Project.After!).Single(s=>s.Id=="body").Properties["font-size"]=="1em");Check(cssBuffer.Draft.Contains("font-size: 1em;"));
    await session.RedoAsync();Check(BookStyles.Catalog(session.Project.After!).Single(s=>s.Id=="body").Properties["font-size"]=="1.1em");
});
await Test("Style transactions preserve drafts, reject invalid values atomically and retain text on Undo", async () =>
{
    var samples=Path.GetFullPath(Path.Combine(AppContext.BaseDirectory,"../../../../../samples"));
    var session=new EditingSession(new ReviewProject { After=await Book.LoadAsync(Path.Combine(samples,"revision.epub")) });
    var buffer=session.Open(BookSide.Revision,"book.xhtml");
    session.UpdateDraft(buffer,buffer.Draft.Replace("OCR error","Edited before styling"));
    var style=BookStyles.Copy(BookStyles.Defaults[0]);
    var invalid=style with { Properties=new() { ["font-family"]="Georgia; color:red" } };
    var rejected=false;try{await session.ModifyStyleAsync(invalid);}catch(InvalidDataException){rejected=true;}
    Check(rejected&&buffer.Modified&&!session.CanUndo&&!session.Project.After!.Resources.Keys.Any(k=>k.Contains("bookproof")));
    await session.ModifyStyleAsync(style);Check(!buffer.Modified&&buffer.Draft.Contains("Edited before styling"));
    await session.UndoAsync();Check(buffer.Draft.Contains("Edited before styling"));
    Check(!session.Project.After!.Resources.Keys.Any(k=>k.Contains("bookproof")));
    await session.UndoAsync();Check(buffer.Draft.Contains("OCR error"));
    var nav=session.Open(BookSide.Revision,"nav.xhtml");session.UpdateDraft(nav,"<html><broken>");
    var previous=session.Project.After;rejected=false;
    try{await session.ModifyStyleAsync(style);}catch(Exception ex) when(ex is InvalidDataException or System.Xml.XmlException){rejected=true;}
    Check(rejected&&ReferenceEquals(previous,session.Project.After)&&nav.Draft=="<html><broken>");
});
await Test("Externally modified named stylesheets are preserved instead of regenerated", async () =>
{
    var samples=Path.GetFullPath(Path.Combine(AppContext.BaseDirectory,"../../../../../samples"));
    var session=new EditingSession(new ReviewProject { After=await Book.LoadAsync(Path.Combine(samples,"revision.epub")) });
    var style=BookStyles.Copy(BookStyles.Defaults[0]) with { Name="Body */ alternate" };
    await session.ModifyStyleAsync(style);
    Check(BookStyles.Catalog(session.Project.After!).Single(s=>s.Id=="body").Name==style.Name);
    var book=session.Project.After!;var path=book.Resources.Keys.Single(k=>k.Contains("bookproof"));
    var modified=Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(book.Resources[path])+".external { color: black; }");book.Resources[path]=modified;
    var rejected=false;try{await session.ModifyStyleAsync(style);}catch(InvalidDataException){rejected=true;}
    Check(rejected&&ReferenceEquals(book,session.Project.After)&&book.Resources[path].SequenceEqual(modified));
});
await Test("Paragraph styles preserve inline semantics and generate each named rule once", async () =>
{
    var samples=Path.GetFullPath(Path.Combine(AppContext.BaseDirectory,"../../../../../samples"));
    var book=await Book.LoadAsync(Path.Combine(samples,"revision.epub"));
    await book.ReplaceDocumentSourceAsync("book.xhtml","<html xmlns='http://www.w3.org/1999/xhtml'><head><title>Styles</title><style>.prose { color:#234567; }</style></head><body><p id='target' class='prose keep' xml:lang='en'>Lead <em>text</em> <a href='#target'>reference</a><span role='doc-pagebreak' id='page7' aria-label='7'></span>.</p><ul><li id='item'>List content</li></ul><table><tbody><tr><td id='cell'>Cell content</td></tr></tbody></table></body></html>");
    var session=new EditingSession(new ReviewProject { After=book });var buffer=session.Open(BookSide.Revision,"book.xhtml");
    var text=TextProjection.Build(book,new CompareOptions()).Text;
    foreach(var style in BookStyles.Defaults)
    {
        await session.ApplyStyleAsync(new(BookSide.Revision,buffer.Path,0,buffer.Revision),style.Id);
        var xml=XDocument.Parse(buffer.Draft);var target=xml.Descendants().Single(e=>(string?)e.Attribute("id")=="target");
        Check(target.Name.LocalName==style.Tag&&target.Descendants().Any(e=>e.Name.LocalName=="em"));
        Check(target.Descendants().Any(e=>(string?)e.Attribute("href")=="#target")&&target.Descendants().Any(e=>(string?)e.Attribute("id")=="page7"));
        var classes=((string?)target.Attribute("class"))!.Split(' ');Check(classes.Contains("prose")&&classes.Contains("keep")&&classes.Count(c=>c.StartsWith("bp-"))==1);
        Check(!xml.Descendants().Any(e=>e.Attribute("style")!=null));
        Check(TextProjection.Build(session.Project.After!,new CompareOptions()).Text==text,style.Id+" changed projection: "+System.Text.Json.JsonSerializer.Serialize(TextProjection.Build(session.Project.After!,new CompareOptions()).Text)+" vs "+System.Text.Json.JsonSerializer.Serialize(text));
    }
    var cssPath=session.Project.After!.Resources.Keys.Single(k=>k.Contains("bookproof"));
    var sheet=new AngleSharp.Css.Parser.CssParser().ParseStyleSheet(Encoding.UTF8.GetString(session.Project.After.Resources[cssPath]));
    Check(sheet.Rules.Count()==9);
    await session.ApplyStyleAsync(new(BookSide.Revision,buffer.Path,0,buffer.Revision),"class:keep");
    Check(XDocument.Parse(buffer.Draft).Descendants().Single(e=>(string?)e.Attribute("id")=="target").Name.LocalName=="p");
    await session.ApplyStyleAsync(new(BookSide.Revision,buffer.Path,1,buffer.Revision),"heading-2");
    await session.ApplyStyleAsync(new(BookSide.Revision,buffer.Path,2,buffer.Revision),"quote");
    var result=XDocument.Parse(buffer.Draft);
    Check(result.Descendants().Single(e=>(string?)e.Attribute("id")=="item").Elements().Single().Name.LocalName=="h2");
    Check(result.Descendants().Single(e=>(string?)e.Attribute("id")=="cell").Elements().Single().Name.LocalName=="blockquote");
    using var design=new DesignDocument(buffer.Draft,session.Project.After,buffer.Path);
    Check(design.Blocks.Count==3,"List/table containers were rendered twice");
    Check(design.Formatting(design.Blocks[1]).GetValueOrDefault("font-weight") is "bold" or "700");
    Check(!design.Source.Contains("data-bookproof-injected"));
});
await Test("Paragraph style selection rejects originals and stale drafts and maps exact source ranges", async () =>
{
    var source="<html xmlns='http://www.w3.org/1999/xhtml'>\r\n<head><title>Title</title></head><body>\r\n<p>First <em>sample</em></p>\r\n<p>Second</p></body></html>";
    using(var design=new DesignDocument(source))
    {
        Check(design.BlockAtSourceOffset(source.IndexOf("sample",StringComparison.Ordinal))==0);
        Check(design.BlockAtSourceOffset(source.IndexOf("Second",StringComparison.Ordinal))==1);
        Check(design.BlockAtSourceOffset(source.IndexOf("Title",StringComparison.Ordinal))==null);
        Check(design.BlockAtSourceOffset(source.Length-1)==null);
    }
    var samples=Path.GetFullPath(Path.Combine(AppContext.BaseDirectory,"../../../../../samples"));
    var session=new EditingSession(new ReviewProject { Before=await Book.LoadAsync(Path.Combine(samples,"original.html")),After=await Book.LoadAsync(Path.Combine(samples,"revision.epub")) });
    var previous=session.Project.After;var rejected=false;
    try{await session.ApplyStyleAsync(new(BookSide.Original,"original.html",0,0),"heading-1");}catch(InvalidOperationException){rejected=true;}
    Check(rejected&&ReferenceEquals(previous,session.Project.After)&&!session.CanUndo);
    var buffer=session.Open(BookSide.Revision,"book.xhtml");var selection=new ParagraphSelection(BookSide.Revision,buffer.Path,0,buffer.Revision);
    session.UpdateDraft(buffer,buffer.Draft.Replace("OCR error","Pending text"));rejected=false;
    try{await session.ApplyStyleAsync(selection,"heading-1");}catch(InvalidOperationException){rejected=true;}
    Check(rejected&&buffer.Draft.Contains("Pending text")&&!session.CanUndo);
});
await Test("Imported paragraph styles keep common CSS specificity and legacy catalogs migrate safely", async () =>
{
    var samples=Path.GetFullPath(Path.Combine(AppContext.BaseDirectory,"../../../../../samples"));
    var book=await Book.LoadAsync(Path.Combine(samples,"revision.epub"));
    await book.ReplaceDocumentSourceAsync("book.xhtml","<html xmlns='http://www.w3.org/1999/xhtml'><head><title>Style specificity</title><style>p.prose { font-size: 12px; color: #123456; }</style></head><body><p class='prose'>Imported paragraph</p></body></html>");
    var session=new EditingSession(new ReviewProject { After=book });
    var imported=BookStyles.Catalog(book).Single(s=>s.Id=="class:prose");
    Check(imported.Tag=="p"&&imported.Properties["font-size"]=="12px");
    imported.Properties["font-size"]="18pt";await session.ModifyStyleAsync(imported);
    using(var design=new DesignDocument(session.Project.After!.GetDocumentSource("book.xhtml"),session.Project.After,"book.xhtml"))
        Check(design.Formatting(design.Blocks[0])["font-size"]=="24px","The original p.class rule overrode the edited style");
    Check(session.Project.After!.GetDocumentSource("book.xhtml").Contains("font-size: 12px"),"Imported CSS was rewritten");
    await session.ModifyStyleAsync(BookStyles.Copy(BookStyles.Defaults[0]));
    book=session.Project.After!;var path=book.Resources.Keys.Single(k=>k.Contains("bookproof"));
    var legacy=Encoding.UTF8.GetString(book.Resources[path]).Replace("named styles v2","named styles v1").Replace("p.bp-body {",".bp-body {").Replace("p.prose {",".prose {");
    book.Resources[path]=Encoding.UTF8.GetBytes(legacy);
    Check(BookStyles.Catalog(book).Single(s=>s.Id=="class:prose").Properties["font-size"]=="18pt");
    await session.ModifyStyleAsync(BookStyles.Copy(BookStyles.Defaults[0]));
    var updated=Encoding.UTF8.GetString(session.Project.After!.Resources[path]);
    Check(updated.StartsWith("/* BookProof named styles v2")&&updated.Contains("p.prose {")&&updated.Contains("p.bp-body {"));
});
await Test("Versioned projects restore independent workspace axes and source state", async () =>
{
    var samples=Path.GetFullPath(Path.Combine(AppContext.BaseDirectory,"../../../../../samples"));
    var project=new ReviewProject { Before=await Book.LoadAsync(Path.Combine(samples,"original.html")),After=await Book.LoadAsync(Path.Combine(samples,"revision.epub")),PdfBytes=[1,2,3] };
    var state=new WorkspaceState { Mode=WorkMode.Compare,Editor=EditorView.Code,Flow=DocumentFlow.Continuous,Scope=BookViewScope.EntireEpub,
        ActiveSide=BookSide.Original,ActivePath="original.html",ThreeWay=true,PdfFocused=true,FollowPdf=false,SyncScrolling=false,ShowRuler=true,DarkPaper=true,RibbonCollapsed=true,RibbonTab=5,InspectorPinned=true,NavigatorPinned=true };
    var original=state.ViewFor(BookSide.Original,"original.html");original.Editor=EditorView.Code;original.SelectionStart=10;original.SelectionEnd=15;original.SourceFontSize=21;original.Zoom=1.4;
    original.Position=new(BookSide.Original,"original.html","page1",2){SourceOffset=12};
    var revision=state.ViewFor(BookSide.Revision,"book.xhtml");revision.Editor=EditorView.Split;revision.SelectionStart=20;revision.SelectionEnd=24;revision.SplitRatio=.62;
    state.ActiveResources[BookSide.Revision]="nav.xhtml";
    var session=new EditingSession(project,state);Check(ReferenceEquals(project.Workspace,state)&&ReferenceEquals(session.Workspace,state));
    var path=Path.Combine(Path.GetTempPath(),Guid.NewGuid()+".bookproof");
    try
    {
        await project.SaveAsync(path);var loaded=await ReviewProject.LoadAsync(path);var restored=loaded.Workspace;
        Check(restored.Mode==WorkMode.Compare&&restored.Editor==EditorView.Code&&restored.Flow==DocumentFlow.Continuous&&restored.Scope==BookViewScope.EntireEpub);
        Check(restored.ActiveSide==BookSide.Original&&restored.ActivePath=="original.html"&&restored.ThreeWay&&restored.PdfFocused);
        Check(!restored.FollowPdf&&!restored.SyncScrolling&&restored.ShowRuler&&restored.DarkPaper&&restored.RibbonCollapsed&&restored.RibbonTab==5&&restored.InspectorPinned&&restored.NavigatorPinned);
        var view=restored.ViewFor(BookSide.Original,"original.html");Check(view.SelectionStart==10&&view.SelectionEnd==15&&view.SourceFontSize==21&&view.Zoom==1.4&&view.Position?.SourceOffset==12);
        Check(restored.ViewFor(BookSide.Revision,"book.xhtml").Editor==EditorView.Split&&restored.ViewFor(BookSide.Revision,"book.xhtml").SelectionStart==20&&restored.ViewFor(BookSide.Revision,"book.xhtml").SplitRatio==.62);
        Check(project.After.Resources.All(p=>loaded.After!.Resources[p.Key].SequenceEqual(p.Value)),"View persistence changed EPUB resources");
        using var zip=ZipFile.OpenRead(path);using var manifest=System.Text.Json.JsonDocument.Parse(zip.GetEntry("project.json")!.Open());
        Check(manifest.RootElement.GetProperty("Version").GetInt32()==2&&manifest.RootElement.GetProperty("Workspace").GetProperty("Version").GetInt32()==1);
    }
    finally { File.Delete(path); }
});
await Test("Legacy and malformed workspace settings retain books and use safe views", async () =>
{
    var samples=Path.GetFullPath(Path.Combine(AppContext.BaseDirectory,"../../../../../samples"));
    var project=new ReviewProject { After=await Book.LoadAsync(Path.Combine(samples,"revision.epub")),Reviewed=["retained"] };
    foreach(var kind in new[]{"legacy","future","malformed"})
    {
        var path=Path.Combine(Path.GetTempPath(),Guid.NewGuid()+".bookproof");
        try
        {
            await project.SaveAsync(path);
            using(var zip=ZipFile.Open(path,ZipArchiveMode.Update))
            {
                var entry=zip.GetEntry("project.json")!;System.Text.Json.Nodes.JsonNode node;
                using(var stream=entry.Open())node=System.Text.Json.Nodes.JsonNode.Parse(stream)!;
                if(kind=="legacy"){node["Version"]=1;node.AsObject().Remove("Workspace");}
                else if(kind=="future")node["Workspace"]!["Version"]=999;
                else node["Workspace"]!["Mode"]="unsupported-mode";
                entry.Delete();using var output=zip.CreateEntry("project.json").Open();output.Write(Encoding.UTF8.GetBytes(node.ToJsonString()));
            }
            var loaded=await ReviewProject.LoadAsync(path);
            Check(loaded.After!.GetDocumentSource("book.xhtml")==project.After.GetDocumentSource("book.xhtml")&&loaded.Reviewed.Contains("retained"));
            Check(loaded.Workspace.Mode==WorkMode.Edit&&loaded.Workspace.ActiveSide==BookSide.Revision&&loaded.Workspace.ActivePath=="book.xhtml");
            Check(loaded.LoadWarnings.Count==(kind=="legacy"?0:2)&&loaded.RequiresCompatibilityCopy==(kind!="legacy"));
        }
        finally { File.Delete(path); }
    }
});
await Test("Workspace restoration rejects stale resources and bounds invalid view values without mutating live state", async () =>
{
    var samples=Path.GetFullPath(Path.Combine(AppContext.BaseDirectory,"../../../../../samples"));var after=await Book.LoadAsync(Path.Combine(samples,"revision.epub"));
    var raw=new WorkspaceState { Mode=(WorkMode)99,Editor=(EditorView)99,Flow=(DocumentFlow)99,Scope=(BookViewScope)99,ActiveSide=BookSide.Original,ActivePath="missing.xhtml",PdfFocused=true,ThreeWay=true,RibbonTab=99 };
    var view=raw.ViewFor(BookSide.Revision,"book.xhtml");view.Editor=(EditorView)99;view.SelectionStart=-5;view.SelectionEnd=int.MaxValue;view.SourceFontSize=double.NaN;view.Zoom=double.PositiveInfinity;view.SplitRatio=double.NaN;
    view.Position=new(BookSide.Original,"missing.xhtml","absent",int.MaxValue){SourceOffset=int.MaxValue};
    raw.ViewFor(BookSide.Revision,"missing.xhtml");
    var restored=WorkspaceState.Restore(raw,null,after,false);var clean=restored.ViewFor(BookSide.Revision,"book.xhtml");
    Check(restored.Mode==WorkMode.Edit&&restored.ActiveSide==BookSide.Revision&&restored.ActivePath=="book.xhtml"&&!restored.PdfFocused);
    Check(clean.SelectionStart==0&&clean.SelectionEnd==after.GetDocumentSource("book.xhtml").Length&&clean.SourceFontSize==13&&clean.Zoom==1&&clean.SplitRatio==.5);
    Check(clean.Position is {Side:BookSide.Revision,Path:"book.xhtml",ElementId:null}&&restored.Documents.Count==1);
    Check(view.SelectionEnd==int.MaxValue&&double.IsNaN(view.SourceFontSize),"Restoration mutated live state");
    return;
});
await Test("Workspace retains a different current resource for each source", async () =>
{
    var samples=Path.GetFullPath(Path.Combine(AppContext.BaseDirectory,"../../../../../samples"));
    var before=await Book.LoadAsync(Path.Combine(samples,"original.html"));var after=await Book.LoadAsync(Path.Combine(samples,"revision.epub"));
    var state=new WorkspaceState { ActiveSide=BookSide.Original,ActivePath="original.html",Scope=BookViewScope.CurrentHtml };
    state.ActiveResources[BookSide.Revision]="nav.xhtml";
    var restored=WorkspaceState.Restore(state,before,after,false);
    Check(restored.ResourceFor(BookSide.Revision,after)=="nav.xhtml"&&restored.ActiveSide==BookSide.Original&&restored.ActivePath=="original.html");
    restored.ActiveSide=BookSide.Revision;restored.ActivePath="missing.xhtml";
    Check(restored.ResourceFor(BookSide.Revision,after)=="nav.xhtml"&&restored.ActivePath=="nav.xhtml");
});
await Test("Source encoding metadata agrees with decoding declarations and byte-order marks", () =>
{
    Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
    var legacy=Encoding.GetEncoding(1250).GetBytes("<html><head><meta charset='windows-1250'/></head><body>Encoding fixture</body></html>");
    Check(Book.SourceEncodingName(legacy)=="windows-1250"&&Book.Decode(legacy).Contains("Encoding fixture"));
    var utf16=Encoding.Unicode.GetPreamble().Concat(Encoding.Unicode.GetBytes("<html><body>UTF16 fixture</body></html>")).ToArray();
    Check(Book.SourceEncodingName(utf16)=="utf-16"&&Book.Decode(utf16).Contains("UTF16 fixture"));
    var utf8=Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes("<html><body>UTF8 fixture</body></html>")).ToArray();
    Check(Book.SourceEncodingName(utf8)=="utf-8"&&Book.Decode(utf8).Contains("UTF8 fixture"));
    return Task.CompletedTask;
});
await Test("Untouched standalone encodings survive export and portable projects byte-for-byte", async () =>
{
    Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
    foreach(var encoding in new[]{Encoding.GetEncoding(1250),Encoding.Unicode})
    {
        var text="<html><head><meta charset='"+encoding.WebName+"'/></head><body><p>č ć š ж</p></body></html>";
        if(encoding.CodePage==1250)text=text.Replace("ж","ž");
        var bytes=encoding.GetPreamble().Concat(encoding.GetBytes(text)).ToArray();var book=await Book.LoadBytesAsync("legacy.html",bytes);
        Check((await book.ExportBytesAsync()).SequenceEqual(bytes));
        var path=Path.Combine(Path.GetTempPath(),Guid.NewGuid()+".bookproof");
        try
        {
            await new ReviewProject { Before=book }.SaveAsync(path);var loaded=await ReviewProject.LoadAsync(path);
            Check(loaded.Before!.GetDocumentSource("legacy.html")==book.GetDocumentSource("legacy.html"));
            Check((await loaded.Before.ExportBytesAsync()).SequenceEqual(bytes)&&loaded.Before.Resources["legacy.html"].SequenceEqual(bytes));
        }
        finally { File.Delete(path); }
    }
});
await Test("Edited standalone HTML exports UTF8 and old main assets cannot overwrite edits", async () =>
{
    Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
    var original="<html><head><meta charset='windows-1250'/></head><body><p>Old text.</p></body></html>";
    var bytes=Encoding.GetEncoding(1250).GetBytes(original);var book=await Book.LoadBytesAsync("legacy.html",bytes);
    var projection=TextProjection.Build(book,new CompareOptions());TextEditor.Replace(projection,0,3,"Edited");
    var edited=await book.ExportBytesAsync();var reloaded=await Book.LoadBytesAsync("legacy.html",edited);
    Check(reloaded.Documents[0].Dom.Body!.TextContent.Contains("Edited text.")&&Book.SourceEncodingName(edited)=="utf-8");
    var path=Path.Combine(Path.GetTempPath(),Guid.NewGuid()+".bookproof");
    try
    {
        await new ReviewProject { After=book }.SaveAsync(path);
        using(var zip=ZipFile.Open(path,ZipArchiveMode.Update))
        {
            var manifest=zip.GetEntry("project.json")!;System.Text.Json.Nodes.JsonNode json;
            using(var input=manifest.Open())json=System.Text.Json.Nodes.JsonNode.Parse(input)!;
            json["Version"]=1;json.AsObject().Remove("Workspace");manifest.Delete();
            using(var output=zip.CreateEntry("project.json").Open())output.Write(Encoding.UTF8.GetBytes(json.ToJsonString()));
            using var asset=zip.CreateEntry("after-assets/legacy.html").Open();asset.Write(bytes);
        }
        var restored=await ReviewProject.LoadAsync(path);Check(restored.After!.Documents[0].Dom.Body!.TextContent.Contains("Edited text."));
        Check((await restored.After.ExportBytesAsync()).SequenceEqual(edited));
    }
    finally { File.Delete(path); }
});
await Test("Version one projects recover re-encoded unchanged HTML from preserved assets", async () =>
{
    Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
    foreach(var encoding in new[]{Encoding.GetEncoding(1250),Encoding.Unicode})
    {
        var source="<html><head><meta charset='"+encoding.WebName+"'/></head><body><p>č ć ž</p></body></html>";
        var raw=encoding.GetPreamble().Concat(encoding.GetBytes(source)).ToArray();
        var project=new ReviewProject { Before=await Book.LoadBytesAsync("legacy.html",raw) };
        var path=Path.Combine(Path.GetTempPath(),Guid.NewGuid()+".bookproof");
        try
        {
            await project.SaveAsync(path);
            using(var zip=ZipFile.Open(path,ZipArchiveMode.Update))
            {
                var manifest=zip.GetEntry("project.json")!;System.Text.Json.Nodes.JsonNode json;
                using(var input=manifest.Open())json=System.Text.Json.Nodes.JsonNode.Parse(input)!;
                json["Version"]=1;json.AsObject().Remove("Workspace");manifest.Delete();
                using(var output=zip.CreateEntry("project.json").Open())output.Write(Encoding.UTF8.GetBytes(json.ToJsonString()));
                zip.GetEntry("before.bin")!.Delete();
                using(var payload=zip.CreateEntry("before.bin").Open())payload.Write(Encoding.UTF8.GetBytes(source));
                using var asset=zip.CreateEntry("before-assets/legacy.html").Open();asset.Write(raw);
            }
            var loaded=await ReviewProject.LoadAsync(path);Check((await loaded.Before!.ExportBytesAsync()).SequenceEqual(raw));
            Check(loaded.Before.GetDocumentSource("legacy.html")==source);
        }
        finally { File.Delete(path); }
    }
});
await Test("Save acknowledgements only clear the captured version and cannot hide drafts", async () =>
{
    var samples=Path.GetFullPath(Path.Combine(AppContext.BaseDirectory,"../../../../../samples"));
    var session=new EditingSession();session.SetBook(BookSide.Revision,await Book.LoadAsync(Path.Combine(samples,"revision.epub")));
    var version=session.ChangeVersion;session.Touch();Check(!session.MarkSaved(version)&&session.Dirty);
    var buffer=session.Open(BookSide.Revision,"book.xhtml");session.UpdateDraft(buffer,buffer.Draft.Replace("OCR error","Version draft"));
    Check(!session.MarkSaved(session.ChangeVersion)&&session.HasDrafts);
    await session.ApplyDraftsAsync();Check(session.MarkSaved(session.ChangeVersion)&&!session.Dirty&&!session.HasDrafts);
});
await Test("Applying captured drafts retains newer edits from buffer notifications", async () =>
{
    var samples=Path.GetFullPath(Path.Combine(AppContext.BaseDirectory,"../../../../../samples"));
    var session=new EditingSession();session.SetBook(BookSide.Revision,await Book.LoadAsync(Path.Combine(samples,"revision.epub")));
    var main=session.Open(BookSide.Revision,"book.xhtml");var nav=session.Open(BookSide.Revision,"nav.xhtml");
    session.UpdateDraft(main,main.Draft.Replace("OCR error","Captured main"));
    session.UpdateDraft(nav,nav.Draft.Replace("</title>"," captured</title>"));var newer=nav.Draft.Replace(" captured</title>"," newer</title>");
    var delivered=false;main.Changed+=(_,_)=>{if(!delivered&&main.Baseline.Contains("Captured main")){delivered=true;session.UpdateDraft(nav,newer);}};
    await session.ApplyDraftsAsync();
    Check(delivered&&nav.Draft==newer&&nav.Modified&&session.Dirty);
    Check(session.Project.After!.GetDocumentSource("nav.xhtml").Contains(" captured</title>")&&!session.Project.After.GetDocumentSource("nav.xhtml").Contains(" newer</title>"));
    Check(!session.MarkSaved(session.ChangeVersion));
});
await Test("Failed project serialization leaves the previous file and removes staging files", async () =>
{
    var path=Path.Combine(Path.GetTempPath(),Guid.NewGuid()+".bookproof");
    var project=new ReviewProject { Before=await Html("<p>Preserved project.</p>") };
    try
    {
        await project.SaveAsync(path);var previous=await File.ReadAllBytesAsync(path);
        project.After=new Book {Name="broken.html",OriginalBytes=[],IsEpub=false};var failed=false;
        try{await project.SaveAsync(path);}catch(ArgumentOutOfRangeException){failed=true;}
        Check(failed&&(await File.ReadAllBytesAsync(path)).SequenceEqual(previous));
        Check(Directory.GetFiles(Path.GetDirectoryName(path)!,Path.GetFileName(path)+".*.tmp").Length==0);
    }
    finally { File.Delete(path); }
});
await Test("Reviewed EPUB copy retains package resources, spine and required ZIP layout", async () =>
{
    var samples=Path.GetFullPath(Path.Combine(AppContext.BaseDirectory,"../../../../../samples"));
    var book=await Book.LoadAsync(Path.Combine(samples,"revision.epub"));
    var resources=book.Resources.ToDictionary(r=>r.Key,r=>r.Value.ToArray());
    await book.ReplaceDocumentSourceAsync("book.xhtml",book.GetDocumentSource("book.xhtml").Replace("OCR error","Č ć Ж — exported"));
    var path=Path.Combine(Path.GetTempPath(),Guid.NewGuid()+".epub");
    try
    {
        await EpubExport.WriteCopyAsync(book,path,[]);var bytes=await File.ReadAllBytesAsync(path);
        Check(BitConverter.ToUInt32(bytes,0)==0x04034b50&&BitConverter.ToUInt16(bytes,8)==0&&BitConverter.ToUInt16(bytes,28)==0,"mimetype must be the first stored entry with no extra fields");
        using(var zip=ZipFile.OpenRead(path))
        {
            Check(zip.Entries[0].FullName=="mimetype");using var reader=new StreamReader(zip.Entries[0].Open());
            Check(reader.ReadToEnd()=="application/epub+zip");
        }
        var loaded=await Book.LoadAsync(path);
        Check(loaded.PackagePath==book.PackagePath&&loaded.Documents.Select(d=>d.Path).SequenceEqual(book.Documents.Select(d=>d.Path)));
        Check(loaded.GetDocumentSource("book.xhtml").Contains("Č ć Ж — exported")&&Book.SourceEncodingName(loaded.Resources["book.xhtml"])=="utf-8");
        foreach(var (resource,original) in resources.Where(r=>r.Key!="book.xhtml"&&r.Key!="mimetype"))
            Check(loaded.Resources[resource].SequenceEqual(original),"Changed unrelated resource: "+resource);
        Check((await File.ReadAllBytesAsync(book.SourcePath!)).SequenceEqual(book.OriginalBytes));
    }
    finally {File.Delete(path);}
});
await Test("EPUB export rejects input aliases and failed writes retain the destination", async () =>
{
    var directory=Path.Combine(Path.GetTempPath(),"bookproof-export-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(directory);
    try
    {
        var samples=Path.GetFullPath(Path.Combine(AppContext.BaseDirectory,"../../../../../samples"));
        var input=Path.Combine(directory,"input.epub");File.Copy(Path.Combine(samples,"revision.epub"),input);
        var book=await Book.LoadAsync(input);var previous=await File.ReadAllBytesAsync(input);
        foreach(var path in new[]{input,Path.Combine(directory,".","input.epub"),Path.Combine(directory,"output.pdf")})
        {
            var rejected=false;try{await EpubExport.WriteCopyAsync(book,path,[]);}catch(Exception ex) when(ex is InvalidOperationException or InvalidDataException){rejected=true;}
            Check(rejected);
        }
        if(!OperatingSystem.IsWindows())
        {
            var alias=Path.Combine(directory,"alias.epub");File.CreateSymbolicLink(alias,input);
            var linkedDirectory=Path.Combine(directory,"linked");Directory.CreateSymbolicLink(linkedDirectory,directory);
            foreach(var path in new[]{alias,Path.Combine(linkedDirectory,"input.epub")})
            {var rejected=false;try{await EpubExport.WriteCopyAsync(book,path,[]);}catch(InvalidOperationException){rejected=true;}Check(rejected);}
            Directory.Delete(linkedDirectory);File.Delete(alias);
        }
        var destination=Path.Combine(directory,"reviewed.epub");await File.WriteAllTextAsync(destination,"Existing reviewed output");
        using(var cancelled=new CancellationTokenSource())
        {
            cancelled.Cancel();var rejected=false;try{await EpubExport.WriteCopyAsync(book,destination,[],cancelled.Token);}catch(OperationCanceledException){rejected=true;}
            Check(rejected&&await File.ReadAllTextAsync(destination)=="Existing reviewed output");
        }
        var blocked=Path.Combine(directory,"blocked.epub");Directory.CreateDirectory(blocked);
        var failed=false;try{await EpubExport.WriteCopyAsync(book,blocked,[]);}catch(IOException){failed=true;}
        Check(failed&&Directory.Exists(blocked)&&Directory.GetFiles(directory,"*.tmp").Length==0);
        Check((await File.ReadAllBytesAsync(input)).SequenceEqual(previous));
    }
    finally {Directory.Delete(directory,true);}
});
await Test("Revision input identity survives draft, style, correction and Undo transactions", async () =>
{
    var samples=Path.GetFullPath(Path.Combine(AppContext.BaseDirectory,"../../../../../samples"));var path=Path.Combine(samples,"revision.epub");
    var session=new EditingSession(new ReviewProject {Before=await Book.LoadAsync(Path.Combine(samples,"original.html"))});
    session.SetBook(BookSide.Revision,await Book.LoadAsync(path));
    var buffer=session.Open(BookSide.Revision,"book.xhtml");session.UpdateDraft(buffer,buffer.Draft.Replace("OCR error","Identity edit"));
    await session.ApplyDraftsAsync();Check(session.Project.After!.SourcePath==path);
    await session.ModifyStyleAsync(BookStyles.Copy(BookStyles.Defaults[0]));Check(session.Project.After.SourcePath==path);
    await session.UndoAsync();Check(session.Project.After.SourcePath==path);await session.RedoAsync();Check(session.Project.After.SourcePath==path);
    var comparison=ComparisonEngine.Compare(session.Project.Before!,session.Project.After,new CompareOptions());var change=comparison.Changes.First();
    await session.ReplaceChangeAsync(comparison,change,change.BeforeText);Check(session.Project.After.SourcePath==path);
});
await Test("Resource catalog uses manifest types and spine order without decoding binary assets", async () =>
{
    using var memory=new MemoryStream();
    using(var zip=new ZipArchive(memory,ZipArchiveMode.Create,true))
    {
        var entries=new Dictionary<string,byte[]> {
            ["mimetype"]=Encoding.ASCII.GetBytes("application/epub+zip"),
            ["META-INF/container.xml"]=Encoding.UTF8.GetBytes("<container><rootfiles><rootfile full-path='OPS/package.opf'/></rootfiles></container>"),
            ["OPS/package.opf"]=Encoding.UTF8.GetBytes("<package><metadata/><manifest><item id='a' href='a.xhtml' media-type='application/xhtml+xml'/><item id='b' href='b.xhtml' media-type='application/xhtml+xml'/><item id='nav' href='nav.xhtml' media-type='application/xhtml+xml'/><item id='style' href='strange-style' media-type='text/css'/><item id='image' href='strange-image' media-type='image/png'/><item id='font' href='strange-font' media-type='font/woff2'/></manifest><spine><itemref idref='b'/><itemref idref='a'/></spine></package>"),
            ["OPS/a.xhtml"]=Encoding.UTF8.GetBytes("<html xmlns='http://www.w3.org/1999/xhtml'><head><title>A</title></head><body><p>A</p></body></html>"),
            ["OPS/b.xhtml"]=Encoding.UTF8.GetBytes("<html xmlns='http://www.w3.org/1999/xhtml'><head><title>B</title></head><body><p>B</p></body></html>"),
            ["OPS/nav.xhtml"]=Encoding.UTF8.GetBytes("<html xmlns='http://www.w3.org/1999/xhtml'><head><title>Navigation</title></head><body><p>Contents</p></body></html>"),
            ["OPS/strange-style"]=Encoding.UTF8.GetBytes("p { color: #123456; }"),["OPS/strange-image"]=[0xff,0x89,0],
            ["OPS/strange-font"]=[0xff,0,1],["OPS/unknown.bin"]=[0xff,0xfe,0xff]
        };
        foreach(var (path,bytes) in entries){using var output=zip.CreateEntry(path).Open();output.Write(bytes);}
    }
    var book=await Book.LoadBytesAsync("catalog.epub",memory.ToArray());var catalog=book.GetResourceCatalog();
    Check(catalog.Count==book.Resources.Count&&catalog.Select(r=>r.Path).Distinct().Count()==catalog.Count);
    Check(catalog.Where(r=>r.SpineIndex!=null).Select(r=>r.Path).SequenceEqual(new[]{"OPS/b.xhtml","OPS/a.xhtml"}));
    Check(catalog.Single(r=>r.Path=="OPS/nav.xhtml") is {Group:ResourceGroup.Text,IsContent:true,SpineIndex:null});
    Check(catalog.Single(r=>r.Path=="OPS/strange-style") is {Group:ResourceGroup.Styles,IsText:true});
    Check(catalog.Single(r=>r.Path=="OPS/strange-image") is {Group:ResourceGroup.Images,IsText:false,ByteLength:3});
    Check(catalog.Single(r=>r.Path=="OPS/strange-font") is {Group:ResourceGroup.Fonts,IsText:false});
    Check(catalog.Single(r=>r.Path=="OPS/unknown.bin").Group==ResourceGroup.Other);
    Check(WorkspaceState.IsTextResource(book,"OPS/strange-style")&&!WorkspaceState.IsTextResource(book,"OPS/strange-image"));
    var session=new EditingSession(new ReviewProject {After=book});Check(session.Open(BookSide.Revision,"OPS/strange-style").ReadOnly);
    var before=book.Resources.ToDictionary(r=>r.Key,r=>r.Value.ToArray());book.GetResourceCatalog();
    Check(before.All(r=>r.Value.SequenceEqual(book.Resources[r.Key])));
});
await Test("Resource catalog reports committed edited sizes and preserves standalone assets", async () =>
{
    var book=await Html("<p>Short</p>");book.Resources["image.png"]=[0xff,0x80];book.Resources["font.woff2"]=[0x80,0xff];book.Resources["main.css"]=Encoding.UTF8.GetBytes("p { color: blue; }");
    var projection=TextProjection.Build(book,new CompareOptions());TextEditor.Replace(projection,0,5,"Longer committed text");
    var catalog=book.GetResourceCatalog();
    Check(catalog.Single(r=>r.IsContent).ByteLength==Encoding.UTF8.GetByteCount(book.Documents[0].Serialize()));
    Check(catalog.Single(r=>r.Path=="image.png").Group==ResourceGroup.Images&&catalog.Single(r=>r.Path=="font.woff2").Group==ResourceGroup.Fonts&&catalog.Single(r=>r.Path=="main.css").Group==ResourceGroup.Styles);
});
await Test("Design anchors resolve exact duplicate headings, inline IDs and containers without inventing hidden blocks", () =>
{
    var source="<html xmlns='http://www.w3.org/1999/xhtml'><head><title>Anchors</title></head><body><section id='chapter'><h1 id='duplicate'>Title</h1><p>Inline <span id='inline'>anchor</span>.</p><h2 id='duplicate'>Title</h2><div hidden='hidden'><p id='hidden'>Hidden</p></div></section></body></html>";
    using var model=new DesignDocument(source);
    Check(model.BlockAtAnchor("duplicate",source.IndexOf("<h2",StringComparison.Ordinal))==2);
    Check(model.BlockAtAnchor("inline",null)==1&&model.BlockAtAnchor("chapter",null)==0);
    Check(model.BlockAtAnchor("hidden",null)==null&&model.BlockAtAnchor("missing",null)==null);
    return Task.CompletedTask;
});
await Test("Validation source ranges identify duplicate IDs and anonymous elements in exact serialized Unicode source", async () =>
{
    var book=await Html("<p id='same'>😀 First</p>\r\n<p id='same' data-special='x>y'>Second</p><p hidden='hidden'>Hidden</p>","<link rel='stylesheet' href='rules.css'/>");
    book.Resources["rules.css"]=Encoding.UTF8.GetBytes("p{display:none;position:absolute}");await book.AttachStylesAsync();
    var source=book.Documents[0].Serialize();var rows=Inspector.Inspect(book,new ValidationProfile());
    var duplicate=rows.Single(row=>row.Name=="Duplicate ID").Source!;var expected=source.IndexOf("<p id='same' data-special",StringComparison.Ordinal);
    Check(duplicate.Offset==expected&&duplicate.Text==source&&duplicate.Side==BookSide.Revision&&duplicate.Line==2&&source.Substring(expected,duplicate.Length)=="<p id='same' data-special='x>y'>");
    Check(rows.Single(row=>row.Name=="Hidden content").Source!.Offset==source.IndexOf("<p hidden",StringComparison.Ordinal));
    var css=rows.Single(row=>row.Name=="CSS hides content").Source!;Check(css.Path=="rules.css"&&css.Offset==null&&css.Text=="p{display:none;position:absolute}");
    Check(Inspector.Inspect(book,new ValidationProfile(),BookSide.Original).Single(row=>row.Name=="Duplicate ID").Source!.Side==BookSide.Original);
    var doc=book.Documents[0];doc.Dom.QuerySelector("p")!.SetAttribute("data-dirty","yes");doc.Dirty=true;
    duplicate=Inspector.Inspect(book,new ValidationProfile()).Single(row=>row.Name=="Duplicate ID").Source!;source=doc.Serialize();
    Check(duplicate.Text==source&&duplicate.Offset==source.IndexOf("<p id=\"same\" data-special",StringComparison.Ordinal)&&!source.Contains("data-bookproof-injected"));
});
await Test("Semantic problem navigation distinguishes original removals revision additions and ambiguous markers", async () =>
{
    var before=await Html("<span id='old' role='doc-pagebreak' aria-label='1'></span><p>Text</p>");
    var after=await Html("<span id='new' role='doc-pagebreak' aria-label='2'></span><p>Text</p>");
    var rows=Inspector.CompareSemantics(before,after);var removed=rows.Single(row=>row.Name=="Page marker removed").Source!;var added=rows.Single(row=>row.Name=="Page marker added").Source!;
    Check(removed.Side==BookSide.Original&&removed.Text.Substring(removed.Offset!.Value,removed.Length).Contains("id='old'"));
    Check(added.Side==BookSide.Revision&&added.Text.Substring(added.Offset!.Value,added.Length).Contains("id='new'"));
    var duplicate=await Html("<span id='same' role='doc-pagebreak' aria-label='1'></span><span id='same' role='doc-pagebreak' aria-label='2'></span>");
    Check(Inspector.CompareSemantics(await Html("<p>No pages</p>"),duplicate).Where(row=>row.Name=="Page marker added").All(row=>row.Source is {Offset:null}));
});
await Test("Source overview preferences persist by source and resource and default off in older workspace JSON", async () =>
{
    var before=await Html("<p>Original</p>");var after=await Book.LoadAsync(Path.GetFullPath(Path.Combine(AppContext.BaseDirectory,"../../../../../samples/revision.epub")));var project=new ReviewProject {Before=before,After=after};
    project.Workspace.ViewFor(BookSide.Original,before.Documents[0].Path).ShowSourceOverview=true;project.Workspace.ViewFor(BookSide.Revision,"book.xhtml").ShowSourceOverview=true;
    var path=Path.Combine(Path.GetTempPath(),"bookproof-overview-"+Guid.NewGuid().ToString("N")+".bookproof");var bytes=after.Resources.ToDictionary(item=>item.Key,item=>item.Value.ToArray());
    try
    {
        await project.SaveAsync(path);var loaded=await ReviewProject.LoadAsync(path);Check(loaded.Workspace.ViewFor(BookSide.Original,before.Documents[0].Path).ShowSourceOverview&&loaded.Workspace.ViewFor(BookSide.Revision,"book.xhtml").ShowSourceOverview);
        Check(bytes.All(item=>loaded.After!.Resources[item.Key].SequenceEqual(item.Value))&&!loaded.Workspace.ViewFor(BookSide.Revision,"nav.xhtml").ShowSourceOverview);
        var json=System.Text.Json.Nodes.JsonNode.Parse(System.Text.Json.JsonSerializer.Serialize(loaded.Workspace,ValidationProfile.JsonOptions))!;
        foreach(var entry in json["Documents"]!.AsObject())entry.Value!.AsObject().Remove("ShowSourceOverview");
        var legacy=System.Text.Json.JsonSerializer.Deserialize<WorkspaceState>(json.ToJsonString(),ValidationProfile.JsonOptions);var restored=WorkspaceState.Restore(legacy,before,after,false);Check(restored.Documents.Values.All(view=>!view.ShowSourceOverview));
    }
    finally{File.Delete(path);}
});
await Test("Incomplete validation profiles fail explicitly instead of producing successful counters", async () =>
{
    var book=await Html("<p>Validate</p>");var profile=new ValidationProfile {AllowedElements=null!};
    var rejected=false;try{Inspector.Inspect(book,profile);}catch(InvalidDataException ex){rejected=ex.Message.Contains("AllowedElements");}Check(rejected);
    Check(Inspector.Inspect(book,new ValidationProfile()).All(r=>r.Severity!="Error"));
});
await Test("Literal source search preserves Unicode offsets, case rules and actual line positions", () =>
{
    var source="<p>😀 č ć</p>\r\n<p>Č ć Ж</p>";var input=new SourceSearchInput(BookSide.Original,"text.xhtml",source,true);
    var result=SourceSearch.Find([input],"Č ć");Check(result.Matches.Count==2&&!result.Truncated);
    Check(result.Matches[0].Offset==source.IndexOf("č ć",StringComparison.Ordinal)&&result.Matches[1] is {Line:2,Column:4});
    Check(result.Matches.All(m=>m.Document.ReadOnly&&source.Substring(m.Offset,m.Length).Equals("č ć",StringComparison.OrdinalIgnoreCase)));
    Check(SourceSearch.Find([input],"c c").Matches.Count==0&&SourceSearch.Find([input],"c\u030c").Matches.Count==0);
    return Task.CompletedTask;
});
await Test("Source search never crosses resources and identifies truncated or cancelled work", () =>
{
    var inputs=new[]{new SourceSearchInput(BookSide.Revision,"one.xhtml","first needle needle",false),new SourceSearchInput(BookSide.Revision,"two.xhtml","second needle",false)};
    Check(SourceSearch.Find(inputs,"first needle needle second").Matches.Count==0);
    var limited=SourceSearch.Find(inputs,"needle",2);Check(limited.Truncated&&limited.Matches.Count==2&&limited.Matches.All(m=>m.Document.Path=="one.xhtml"));
    Check(SourceSearch.Find(inputs,"",2).Matches.Count==0);
    using var cancelled=new CancellationTokenSource();cancelled.Cancel();var stopped=false;
    try{SourceSearch.Find(inputs,"needle",ct:cancelled.Token);}catch(OperationCanceledException){stopped=true;}Check(stopped);
    return Task.CompletedTask;
});
await Test("Document locations retain semantic offsets, source positions and directional selection", () =>
{
    var source="<html xmlns='http://www.w3.org/1999/xhtml'><head><title>Positions</title></head><body><p id='p'>A &amp; <em>😀 Ж</em> tail.</p><p>Second.</p></body></html>";
    using var model=new DesignDocument(source);var offset=source.IndexOf("Ж",StringComparison.Ordinal)+1;
    var active=model.LocationAtSource(BookSide.Original,"text.xhtml",offset);
    Check(active is {Side:BookSide.Original,Path:"text.xhtml",ElementId:"p",BlockIndex:0}&&active.SourceOffset==offset&&active.TextOffset=="A & 😀 Ж".Length);
    var anchor=model.LocationAtSource(BookSide.Original,"text.xhtml",source.IndexOf("tail",StringComparison.Ordinal)+4);
    Check(new DocumentSelection(anchor,active).Direction==SelectionDirection.Backward&&new DocumentSelection(active,anchor).Direction==SelectionDirection.Forward);
    Check(new DocumentSelection(active,active).Direction==SelectionDirection.None);
    var second=model.LocationAtSource(BookSide.Revision,"text.xhtml",source.IndexOf("Second",StringComparison.Ordinal)+3);Check(second.BlockIndex==1&&second.ElementId==null&&second.TextOffset==3);
    Check(model.LocationAtSource(BookSide.Original,"text.xhtml",0) is {SourceOffset:0,BlockIndex:null});
    return Task.CompletedTask;
});
await Test("Portable workspace preserves reverse selections and sanitizes malformed selection locations", async () =>
{
    var samples=Path.GetFullPath(Path.Combine(AppContext.BaseDirectory,"../../../../../samples"));var book=await Book.LoadAsync(Path.Combine(samples,"revision.epub"));
    var project=new ReviewProject {After=book};var view=project.Workspace.ViewFor(BookSide.Revision,"book.xhtml");
    view.Selection=new(new(BookSide.Revision,"book.xhtml"){SourceOffset=120},new(BookSide.Revision,"book.xhtml"){SourceOffset=100});view.Position=view.Selection.Active;
    var path=Path.Combine(Path.GetTempPath(),Guid.NewGuid()+".bookproof");
    try
    {
        await project.SaveAsync(path);var loaded=await ReviewProject.LoadAsync(path);var restored=loaded.Workspace.ViewFor(BookSide.Revision,"book.xhtml");
        Check(restored.Selection?.Direction==SelectionDirection.Backward&&restored.Selection.Anchor.SourceOffset==120&&restored.Selection.Active.SourceOffset==100&&restored.SelectionStart==100&&restored.SelectionEnd==120);
        Check(book.Resources.All(r=>loaded.After!.Resources[r.Key].SequenceEqual(r.Value)));
        view.Selection=new(null!,new(BookSide.Original,"missing.xhtml"));view.SelectionStart=10;view.SelectionEnd=15;view.Position=new(BookSide.Revision,"book.xhtml"){SourceOffset=10,BlockIndex=int.MaxValue};
        var clean=WorkspaceState.Restore(project.Workspace,null,book,false).ViewFor(BookSide.Revision,"book.xhtml");
        Check(clean.Selection?.Direction==SelectionDirection.Backward&&clean.Selection.Anchor.SourceOffset==15&&clean.Selection.Active.SourceOffset==10&&clean.Position?.BlockIndex==null);
    }
    finally{File.Delete(path);}
});
await Test("Semantic locations resolve back to entity-aware source boundaries including original HTML", () =>
{
    var source="<html><head><title>Positions</title></head><body><p id='p'>A &amp; <em data-x='a>b'>😀 Ж</em> tail.<br>End.</p></body></html>";
    using var model=new DesignDocument(source);
    foreach(var textOffset in new[]{0,4,6,8})
    {
        var location=new DocumentLocation(BookSide.Original,"original.html","p",textOffset){BlockIndex=0};
        var resolved=model.SourceOffsetAtLocation(location);Check(resolved!=null&&model.LocationAtSource(BookSide.Original,"original.html",resolved.Value).TextOffset==textOffset);
    }
    var raw=source.IndexOf("a>b",StringComparison.Ordinal)+1;var exact=model.LocationAtSource(BookSide.Original,"original.html",raw);
    Check(model.SourceOffsetAtLocation(exact)==raw&&model.SourceOffsetAtLocation(new(BookSide.Original,"original.html","missing"))==null);
    return Task.CompletedTask;
});
await Test("Reading and PDF view preferences restore safely and replacing one book retains its peer", async () =>
{
    var samples=Path.GetFullPath(Path.Combine(AppContext.BaseDirectory,"../../../../../samples"));
    var session=new EditingSession();session.SetBook(BookSide.Original,await Book.LoadAsync(Path.Combine(samples,"original.html")));session.SetBook(BookSide.Revision,await Book.LoadAsync(Path.Combine(samples,"revision.epub")));
    var original=session.Workspace.ViewFor(BookSide.Original,"original.html");original.Reading=new(new(BookSide.Original,"original.html"){BlockIndex=0},.4);
    session.Workspace.ReadingResources[BookSide.Original]="original.html";
    var revision=session.Workspace.ViewFor(BookSide.Revision,"book.xhtml");revision.SourceHorizontalOffset=double.NaN;revision.Reading=new(new(BookSide.Revision,"book.xhtml"){BlockIndex=int.MaxValue},double.NaN);
    session.Workspace.PdfView=new() {Zoom=double.NaN,ViewportX=-1,ViewportY=double.PositiveInfinity,Page=-10};
    var restored=WorkspaceState.Restore(session.Workspace,session.Project.Before,session.Project.After,true);
    Check(restored.ViewFor(BookSide.Revision,"book.xhtml").Reading is {Fraction:0,Location:{BlockIndex:null}}&&restored.ViewFor(BookSide.Revision,"book.xhtml").SourceHorizontalOffset==0);
    Check(restored.PdfView is {Zoom:1,ViewportX:0,ViewportY:0,Page:1}&&restored.ReadingResources[BookSide.Original]=="original.html");
    session.SetBook(BookSide.Revision,await Book.LoadAsync(Path.Combine(samples,"revision.epub")));
    Check(ReferenceEquals(original,session.Workspace.ViewFor(BookSide.Original,"original.html"))&&!session.Workspace.Documents.ContainsKey("Revision:book.xhtml")&&session.Workspace.ReadingResources[BookSide.Original]=="original.html");
});
await Test("Synchronization groups persist every pair and migrate legacy preferences", async () =>
{
    var samples=Path.GetFullPath(Path.Combine(AppContext.BaseDirectory,"../../../../../samples"));var book=await Book.LoadAsync(Path.Combine(samples,"revision.epub"));
    var path=Path.Combine(Path.GetTempPath(),Guid.NewGuid()+".bookproof");
    try
    {
        foreach(var group in new[]{SyncPanes.Books,SyncPanes.Pdf|SyncPanes.Original,SyncPanes.Pdf|SyncPanes.Revision,SyncPanes.All})
        {
            var project=new ReviewProject {After=book};project.Workspace.SyncGroup=group;
            await project.SaveAsync(path);var loaded=await ReviewProject.LoadAsync(path);
            Check(loaded.Workspace.EffectiveSyncGroup==group);
            Check(WorkspaceState.Restore(loaded.Workspace,null,book,false).EffectiveSyncGroup==group);
        }
        Check(WorkspaceState.Restore(new(){FollowPdf=false},null,book,false).EffectiveSyncGroup==SyncPanes.Books);
        Check(WorkspaceState.Restore(new(){SyncGroup=(SyncPanes)99},null,book,false).EffectiveSyncGroup==SyncPanes.All);
    }
    finally{File.Delete(path);}
});
await Test("Navigation aligns matched tokens across different wrapping inline markup and resource splits", async () =>
{
    var original=await Html("<h1>Title</h1><p id='first'>Alpha <em>unchanged</em> text with old ending.</p><p id='last'>Gamma end.</p>",name:"original.html");
    var revision=await Html("<h1>Title</h1>",name:"one.html");
    var second=await Html("<p id='different'>Alpha&nbsp;  \n<strong>unchanged</strong> text with new ending.</p><p>Gamma end.</p>",name:"two.html");
    revision.Documents.Add(second.Documents[0]);revision.Resources["two.html"]=second.OriginalBytes;
    using var map=new NavigationMap(NavigationInput.Capture(original,[]),NavigationInput.Capture(revision,[]));
    var target=map.Map(new(BookSide.Original,"original.html","first",8),BookSide.Revision);
    Check(target is {Location:{Path:"two.html",ElementId:"different"},Approximate:false});
    using var model=new DesignDocument(second.Documents[0].OriginalHtml);
    Check(model.LocationAtSource(BookSide.Revision,"two.html",target!.Location.SourceOffset!.Value).TextOffset==target.Location.TextOffset);
    Check(map.Map(target.Location,BookSide.Original)?.Location is {Path:"original.html",TextOffset:8});
    var comparison=map.Comparison!;var raw=comparison.Before.Text.IndexOf("old",StringComparison.Ordinal);
    Check(NavigationMap.MapOffset(comparison,BookSide.Original,raw) is {Approximate:true});
    Check(original.Documents.All(d=>!d.Dirty)&&revision.Documents.All(d=>!d.Dirty));
});
await Test("Navigation snapshots use valid drafts and reject ambiguous absent and unrelated anchors", async () =>
{
    var original=await Html("<p id='p'>Alpha stable text</p>",name:"a.html");var revision=await Html("<p id='q'>Alpha stable text</p>",name:"b.html");
    var buffer=new SourceBuffer(BookSide.Revision,"b.html",revision.Documents[0].OriginalHtml,false);buffer.Update(buffer.Draft.Replace("Alpha","Inserted Alpha"),false);
    buffer.Update("<html",true);Check(buffer.Error!=null);
    using var map=new NavigationMap(NavigationInput.Capture(original,[]),NavigationInput.Capture(revision,[buffer]));
    Check(map.Map(new(BookSide.Original,"a.html","p",6),BookSide.Revision)?.Location.TextOffset==15);
    Check(map.Map(new(BookSide.Original,"a.html","missing"),BookSide.Revision)==null);
    var other=await Html("<p>Different</p>");using var unrelated=new NavigationMap(NavigationInput.Capture(original,[]),NavigationInput.Capture(other,[]));
    Check(unrelated.Map(new(BookSide.Original,"a.html","p"),BookSide.Revision)==null);
    var duplicate=await Html("<p id='p'>Alpha</p><p id='p'>stable text</p>",name:"dup.html");
    using var ambiguous=new NavigationMap(NavigationInput.Capture(duplicate,[]),NavigationInput.Capture(revision,[]));
    Check(ambiguous.Map(new(BookSide.Original,"dup.html","p"),BookSide.Revision)==null);
});
await Test("PDF inverse navigation requires one calibrated physical page and preserves printed labels", async () =>
{
    var original=await Html("<p>Start <span id='i' role='doc-pagebreak' aria-label='i'></span>Alpha.</p><p><span id='ii' role='doc-pagebreak' aria-label='ii'></span>Beta.</p>",name:"original.html");
    var revision=await Html("<p>Start Alpha.</p><p id='beta'>Beta.</p>",name:"revision.html");
    using var map=new NavigationMap(NavigationInput.Capture(original,[]),NavigationInput.Capture(revision,[]));var mapping=new PageMapping();
    Check(map.FromPdf(2,mapping,BookSide.Revision)==null);mapping.Calibrate(map.OriginalPages[0],1);
    Check(map.FromPdf(2,mapping,BookSide.Revision)?.Location.ElementId=="beta");
    Check(map.PageFor(new(BookSide.Revision,"revision.html","beta",1))?.Label=="ii");
    mapping.Calibrate(map.OriginalPages[1],1);Check(map.FromPdf(1,mapping,BookSide.Revision)==null);
    Check(map.FromPdf(3,mapping,BookSide.Original)==null&&map.OriginalPages[0].Label=="i");
});
await Test("Synchronization mode copies safely and migrates an unlocked legacy workspace", () =>
{
    Check(WorkspaceState.Restore(new(){SyncScrolling=false},null,null,false).EffectiveSyncMode==SynchronizationMode.Manual);
    Check(WorkspaceState.Restore(new(){SyncMode=SynchronizationMode.Manual},null,null,false).EffectiveSyncMode==SynchronizationMode.Manual);
    Check(WorkspaceState.Restore(new(){SyncMode=(SynchronizationMode)99},null,null,false).EffectiveSyncMode==SynchronizationMode.Locked);
    return Task.CompletedTask;
});
await Test("Navigation ranges retain exact inline source endpoints and independent footnote scope", async () =>
{
    var original=await Html("<p id='p'>Alpha <em>changed</em> text.</p><p>With"+reference+"</p>"+note,name:"a.html");
    var revision=await Html("<p id='p'>Alpha <em>corrected</em> text.</p><p>With"+reference+"</p>"+note.Replace("Tekst","Changed"),name:"b.html");
    using var map=new NavigationMap(NavigationInput.Capture(original,[]),NavigationInput.Capture(revision,[]));
    var comparison=Compare(original,revision);var change=comparison.Changes.Single();var range=map.RangeAt(comparison.After,BookSide.Revision,change.AfterStart,change.AfterLength)!;
    Check(range.Start.ElementId=="p"&&range.Start.TextOffset==6&&range.End.TextOffset==15&&!range.Truncated);
    var source=revision.Documents[0].OriginalHtml;var selected=source[range.Start.SourceOffset!.Value..range.End.SourceOffset!.Value];Check(selected=="corrected",$"Selected source: {selected}; range: {range}");
    var notes=Compare(original,revision,TextScope.Footnotes);change=notes.Changes.Single();range=map.RangeAt(notes.After,BookSide.Revision,change.AfterStart,change.AfterLength)!;
    Check(range.Start.BlockIndex==2&&range.Start.TextOffset==0&&source[range.Start.SourceOffset!.Value..range.End.SourceOffset!.Value]=="Changed");
});
await Test("Navigation ranges stop at source boundaries instead of selecting an unrelated file", async () =>
{
    var original=await Html("<p>First old text</p><p>Second old text</p>",name:"original.html");
    var revision=await Html("<p>First new text</p>",name:"first.html");var second=await Html("<p>Second new text</p>",name:"second.html");revision.Documents.Add(second.Documents[0]);revision.Resources["second.html"]=second.OriginalBytes;
    using var map=new NavigationMap(NavigationInput.Capture(original,[]),NavigationInput.Capture(revision,[]));
    var range=map.RangeAt(BookSide.Revision,0,map.Comparison!.After.Text.Length)!;
    Check(range is {Start:{Path:"first.html"},End:{Path:"first.html"},Truncated:true}&&range.End.SourceOffset>range.Start.SourceOffset);
});
await Test("Source element inspection resolves inline IDs and exact enclosing tag ranges", () =>
{
    var source="<html><head><title>Elements</title></head><body><p id='p'>A <span id='inline' style='color:blue'>word <em>inside</em></span> tail.</p></body></html>";
    using var model=new DesignDocument(source);
    Check(model.ElementAtSourceOffset(source.IndexOf("word",StringComparison.Ordinal))?.Id=="inline");
    Check(model.ElementAtSourceOffset(source.IndexOf("inside",StringComparison.Ordinal))?.LocalName=="em");
    Check(model.ElementAtSourceOffset(source.IndexOf("tail",StringComparison.Ordinal))?.Id=="p"&&model.ElementAtSourceOffset(-1)==null);
    return Task.CompletedTask;
});
await Test("Duplicate block IDs use an explicit structural location and never guess an ambiguous ID", () =>
{
    var source="<html><head><title>Duplicates</title></head><body><p id='same'>First</p><p id='same'>Second</p></body></html>";using var model=new DesignDocument(source);
    Check(model.SourceOffsetAtLocation(new(BookSide.Revision,"text.xhtml","same",3){BlockIndex=1})==source.IndexOf("Second",StringComparison.Ordinal)+3);
    Check(model.SourceOffsetAtLocation(new(BookSide.Revision,"text.xhtml","same",3))==null);
    return Task.CompletedTask;
});
await Test("Split scroll settings and separate viewport anchors persist and sanitize safely", async () =>
{
    var samples=Path.GetFullPath(Path.Combine(AppContext.BaseDirectory,"../../../../../samples"));var book=await Book.LoadAsync(Path.Combine(samples,"revision.epub"));
    var project=new ReviewProject {After=book};var view=project.Workspace.ViewFor(BookSide.Revision,"book.xhtml");
    project.Workspace.SplitScrollLinks[BookSide.Revision]=false;project.Workspace.SplitScrollLinks[BookSide.Original]=false;
    view.CodeReading=new(new(BookSide.Revision,"book.xhtml"){BlockIndex=1,SourceOffset=200},.2);view.DesignReading=new(new(BookSide.Revision,"book.xhtml"){BlockIndex=2},.6);
    project.Workspace.CodeReadingResources[BookSide.Revision]=project.Workspace.DesignReadingResources[BookSide.Revision]="book.xhtml";
    var path=Path.Combine(Path.GetTempPath(),Guid.NewGuid()+".bookproof");
    try
    {
        await project.SaveAsync(path);var loaded=await ReviewProject.LoadAsync(path);var restored=loaded.Workspace.ViewFor(BookSide.Revision,"book.xhtml");
        Check(!loaded.Workspace.IsSplitScrollLinked(BookSide.Revision)&&!loaded.Workspace.IsSplitScrollLinked(BookSide.Original));
        Check(restored.CodeReading?.Location.BlockIndex==1&&restored.DesignReading?.Location.BlockIndex==2&&restored.DesignReading.Fraction==.6);
        Check(loaded.Workspace.CodeReadingResources[BookSide.Revision]=="book.xhtml"&&loaded.Workspace.DesignReadingResources[BookSide.Revision]=="book.xhtml");
        view.CodeReading=new(new(BookSide.Revision,"book.xhtml"){BlockIndex=int.MaxValue},double.NaN);view.DesignReading=new(new(BookSide.Revision,"book.xhtml"),double.PositiveInfinity);
        project.Workspace.CodeReadingResources[BookSide.Original]="missing.xhtml";
        var clean=WorkspaceState.Restore(project.Workspace,null,book,false);
        Check(clean.ViewFor(BookSide.Revision,"book.xhtml").CodeReading is {Fraction:0,Location:{BlockIndex:null}}&&clean.ViewFor(BookSide.Revision,"book.xhtml").DesignReading?.Fraction==0);
        Check(!clean.CodeReadingResources.ContainsKey(BookSide.Original)&&new WorkspaceState().IsSplitScrollLinked(BookSide.Revision));
    }
    finally{File.Delete(path);}
});
await Test("Printed source labels remain separate from original PDF mapping labels", async () =>
{
    var original=await Html("<p id='text'><span id='page' role='doc-pagebreak' aria-label='12'></span>Same text.</p>",name:"original.html");
    var revision=await Html("<p id='text'><span id='page' role='doc-pagebreak' aria-label='xii'></span>Same text.</p>",name:"revision.html");
    using var map=new NavigationMap(NavigationInput.Capture(original,[]),NavigationInput.Capture(revision,[]));var location=new DocumentLocation(BookSide.Revision,"revision.html","text",3){BlockIndex=0};
    Check(map.SourcePageAt(location)?.Label=="xii"&&map.PageFor(location)?.Label=="12");
    Check(map.SourcePageAt(new(BookSide.Revision,"revision.html","missing"))==null);
});
await Test("Source outline explicitly identifies printed EPUB pages including labels without IDs", () =>
{
    var source="<html><head><title>Outline</title></head><body><h1>Heading</h1><p><span role='doc-pagebreak' aria-label='vii'></span>Text <span id='numbered' role='doc-pagebreak' aria-label='42'></span>tail.</p></body></html>";
    var outline=Book.GetSourceOutline(source);var pages=outline.Where(m=>m.Kind==SourceLandmarkKind.PrintedPage).ToArray();
    Check(pages.Length==2&&pages[0] is {Id:null,PrintedLabel:"vii"}&&pages[0].Label=="EPUB page vii");
    Check(pages[1].Label=="EPUB page 42 · #numbered"&&source[pages[0].Offset..].StartsWith("<span role="));
    Check(outline.Single(m=>m.Kind==SourceLandmarkKind.Heading).Label.StartsWith("h1"));return Task.CompletedTask;
});
await Test("PDF mapping exposes exact numeric ordinal and unresolved provenance without inventing identities", () =>
{
    var pages=new[]{new PageMarker("a#first","10","a",0,0),new PageMarker("a#second","12","a",20,1),new PageMarker("b#roman","iv","b",40,2)};
    var mapping=new PageMapping {Offset=2};var offset=mapping.Describe(pages[0],pages);
    Check(offset is {PdfPage:12,Basis:PageMappingBasis.Offset,Anchor:null,Problem:null});
    mapping.Calibrate(pages[0],3);var direct=mapping.Describe(pages[0],pages);var numeric=mapping.Describe(pages[1],pages);var ordinal=mapping.Describe(pages[2],pages);
    Check(direct is {PdfPage:3,Basis:PageMappingBasis.ExplicitAnchor}&&direct.AnchorMarker==pages[0]);
    Check(mapping.Resolve(pages[0],[..pages,pages[0] with {Position=100}])==3);
    Check(numeric is {PdfPage:5,Basis:PageMappingBasis.NumericFromAnchor}&&numeric.Anchor?.MarkerKey=="a#first");
    Check(ordinal is {PdfPage:5,Basis:PageMappingBasis.OrdinalFromAnchor}&&ordinal.AnchorMarker==pages[0]);
    mapping.Calibrate(pages[1],8);Check(mapping.Describe(pages[2],pages) is {PdfPage:9,AnchorMarker:{Key:"a#second"}});
    mapping.Anchors.RemoveAll(a=>a.MarkerKey==pages[1].Key);Check(mapping.Resolve(pages[2],pages)==5);
    mapping.Anchors.Clear();Check(mapping.Describe(pages[2],pages) is {PdfPage:null,Basis:PageMappingBasis.Unresolved,Problem:not null});
    var duplicates=new[]{pages[0],pages[0] with {Order=1}};mapping.Calibrate(pages[0],2);
    Check(mapping.Describe(pages[0],duplicates) is {PdfPage:null,Problem:not null});
    Check(mapping.Describe(pages[0],[]) is {PdfPage:null,Problem:not null});
    mapping.Anchors.Add(new(pages[0].Key,3));Check(mapping.Describe(pages[1],pages) is {PdfPage:null,Problem:not null});
    return Task.CompletedTask;
});
await Test("Source column weights and explicit Inspector hiding persist with conservative layout defaults", async () =>
{
    var book=await Html("<p>Layout preferences do not change book content.</p>");
    var saved=new WorkspaceState {InspectorHidden=true,TwoWayPaneWeights=[2,3],ThreeWayPaneWeights=[1,2,3]};
    var clean=WorkspaceState.Restore(saved,null,book,false);
    Check(clean.InspectorHidden&&Math.Abs(clean.TwoWayPaneWeights[0]-.4)<1e-9&&Math.Abs(clean.ThreeWayPaneWeights[2]-.5)<1e-9);
    var project=new ReviewProject {After=book,Workspace=clean};var path=Path.Combine(Path.GetTempPath(),Guid.NewGuid()+".bookproof");
    try
    {
        await project.SaveAsync(path);var loaded=await ReviewProject.LoadAsync(path);
        Check(loaded.Workspace.InspectorHidden&&loaded.Workspace.TwoWayPaneWeights.SequenceEqual(clean.TwoWayPaneWeights)&&loaded.Workspace.ThreeWayPaneWeights.SequenceEqual(clean.ThreeWayPaneWeights));
        saved.TwoWayPaneWeights=[double.NaN,1];saved.ThreeWayPaneWeights=[0,-1,2];clean=WorkspaceState.Restore(saved,null,book,false);
        Check(clean.TwoWayPaneWeights.SequenceEqual(new[]{.5,.5})&&clean.ThreeWayPaneWeights.All(v=>Math.Abs(v-1d/3)<1e-9));
        saved.TwoWayPaneWeights=null!;saved.ThreeWayPaneWeights=[1];clean=WorkspaceState.Restore(saved,null,book,false);
        Check(clean.SourcePaneWeights(2).All(v=>v==.5)&&clean.SourcePaneWeights(1).Single()==1);
    }
    finally{File.Delete(path);}
});
await Test("Auxiliary source navigation resolves its own blocks and repeated no-ID page labels outside lexical comparison", () =>
{
    var auxiliary="<html><head><title>Auxiliary</title></head><body><h1 id='heading'>Appendix</h1><p id='text'><span role='doc-pagebreak' aria-label='iv'></span>First text. <span role='doc-pagebreak' aria-label='ix'></span>Later text.</p></body></html>";
    var input=new NavigationInput("auxiliary",[new("main.xhtml","<html><head><title>Main</title></head><body><p>Main spine.</p></body></html>",true),new("aux.xhtml",auxiliary,false)],new Dictionary<string,byte[]>());
    using var map=new NavigationMap(null,input);var offset=auxiliary.LastIndexOf("<span",StringComparison.Ordinal);
    var location=new DocumentLocation(BookSide.Revision,"aux.xhtml"){SourceOffset=offset};
    Check(map.Map(location,BookSide.Revision)?.Location is {Path:"aux.xhtml",BlockIndex:1,TextOffset:12});
    Check(map.SourcePageAt(location) is {Label:"ix",Document:"aux.xhtml",SourceOffset:not null});
    Check(map.Map(new(BookSide.Revision,"aux.xhtml","heading"),BookSide.Revision)?.Location is {BlockIndex:0});
    Check(map.Map(new(BookSide.Revision,"aux.xhtml","missing"),BookSide.Revision)==null&&map.Map(location,BookSide.Original)==null);
    return Task.CompletedTask;
});
await Test("Document reading geometry normalizes and persists independently for each source", async () =>
{
    var book=await Html("<p>Reading preferences preserve source content.</p>");
    var workspace=new WorkspaceState();workspace.Presentations[BookSide.Revision]=new() {Width=960,Height=1200,Left=60,Right=70,Top=40,Bottom=50,FitToPane=false};
    var project=new ReviewProject {After=book,Workspace=workspace};var path=Path.Combine(Path.GetTempPath(),Guid.NewGuid()+".bookproof");
    try
    {
        await project.SaveAsync(path);var loaded=await ReviewProject.LoadAsync(path);var paper=loaded.Workspace.PresentationFor(BookSide.Revision);
        Check(paper is {Width:960,Height:1200,Left:60,Right:70,Top:40,Bottom:50,FitToPane:false});
        Check(loaded.Workspace.PresentationFor(BookSide.Original) is {Width:740,Left:25,FitToPane:true});
        var bad=DocumentPresentation.Normalize(new() {Width=double.NaN,Height=-1,Left=double.PositiveInfinity,Right=9999,Top=-5});
        Check(bad.Width==740&&bad.Height==240&&bad.Left==25&&bad.Right==222&&bad.Top==0);
    }
    finally{File.Delete(path);}
});
await Test("Code appearance and Split orientation persist independently of reading zoom", async () =>
{
    var book=await Html("<p>Code view settings are not book content.</p>");var state=new WorkspaceState();var view=state.ViewFor(BookSide.Revision,book.Documents[0].Path);
    state.GroupChangesByFile=true;view.SourceFontSize=21;view.SourceZoom=1.7;view.Zoom=1.2;state.StackedSplits[BookSide.Revision]=true;
    var project=new ReviewProject {After=book,Workspace=state};var path=Path.Combine(Path.GetTempPath(),Guid.NewGuid()+".bookproof");
    try
    {
        await project.SaveAsync(path);var loaded=await ReviewProject.LoadAsync(path);var restored=loaded.Workspace.ViewFor(BookSide.Revision,book.Documents[0].Path);
        Check(loaded.Workspace.GroupChangesByFile&&restored.SourceFontSize==21&&restored.SourceZoom==1.7&&restored.Zoom==1.2&&loaded.Workspace.StackedSplits[BookSide.Revision]);
        view.SourceZoom=double.NaN;Check(WorkspaceState.Restore(state,null,book,false).ViewFor(BookSide.Revision,book.Documents[0].Path).SourceZoom==1);
    }
    finally{File.Delete(path);}
});
await Test("Incremental comparison reuses stable outer regions and retains a changed original anchor", async () =>
{
    var body=string.Join("",Enumerable.Range(0,120).Select(i=>$"<p id='p{i}'>Paragraph {i} alpha{i} beta{i} gamma{i} delta{i} epsilon{i} zeta{i} eta{i} theta{i} final{i}.</p>"));
    var before=await Html(body,name:"original.html");var text=body.Replace("gamma20","changed20").Replace("gamma80","changed80");var after=await Html(text,name:"revision.html");
    var previous=ComparisonEngine.Compare(before,after,new());var selected=previous.Changes.Last();
    var revised=await Html(text.Replace("gamma50","changed50"),name:"revision.html");var updated=ComparisonEngine.Update(previous,before,revised,new());var full=ComparisonEngine.Compare(before,revised,new());
    Check(updated.Changes.SequenceEqual(full.Changes));Check(updated.RecomputedTokens<full.RecomputedTokens/2);
    Check(ComparisonEngine.RetainSelection(previous,selected,updated)?.Fingerprint==selected.Fingerprint);
    var edited=await Html(text.Replace("changed80","revised80"),name:"revision.html");var next=ComparisonEngine.Update(previous,before,edited,new());var retained=ComparisonEngine.RetainSelection(previous,selected,next);
    Check(retained!=null&&retained.BeforeStart==selected.BeforeStart&&retained.Fingerprint!=selected.Fingerprint);
    var resolved=await Html(text.Replace("changed80","gamma80"),name:"revision.html");Check(ComparisonEngine.RetainSelection(previous,selected,ComparisonEngine.Update(previous,before,resolved,new()))==null);
    for(var round=0;round<12;round++)
    {
        var current=await Html(body.Replace($"gamma{10+round*8}",$"updated{round} čćž"),name:"revision.html");var actual=ComparisonEngine.Update(previous,before,current,new());var expected=ComparisonEngine.Compare(before,current,new());
        Check(actual.Changes.SequenceEqual(expected.Changes),"Incremental result differs from a fresh comparison.");previous=actual;
    }
});
await Test("Incremental comparison falls back for repeated anchors and invalidates changed options", async () =>
{
    var repeated=Enumerable.Repeat("<p>The same repeated sentence has many common words and no unique textual anchor at all.</p>",100).ToArray();
    var before=await Html(string.Concat(repeated));var old=ComparisonEngine.Compare(before,before,new());repeated[50]="<p>A changed sentence with punctuation!</p>";var after=await Html(string.Concat(repeated));
    var updated=ComparisonEngine.Update(old,before,after,new());var full=ComparisonEngine.Compare(before,after,new());Check(updated.Changes.SequenceEqual(full.Changes)&&updated.RecomputedTokens==full.RecomputedTokens);
    var options=new CompareOptions(IgnoreWhitespace:false);var changed=ComparisonEngine.Update(updated,before,after,options);Check(changed.Changes.SequenceEqual(ComparisonEngine.Compare(before,after,options).Changes));
    using var cancel=new CancellationTokenSource();cancel.Cancel();try{ComparisonEngine.Update(old,before,after,new(),cancel.Token);throw new Exception("Ignored cancellation");}catch(OperationCanceledException){}
});
await Test("PDF reference rectangles validate explicit coordinates and persist their exact source identity", async () =>
{
    var hash=new string('A',64);var region=new PdfReferenceRegion(hash,2,.1,.2,.3,.4);Check(region.IsValid(3));
    Check(!(region with {X=.9}).IsValid(3)&&!(region with {Width=0}).IsValid(3)&&!(region with {Y=double.NaN}).IsValid(3)&&!region.IsValid(1)&&!(region with {SourceHash="bad"}).IsValid(3));
    var project=new ReviewProject {PdfRegions=[region]};var path=Path.Combine(Path.GetTempPath(),Guid.NewGuid()+".bookproof");
    try{await project.SaveAsync(path);var loaded=await ReviewProject.LoadAsync(path);Check(loaded.PdfRegions.Single()==region);}
    finally{File.Delete(path);}
});
await Test("PDF verification records exact change and source context and ignores only its display timestamp", async () =>
{
    var proof=new PdfVerification("change",new string('A',64),2,10,3,15,4,"a.xhtml","b.xhtml","anchor",null,DateTimeOffset.UtcNow);
    Check(proof.Matches(proof with {RecordedAt=proof.RecordedAt.AddHours(1)}));
    Check(!proof.Matches(proof with {AfterStart=16})&&!proof.Matches(proof with {MappingSignature="new anchor"})&&!proof.Matches(proof with {SourceHash=new string('B',64)})&&!proof.Matches(proof with {Fingerprint="edited"})&&!proof.Matches(proof with {Scope=TextScope.Footnotes}));
    var project=new ReviewProject {PdfVerifications=[proof]};var path=Path.Combine(Path.GetTempPath(),Guid.NewGuid()+".bookproof");
    try{await project.SaveAsync(path);Check((await ReviewProject.LoadAsync(path)).PdfVerifications.Single()==proof);}finally{File.Delete(path);}
});
await Test("Safe source formatting preserves mixed text opaque XML sections and selection offsets", () =>
{
    var source="<?xml version='1.0'?>\r\n<html xmlns='http://www.w3.org/1999/xhtml' xmlns:c='urn:custom'><head><title>Format</title></head><body><p id='p' class='body'>A <em title='1 > 0' data-x='yes'>word</em> &amp; text.</p><!-- <fake a='1' b='2'> --><c:box id='box' data-a='x'><![CDATA[<fake a='1' b='2'>]]></c:box></body></html>";
    var result=SourceFormatting.FormatXhtml(source);Check(result.Edits.Count>0&&result.Text.Contains("\r\n  xmlns="));
    var word=source.IndexOf("word",StringComparison.Ordinal);Check(result.Text.Substring(result.MapOffset(word),4)=="word");
    var attribute=source.IndexOf("1 > 0",StringComparison.Ordinal);Check(result.Text.Substring(result.MapOffset(attribute),5)=="1 > 0");
    Check(result.Text.Contains("<!-- <fake a='1' b='2'> -->")&&result.Text.Contains("<![CDATA[<fake a='1' b='2'>]]>"));
    Check(SourceFormatting.FormatXhtml(result.Text).Edits.Count==0);
    try{SourceFormatting.FormatXhtml("<html");throw new Exception("Formatted invalid source");}catch(System.Xml.XmlException){}
    return Task.CompletedTask;
});
await Test("Cleanup previews enumerate exact opt-in source edits without changing text or foreign markup", () =>
{
    var source="<?xml version='1.0'?>\r\n<html xmlns='http://www.w3.org/1999/xhtml' xmlns:c='urn:custom'><head><title>Clean</title></head><body><p class='  '>Čć <b class='x x y'>bold <i>italic</i></b> &amp; text.</p><c:b class='x x'>foreign</c:b><!-- <b class='x x'> --> <![CDATA[<b>raw</b>]]></body></html>";
    var none=SourceCleanup.Preview(source,new(false,false,false));Check(none.After==source&&none.Changes.Count==0);
    var empty=SourceCleanup.Preview(source,new());Check(empty.Changes.Count==1&&!empty.After.Contains("class='  '")&&empty.After.Contains("<b class='x x y'>"));
    var all=SourceCleanup.Preview(source,new(true,true,true));Check(all.Changes.Count==6&&all.After.Contains("<strong class='x y'>bold <em>italic</em></strong>"));
    Check(all.After.Contains("<c:b class='x x'>foreign</c:b>")&&all.After.Contains("<!-- <b class='x x'> -->")&&all.After.Contains("<![CDATA[<b>raw</b>]]>"));
    var word=source.IndexOf("italic",StringComparison.Ordinal);Check(all.After.Substring(all.MapOffset(word),6)=="italic");Check(SourceCleanup.Preview(all.After,new(true,true,true)).Changes.Count==0);
    var namespaced="<h:html xmlns:h='http://www.w3.org/1999/xhtml'><h:head/><h:body><h:b id='x'>Č</h:b></h:body></h:html>";Check(SourceCleanup.Preview(namespaced,new(false,false,true)).After.Contains("<h:strong id='x'>Č</h:strong>"));
    try{SourceCleanup.Preview("<html",new());throw new Exception("Cleaned malformed source");}catch(System.Xml.XmlException){}
    return Task.CompletedTask;
});
await Test("Source structural commands preserve ranges identities Unicode and reject unsafe boundaries", () =>
{
    var source="<html xmlns='http://www.w3.org/1999/xhtml' xmlns:c='urn:custom'><head><title>Structure</title></head><body><p id='p'>Čć word <em id='mark' title='1 > 0'>nested</em> tail.</p><p>Second</p><c:box>foreign</c:box></body></html>";
    var start=source.IndexOf("word",StringComparison.Ordinal);var end=source.IndexOf(" tail",StringComparison.Ordinal);var wrapped=SourceStructure.Wrap(source,end,start,"strong");
    Check(wrapped.Text.Contains("<strong>word <em id='mark' title='1 > 0'>nested</em></strong>"));Check(wrapped.Anchor>wrapped.Active&&wrapped.Text[wrapped.Active..wrapped.Anchor]==source[start..end]);
    var unwrapped=SourceStructure.Unwrap(wrapped.Text,wrapped.Anchor,wrapped.Active);Check(unwrapped.Text==source&&unwrapped.Anchor==end&&unwrapped.Active==start);
    var nested=source.IndexOf("nested",StringComparison.Ordinal);var renamed=SourceStructure.Rename(source,nested,nested+6,"strong");Check(renamed.Text.Contains("<strong id='mark' title='1 > 0'>nested</strong>")&&renamed.Text[renamed.Anchor..renamed.Active]=="nested");
    var paragraph=SourceStructure.Rename(source,start,start+4,"h2");Check(paragraph.Text.Contains("<h2 id='p'>")&&paragraph.Text.Contains("</h2><p>Second"));
    void Refuses(Action action){try{action();throw new Exception("Unsafe structural command accepted");}catch(InvalidDataException){}catch(System.Xml.XmlException){}}
    Refuses(()=>SourceStructure.Unwrap(source,nested,nested));Refuses(()=>SourceStructure.Rename(source,start,start,"span"));
    Refuses(()=>SourceStructure.Wrap(source,source.IndexOf("<p id=",StringComparison.Ordinal),source.IndexOf("<c:box>",StringComparison.Ordinal),"span"));
    Refuses(()=>SourceStructure.Wrap(source,source.IndexOf("id='p'",StringComparison.Ordinal)+4,start,"em"));Refuses(()=>SourceStructure.Rename(source,source.IndexOf("foreign",StringComparison.Ordinal),source.IndexOf("foreign",StringComparison.Ordinal),"span"));
    var title=source.IndexOf("Structure",StringComparison.Ordinal);Refuses(()=>SourceStructure.Wrap(source,title,title+9,"em"));
    var restricted="<html xmlns='http://www.w3.org/1999/xhtml'><head/><body><style>text</style><ul> </ul></body></html>";var raw=restricted.IndexOf("text",StringComparison.Ordinal);Refuses(()=>SourceStructure.Wrap(restricted,raw,raw+4,"span"));var space=restricted.IndexOf("<ul>",StringComparison.Ordinal)+4;Refuses(()=>SourceStructure.Wrap(restricted,space,space+1,"span"));
    var unicode=source.Replace("Čć","😀");var split=unicode.IndexOf("😀",StringComparison.Ordinal)+1;Refuses(()=>SourceStructure.Wrap(unicode,split,split+1,"em"));
    var prefixed="<h:html xmlns:h='http://www.w3.org/1999/xhtml'>\r<h:head/><h:body><h:em>word</h:em></h:body></h:html>";var caret=prefixed.IndexOf("word",StringComparison.Ordinal);Check(SourceStructure.Rename(prefixed,caret,caret,"strong").Text.Contains("<h:strong>word</h:strong>"));
    return Task.CompletedTask;
});
await Test("XHTML completion uses local profile context classes IDs resources namespaces and exact ranges", async () =>
{
    var profile=new ValidationProfile();var book=await Html("<p class='book-class' id='other'>Book</p>");book.Resources["styles/site.css"]=Encoding.UTF8.GetBytes(".style-only { color: red; background: url('image.svg'); } /* .ghost {} */ @media screen { [title='.fake'] .nested { color: blue; } }");
    var catalog=SourceCompletionCatalog.Capture(book,profile,"Text/chapter.xhtml") with {Paths=["Text/chapter.xhtml","Images/cover & page.png","Text/notes.xhtml"],Targets=[new("Text/notes.xhtml","note-č")]};
    const string header="<html xmlns='http://www.w3.org/1999/xhtml' xmlns:epub='http://www.idpf.org/2007/ops'><head/><body>";
    SourceCompletionResult? At(string fragment){var mark=fragment.IndexOf('|');var source=header+fragment.Replace("|","");return SourceCompletion.Suggest(catalog,source,"Text/chapter.xhtml",header.Length+mark);}
    Check(At("<ul><|>")!.Entries.Select(e=>e.Text).SequenceEqual(new[]{"li"}));Check(At("<p><st|rong>")!.Entries.Single().Text=="strong");
    var range=At("<p><st|rong>")!;Check(range.End-range.Start==6);Check(At("<p></|>")!.Entries.Single().Text=="p");
    Check(At("<p id='p' cl|ass='x'>")!.Entries.Single().Text=="class");Check(!At("<p id='p' |>")!.Entries.Any(e=>e.Text=="id"));
    Check(At("<p class='bo|'>")!.Entries.Any(e=>e.Text=="book-class"));Check(At("<p class='body-text style-|'>")!.Entries.Single().Text=="style-only");Check(!At("<p class='|'>")!.Entries.Any(e=>e.Text is "svg" or "ghost" or "fake"));Check(At("<p class='nested|'>")!.Entries.Single().Text=="nested");
    Check(At("<p id='here'>Text</p><a href='#he|'>")!.Entries.Single().Text=="#here");
    Check(At("<a href='notes|'>")!.Entries.Any(e=>e.Text=="notes.xhtml#note-%C4%8D"));Check(At("<img src='../Images/co|'/>")!.Entries.Single().Text=="../Images/cover%20%26%20page.png");
    Check(At("<p id='item'/><p id='item|'>")!.Entries.All(e=>e.Text!="item"));Check(At("<p id='label'/><p aria-labelledby='la|'>")!.Entries.Single().Text=="label");
    Check(At("<!-- <p cl| -->")==null&&At("<![CDATA[<p cl|]]>")==null&&At("<p>Plain |text")==null&&At("<p onclick='|'>")==null);
    Check(At("<p xmlns:c='urn:custom'><c:box cl|>")==null);
    var qualified="<h:html xmlns:h='http://www.w3.org/1999/xhtml'><h:head/><h:body><h:st";Check(SourceCompletion.Suggest(catalog,qualified,"Text/chapter.xhtml",qualified.Length)!.Entries.Single().Text=="h:strong");
    var many=catalog with {Classes=Enumerable.Range(0,250).Select(i=>"class-"+i).ToArray()};var large=header+"<p class='class-";var bounded=SourceCompletion.Suggest(many,large,"Text/chapter.xhtml",large.Length)!;Check(bounded.Total==250&&bounded.Entries.Count==200);
});
await Test("Source diagnostics retain exact CRLF Unicode EOF and root ranges and clear only with valid text", async () =>
{
    var valid="<html xmlns='http://www.w3.org/1999/xhtml'><head/><body><p>Valid</p></body></html>";var buffer=new SourceBuffer(BookSide.Revision,"chapter.xhtml",valid,false);
    var bad="<html xmlns='http://www.w3.org/1999/xhtml'>\r\n<head/><body>\r\n<p>Čć 😀</wrong></body></html>";buffer.Update(bad);var error=buffer.Diagnostic!;
    Check(buffer.Error!=null&&error.Line==3&&bad.Substring(error.Offset,error.Length)=="wrong"&&buffer.ValidPreview==valid);
    Check(error.Column==error.Offset-bad.LastIndexOf('\n',error.Offset)&&buffer.Draft==bad);buffer.Update("<html xmlns='http://www.w3.org/1999/xhtml'>");Check(buffer.Diagnostic is {Length:0} eof&&eof.Offset==buffer.Draft.Length);
    buffer.Update("<?xml version='1.0'?>\r\n<html><head/><body/></html>");Check(buffer.Diagnostic is {Rule:"XHTML root",Line:2,Column:1} root&&buffer.Draft.Substring(root.Offset,root.Length)=="<html>");
    buffer.Discard();Check(buffer.Draft==valid&&buffer.Error==null&&buffer.Diagnostic==null);
    var book=await Book.LoadAsync(Path.GetFullPath(Path.Combine(AppContext.BaseDirectory,"../../../../../samples/revision.epub")));book.Resources["book.xhtml"]=Encoding.UTF8.GetBytes(bad);
    var imported=await Book.LoadBytesAsync(book.Name,await book.ExportBytesAsync());var session=new EditingSession();session.SetBook(BookSide.Revision,imported);var baseline=session.Open(BookSide.Revision,"book.xhtml");
    Check(!baseline.Modified&&baseline.Diagnostic!=null);baseline.Update(valid);Check(baseline.Diagnostic==null);baseline.Discard();Check(!baseline.Modified&&baseline.Diagnostic!=null&&baseline.Draft==bad);
});
await Test("Rendered search separates visible text from raw markup hidden content and invalid source snapshots", () =>
{
    var source="<html xmlns='http://www.w3.org/1999/xhtml' xmlns:epub='http://www.idpf.org/2007/ops'><head><title>HeadNeedle</title><link rel='stylesheet' href='../styles/site.css'/></head><body>\r\n<p id='p' title='AttributeNeedle'>A <em>bold</em> &amp; čĆ</p><p hidden='hidden'>HiddenNeedle</p><p class='concealed'>CssNeedle</p><!-- CommentNeedle --><script>ScriptNeedle</script><p>Second Needle</p><p>Third Needle</p><aside epub:type='footnote' id='note'><p>NoteNeedle</p></aside></body></html>";
    var input=new SourceSearchInput(BookSide.Revision,"Text/chapter.xhtml",source,false) {RequireXhtml=true};var resources=new Dictionary<BookSide,IReadOnlyDictionary<string,byte[]>> {{BookSide.Revision,new Dictionary<string,byte[]> {{"styles/site.css",Encoding.UTF8.GetBytes(".concealed { display: none; }")}}}};
    var rendered=SourceSearch.FindRendered(new[]{input},"A bold & čĆ",resources);var hit=rendered.Matches.Single();Check(hit.Line==2&&source.Substring(hit.Offset,hit.Length)=="A <em>bold</em> &amp; čĆ"&&hit.Excerpt.Contains("A bold & čĆ"));Check(hit.Selection is {Anchor.BlockIndex:{},Active.BlockIndex:{}} selection&&selection.Active.TextOffset-selection.Anchor.TextOffset==11&&selection.Anchor.SourceOffset==hit.Offset&&selection.Active.SourceOffset==hit.Offset+hit.Length);
    foreach(var query in new[]{"AttributeNeedle","HiddenNeedle","CssNeedle","CommentNeedle","ScriptNeedle","HeadNeedle","<em>"})Check(SourceSearch.Find(new[]{input},query).Matches.Count==1&&SourceSearch.FindRendered(new[]{input},query,resources).Matches.Count==0,query);
    Check(SourceSearch.FindRendered(new[]{input},"NoteNeedle",resources).Matches.Count==1);
    var limited=SourceSearch.FindRendered(new[]{input},"Needle",resources,limit:1);Check(limited.Truncated&&limited.Matches.Count==1);
    var broken=input with {Path="broken.xhtml",Source="<html><broken>"};var validAndBroken=SourceSearch.FindRendered(new[]{input,broken},"A bold",resources);Check(validAndBroken.Matches.Count==1&&validAndBroken.SkippedResources.Single().StartsWith("broken.xhtml:"));
    var noBlock=input with {Source="<html xmlns='http://www.w3.org/1999/xhtml'><head/><body>Unsupported direct text</body></html>"};Check(SourceSearch.FindRendered(new[]{noBlock},"Unsupported",resources).Unmapped==1);
    var first=input with {Path="first.xhtml",Source="<html xmlns='http://www.w3.org/1999/xhtml'><head/><body><p>lastword</p></body></html>"};var next=input with {Path="next.xhtml",Source="<html xmlns='http://www.w3.org/1999/xhtml'><head/><body><p>firstword</p></body></html>"};var cross=SourceSearch.FindRendered(new[]{first,next},"lastword\nfirstword",resources);Check(cross.Matches.Count==0&&cross.Unmapped==1);
    var original=input with {Side=BookSide.Original,ReadOnly=true};Check(SourceSearch.FindRendered(new[]{original},"A bold",resources).Matches.Single().Document.ReadOnly);
    var cr=input with {Source=source.Replace("\r\n","\r")};Check(SourceSearch.FindRendered(new[]{cr},"A bold",resources).Matches.Single().Line==2&&SourceSearch.Find(new[]{cr},"AttributeNeedle").Matches.Single().Line==2);
    using var cancel=new CancellationTokenSource();cancel.Cancel();try{SourceSearch.FindRendered(new[]{input},"Needle",resources,ct:cancel.Token);throw new Exception("Ignored search cancellation");}catch(OperationCanceledException){}
    return Task.CompletedTask;
});
await Test("Find options preserve Unicode distinctions and bound literal whole-word regex and zero-length matching", () =>
{
    var text="Čaj čaj čajnik čaj_2 čaj2 čaj-čaj ć c\u0301 Жж жж";var input=new SourceSearchInput(BookSide.Revision,"source.txt",text,false);
    int Count(string query,SourceSearchOptions? options=null)=>SourceSearch.Find(new[]{input},query,options:options).Matches.Count;
    Check(Count("čaj")==7&&Count("čaj",new(MatchCase:true))==6&&Count("čaj",new(WholeWord:true))==4&&Count("čaj",new(true,true))==3);
    Check(Count("ć")==1&&Count("c",new(WholeWord:true))==0&&Count("жж")==2&&Count("жж",new(MatchCase:true))==1);
    Check(Count("čaj(?:nik|_2|2)",new(UseRegex:true))==3&&Count("čaj",new(WholeWord:true,UseRegex:true))==4);
    var zero=SourceSearch.Find(new[]{input},"(?=čaj)",options:new(UseRegex:true));Check(zero.Matches.Count==7&&zero.Matches.All(m=>m.Length==0));
    try{Count("[",new(WholeWord:true,UseRegex:true));throw new Exception("Invalid regex accepted");}catch(ArgumentException){}
    var slow=input with {Source=new string('a',30000)+"!"};try{SourceSearch.Find(new[]{slow},"^(a+)+$",options:new(UseRegex:true));throw new Exception("Unbounded regex completed");}catch(System.Text.RegularExpressions.RegexMatchTimeoutException){}
    var html=input with {Path="chapter.xhtml",Source="<html xmlns='http://www.w3.org/1999/xhtml'><head/><body><p>Č<em>aj</em> čajnik</p></body></html>",RequireXhtml=true};var resources=new Dictionary<BookSide,IReadOnlyDictionary<string,byte[]>>();
    var rendered=SourceSearch.FindRendered(new[]{html},"čaj",resources,options:new(WholeWord:true));Check(rendered.Matches.Count==1&&rendered.Matches[0].Length>3);
    var caret=SourceSearch.FindRendered(new[]{html},"(?=Čaj)",resources,options:new(MatchCase:true,UseRegex:true));Check(caret.Matches.Count==1&&caret.Matches[0].Length==0&&html.Source[caret.Matches[0].Offset]=='Č');
    return Task.CompletedTask;
});
await Test("Replacement previews validate all files and undo a whole draft batch without touching committed content", async () =>
{
    var book=await Book.LoadAsync(Path.GetFullPath(Path.Combine(AppContext.BaseDirectory,"../../../../../samples/revision.epub")));
    var session=new EditingSession();session.SetBook(BookSide.Revision,book);
    var body="<html xmlns='http://www.w3.org/1999/xhtml'><head/><body><p>NeedleNeedle čć</p></body></html>";
    var a=session.Open(BookSide.Revision,"book.xhtml");var b=session.Open(BookSide.Revision,"nav.xhtml");session.UpdateDraft(a,body);session.UpdateDraft(b,body);
    var original=book.Resources.ToDictionary(r=>r.Key,r=>r.Value.ToArray());
    SourceSearchMatch[] Hits()=>SourceSearch.Find(new[]{new SourceSearchInput(BookSide.Revision,a.Path,a.Draft,false),new SourceSearchInput(BookSide.Revision,b.Path,b.Draft,false)},"Needle").Matches.ToArray();
    var plan=session.PreviewReplacement(Hits(),"Čć");Check(plan.Matches==4&&plan.Edits.Count==2&&a.Draft==body&&b.Draft==body);
    var undo=session.ApplyReplacement(plan);Check(a.Draft.Contains("ČćČć čć")&&b.Draft==a.Draft&&session.HasDrafts);session.ApplyReplacement(undo);Check(a.Draft==body&&b.Draft==body);
    Check(original.All(r=>book.Resources[r.Key].SequenceEqual(r.Value))&&!session.CanUndo);
    try{session.PreviewReplacement(Hits(),"<");throw new Exception("Invalid XHTML preview accepted");}catch(System.Xml.XmlException){}
    Check(a.Draft==body&&b.Draft==body);
    plan=session.PreviewReplacement(Hits(),"Changed");session.UpdateDraft(b,body+"<!-- newer -->");
    try{session.ApplyReplacement(plan);throw new Exception("Stale preview applied");}catch(InvalidOperationException){}
    Check(a.Draft==body&&b.Draft.EndsWith("<!-- newer -->"));
    session.UpdateDraft(b,"<html");plan=session.PreviewReplacement(Hits().Where(hit=>hit.Document.Path==a.Path).ToArray(),"Only");undo=session.ApplyReplacement(plan);Check(b.Draft=="<html"&&b.Error!=null);session.ApplyReplacement(undo);Check(a.Draft==body&&b.Draft=="<html");
    var readOnly=new SourceSearchMatch(new(BookSide.Original,a.Path,body,true),0,1,1,1,"original");
    try{session.PreviewReplacement([readOnly],"X");throw new Exception("Original replacement accepted");}catch(InvalidOperationException){}
    session.UpdateDraft(a,body.Replace("</p>","</wrong>"));var malformed=a.Draft;
    var fix=SourceSearch.Find(new[]{new SourceSearchInput(BookSide.Revision,a.Path,a.Draft,false)},"wrong").Matches;
    undo=session.ApplyReplacement(session.PreviewReplacement(fix,"p"));Check(a.Error==null);session.ApplyReplacement(undo);Check(a.Draft==malformed&&a.Error!=null);
    session.UpdateDraft(a,body);undo=session.ApplyReplacement(session.PreviewReplacement(Hits().Where(hit=>hit.Document.Path==a.Path).ToArray(),"Safe"));var changed=a.Draft;session.UpdateDraft(a,changed+"<!-- typing -->");
    try{session.ApplyReplacement(undo);throw new Exception("Undo erased subsequent typing");}catch(InvalidOperationException){}Check(a.Draft.EndsWith("<!-- typing -->"));
});
await Test("Projection tokenization retains supplementary scalars and never normalizes isolated surrogate halves", async () =>
{
    var raw="Čaj 😀 𐐀 e\u0301";var tokens=TextProjection.Tokenize(raw,new());Check(tokens.Count==4&&tokens[1].Value=="😀"&&tokens[2].Value=="𐐀"&&tokens[3].Key=="é");
    Check(tokens.All(token=>raw.Substring(token.Start,token.Length)==token.Value)&&tokens[1].Length==2&&tokens[2].Length==2);
    var malformed=TextProjection.Tokenize("bad\uD83D",new());Check(malformed.Last().Value=="\uD83D"&&malformed.Last().Key=="\uD83D");
    Check(Compare(await Html("<p>Čaj 😀</p>"),await Html("<p>Čaj 😃</p>")).Changes.Count==1);
});
await Test("Rendered replacement preserves inline markup hidden text entities and references byte for byte", async () =>
{
    var book=await Book.LoadAsync(Path.GetFullPath(Path.Combine(AppContext.BaseDirectory,"../../../../../samples/revision.epub")));
    var session=new EditingSession();session.SetBook(BookSide.Revision,book);var buffer=session.Open(BookSide.Revision,"book.xhtml");
    var body="<p id='p' data-keep='x > y'>A <em id='e'>bo<strong>ld</strong></em><span hidden='hidden'>SECRET</span> &amp; Čć <a id='page12' role='doc-pagebreak' aria-label='12'>12</a>end<a id='ref' href='#note' epub:type='noteref'>1</a></p>";
    var source="<html xmlns='http://www.w3.org/1999/xhtml' xmlns:epub='http://www.idpf.org/2007/ops'><head/><body>"+body+"<!-- keep comment --><aside id='note' epub:type='footnote'><p>Note <em>body</em> &amp; stuff<a href='#ref' epub:type='backlink'>Back</a></p></aside></body></html>";
    session.UpdateDraft(buffer,source);var committed=book.Resources.ToDictionary(r=>r.Key,r=>r.Value.ToArray());
    var resources=new Dictionary<BookSide,IReadOnlyDictionary<string,byte[]>> {{BookSide.Revision,book.Resources}};
    SourceSearchResult Find(string query,SourceSearchOptions? settings=null)=>SourceSearch.FindRendered([new(BookSide.Revision,buffer.Path,buffer.Draft,false) {RequireXhtml=true}],query,resources,options:settings);
    var hit=Find("A bold & Čć end").Matches.Single();Check(hit.TextRanges is {Count:5},"Expected individual visible text contributions");
    var replacement="New <&> 😀";var plan=session.PreviewReplacement([hit],replacement);var expectedBody="<p id='p' data-keep='x > y'>"+System.Net.WebUtility.HtmlEncode(replacement)+"<em id='e'><strong></strong></em><span hidden='hidden'>SECRET</span><a id='page12' role='doc-pagebreak' aria-label='12'>12</a><a id='ref' href='#note' epub:type='noteref'>1</a></p>";
    Check(plan.Edits.Single().After==source.Replace(body,expectedBody),"Inline source or skipped content changed");var undo=session.ApplyReplacement(plan);session.ApplyReplacement(undo);Check(buffer.Draft==source);
    hit=Find("Note body & stuff").Matches.Single();undo=session.ApplyReplacement(session.PreviewReplacement([hit],"Changed note"));Check(buffer.Draft.Contains("<p>Changed note<em></em><a href='#ref' epub:type='backlink'>Back</a></p>"));session.ApplyReplacement(undo);
    session.UpdateDraft(buffer,source.Replace(body,"<p>repeat<b id='one'>word</b>repeat<b id='two'>word</b></p>"));
    var repeated=buffer.Draft;var hits=Find("repeatword").Matches;Check(hits.Count==2);undo=session.ApplyReplacement(session.PreviewReplacement(hits,"X"));Check(buffer.Draft.Contains("<p>X<b id='one'></b>X<b id='two'></b></p>"));session.ApplyReplacement(undo);Check(buffer.Draft==repeated);
    session.UpdateDraft(buffer,source.Replace(body,"<p>First\r\n<em>second</em>&#13;last</p>"));hits=Find("First\nsecond\rlast").Matches;Check(hits.Count==1&&hits[0].TextRanges!=null);session.ApplyReplacement(session.PreviewReplacement(hits,"Line"));Check(buffer.Draft.Contains("<p>Line<em></em></p>"));
    Check(committed.All(r=>book.Resources[r.Key].SequenceEqual(r.Value)),"Replacement changed committed book bytes");
});
await Test("Replacement refuses generated gaps cross-file ranges partial scalars and unsupported regex substitutions", async () =>
{
    var book=await Book.LoadAsync(Path.GetFullPath(Path.Combine(AppContext.BaseDirectory,"../../../../../samples/revision.epub")));
    var session=new EditingSession();session.SetBook(BookSide.Revision,book);var buffer=session.Open(BookSide.Revision,"book.xhtml");
    var source="<html xmlns='http://www.w3.org/1999/xhtml'><head/><body><p>Needle &amp; &#x1F600; 😀</p><p>Next</p></body></html>";session.UpdateDraft(buffer,source);
    var resources=new Dictionary<BookSide,IReadOnlyDictionary<string,byte[]>>();
    SourceSearchInput Input()=>new(BookSide.Revision,buffer.Path,buffer.Draft,false) {RequireXhtml=true};
    SourceSearchResult Rendered(string query,SourceSearchOptions? options=null)=>SourceSearch.FindRendered([Input()],query,resources,options:options);
    void Reject(IReadOnlyList<SourceSearchMatch> hits,string replacement,string message)
    {try{session.PreviewReplacement(hits,replacement);throw new Exception("Unsafe replacement accepted");}catch(InvalidOperationException ex){Check(ex.Message.Contains(message),ex.Message);}Check(buffer.Draft==source);}
    Reject(Rendered("😀\nNext").Matches,"X","generated separator");
    var partial=Rendered("\uD83D",new(UseRegex:true)).Matches.Where(m=>m.TextRanges==null).ToArray();Check(partial.Length==1);Reject(partial,"X","partial text boundary");
    var split=SourceSearch.Find([Input()],"\uD83D",options:new(UseRegex:true)).Matches;Reject(split,"X","Unicode scalar");
    var regex=SourceSearch.Find([Input()],"Needle",options:new(UseRegex:true)).Matches;
    foreach(var replacement in new[]{"$1","${name}","$&","$$","$`","$'","$+","$_"})Reject(regex,replacement,"substitutions are not supported");
    var literal=SourceSearch.Find([Input()],"Needle").Matches;Check(session.PreviewReplacement(literal,"$1").Edits.Single().After.Contains("$1"));
    var inline=Rendered("Needle &").Matches.Single();var across=inline with {Selection=inline.Selection! with {Active=inline.Selection!.Active with {Path="nav.xhtml"}}};Reject([across],"X","file boundaries");
    var caret=Rendered("(?=😀)",new(UseRegex:true)).Matches;Check(caret.Count==2&&caret.All(hit=>hit.TextRanges is {Count:1}));var undo=session.ApplyReplacement(session.PreviewReplacement(caret,"X"));Check(buffer.Draft.Contains("X&#x1F600; X😀"));session.ApplyReplacement(undo);Check(buffer.Draft==source);
    var foreign=Input() with {Path="next.xhtml",Source="<html xmlns='http://www.w3.org/1999/xhtml'><head/><body><p>Firstword</p></body></html>"};var boundary=SourceSearch.FindRendered([Input(),foreign],"Next\nFirstword",resources);Check(boundary.Matches.Count==0&&boundary.Unmapped==1);
});
await Test("Shared draft history restores valid previews through invalid edits and clears redo only on a new branch", async () =>
{
    var book=await Book.LoadAsync(Path.GetFullPath(Path.Combine(AppContext.BaseDirectory,"../../../../../samples/revision.epub")));var session=new EditingSession();session.SetBook(BookSide.Revision,book);
    var buffer=session.Open(BookSide.Revision,"book.xhtml");var baseline=buffer.Draft;var other=session.Open(BookSide.Revision,"nav.xhtml");session.UpdateDraft(other,"<html");
    var a=baseline.Replace("OCR error","First");var b=baseline.Replace("OCR error","Second");session.UpdateDraft(buffer,a);session.UpdateDraft(buffer,"<html");session.UpdateDraft(buffer,b);var revision=buffer.Revision;
    Check(session.UndoDraft(buffer)&&buffer.Draft=="<html"&&buffer.Error!=null&&buffer.ValidPreview==a&&buffer.Revision>revision);
    Check(session.UndoDraft(buffer)&&buffer.Draft==a&&buffer.Error==null&&buffer.ValidPreview==a);
    Check(session.UndoDraft(buffer)&&buffer.Draft==baseline&&!buffer.Modified&&!buffer.CanUndo&&buffer.CanRedo&&other.Draft=="<html");
    Check(session.RedoDraft(buffer)&&buffer.Draft==a);session.UpdateDraft(buffer,a);Check(buffer.CanRedo);session.UpdateDraft(buffer,b);Check(!buffer.CanRedo);Check(session.UndoDraft(buffer)&&buffer.Draft==a);
    buffer.Discard();Check(buffer.Draft==baseline&&!buffer.CanUndo&&!buffer.CanRedo);Check(!session.UndoDraft(buffer));
    var original=await Book.LoadAsync(Path.GetFullPath(Path.Combine(AppContext.BaseDirectory,"../../../../../samples/original.html")));session.Project.Before=original;var readOnly=session.Open(BookSide.Original,original.Documents[0].Path);
    try{session.UndoDraft(readOnly);throw new Exception("Original draft history was writable");}catch(InvalidOperationException){}Check(!readOnly.CanUndo&&!readOnly.CanRedo);
    var foreign=new EditingSession();try{foreign.UndoDraft(buffer);throw new Exception("Foreign buffer accepted");}catch(InvalidOperationException){}
});
await Test("Draft history forms a commit boundary and retains only unapplied concurrent text after Apply", async () =>
{
    var book=await Book.LoadAsync(Path.GetFullPath(Path.Combine(AppContext.BaseDirectory,"../../../../../samples/revision.epub")));var session=new EditingSession();session.SetBook(BookSide.Revision,book);var buffer=session.Open(BookSide.Revision,"book.xhtml");var baseline=buffer.Draft;
    session.UpdateDraft(buffer,baseline.Replace("OCR error","Committed edit"));await session.ApplyDraftsAsync();Check(!buffer.CanUndo&&!buffer.CanRedo&&!buffer.Modified&&session.CanUndo);await session.UndoAsync();Check(buffer.Draft==baseline&&!buffer.CanUndo);await session.RedoAsync();Check(buffer.Draft.Contains("Committed edit")&&!buffer.CanUndo);
    session.UpdateDraft(buffer,buffer.Draft.Replace("Committed edit","Staged edit"));var staged=buffer.Draft;var pending=session.ApplyDraftsAsync();session.UpdateDraft(buffer,staged.Replace("Staged edit","Later typing"));await pending;
    Check(buffer.Baseline==staged&&buffer.Draft.Contains("Later typing")&&buffer.Modified&&buffer.CanUndo);Check(session.UndoDraft(buffer)&&buffer.Draft==staged&&!buffer.Modified);Check(!buffer.CanUndo&&buffer.CanRedo);Check(session.RedoDraft(buffer)&&buffer.Draft.Contains("Later typing"));
});
await Test("Shared draft history bounds retained edits without retaining whole valid document snapshots", async () =>
{
    var book=await Book.LoadAsync(Path.GetFullPath(Path.Combine(AppContext.BaseDirectory,"../../../../../samples/revision.epub")));var session=new EditingSession();session.SetBook(BookSide.Revision,book);var buffer=session.Open(BookSide.Revision,"book.xhtml");var baseline=buffer.Draft;
    for(var i=0;i<300;i++)session.UpdateDraft(buffer,baseline+$"<!-- {i} -->");var count=0;while(session.UndoDraft(buffer))count++;Check(count==256&&!buffer.CanUndo&&buffer.CanRedo&&buffer.Modified);while(session.RedoDraft(buffer)){}Check(buffer.Draft==baseline+"<!-- 299 -->");
});
await Test("Validation JSON freezes semantic findings profile scope versions and unvalidated draft metadata", async () =>
{
    var book=await Html("<p id='p'>Text</p>");var profile=new ValidationProfile();var rows=new List<InspectionRow> {new("Issues","Broken internal link","missing","book.xhtml#ref","Error","Real <s>content</s>"),new("Changes","Page marker removed","12","original.html#p12","Error"),new("Issues","Unapproved class","custom","book.xhtml · p","Warning"),new("Structure","p","view-only detail","book.xhtml","Info","decorated UI must not be serialized")};
    var snapshot=ValidationReportSnapshot.Capture(book,book,profile,42,rows,validatedAt:DateTimeOffset.Parse("2026-11-16T00:00:00+01:00"));rows.Clear();profile.AllowedClasses.Clear();
    var buffer=new SourceBuffer(BookSide.Revision,"book.xhtml","<html xmlns='http://www.w3.org/1999/xhtml'><head/><body/></html>",false);buffer.Update("<html>UNSAVED_SECRET");var exported=snapshot.Export("0.3.0.104",43,true,true,[buffer],DateTimeOffset.Parse("2026-11-16T01:00:00+01:00"));buffer.Update("<html>NEWER_SECRET");
    using var json=System.Text.Json.JsonDocument.Parse(ValidationReportExport.ToJson(exported));var root=json.RootElement;Check(root.GetProperty("schemaVersion").GetInt32()==1&&root.GetProperty("applicationVersion").GetString()=="0.3.0.104"&&root.GetProperty("capturedProjectVersion").GetInt64()==42);
    Check(root.GetProperty("scope").GetString()=="Committed revision + original semantic audit"&&root.GetProperty("validationCompleted").GetBoolean()&&!root.GetProperty("epubCheckRun").GetBoolean()&&root.GetProperty("errors").GetInt32()==2&&root.GetProperty("warnings").GetInt32()==1);
    Check(root.GetProperty("profile").GetProperty("AllowedClasses").GetArrayLength()>0&&root.GetProperty("findings").GetArrayLength()==3&&root.GetProperty("findings")[0].GetProperty("location").GetString()=="book.xhtml#ref"&&root.GetProperty("findings")[0].GetProperty("detail").GetString()=="Real <s>content</s>");
    var state=root.GetProperty("atExport");Check(state.GetProperty("committedResultsStale").GetBoolean()&&state.GetProperty("hasUnvalidatedDrafts").GetBoolean()&&state.GetProperty("unvalidatedDrafts")[0].GetProperty("revision").GetInt32()==1&&state.GetProperty("unvalidatedDrafts")[0].GetProperty("hasSyntaxError").GetBoolean());
    var text=ValidationReportExport.ToJson(exported);Check(!text.Contains("UNSAVED_SECRET")&&!text.Contains("NEWER_SECRET")&&!text.Contains("decorated UI")&&exported.ValidatedAtUtc.Offset==TimeSpan.Zero&&exported.GeneratedAtUtc.Offset==TimeSpan.Zero);
    var failed=ValidationReportSnapshot.Capture(book,null,profile,44,[],"Profile failed").Export("test",44,false,false,[]);Check(!failed.ValidationCompleted&&failed.Failure=="Profile failed"&&failed.Scope=="Committed revision"&&failed.Findings.Count==0);
});
await Test("Validation JSON writes atomically protects known inputs and retains prior output on cancellation", async () =>
{
    var directory=Path.Combine(Path.GetTempPath(),"bookproof-report-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(directory);
    try
    {
        var book=await Html("<p>Source</p>");var report=ValidationReportSnapshot.Capture(book,null,new(),7,[]).Export("0.3.0.105",7,false,false,[]);var path=Path.Combine(directory,"report.json");var input=Path.Combine(directory,"input.json");await File.WriteAllTextAsync(input,"Original input");await File.WriteAllTextAsync(path,"Previous report");
        using var cancellation=new CancellationTokenSource();cancellation.Cancel();try{await ValidationReportExport.WriteAsync(report,path,[input],cancellation.Token);throw new Exception("Cancellation ignored");}catch(OperationCanceledException){}Check(await File.ReadAllTextAsync(path)=="Previous report"&&!Directory.EnumerateFiles(directory,"*.tmp").Any());
        try{await ValidationReportExport.WriteAsync(report,input,[input]);throw new Exception("Known input overwritten");}catch(InvalidOperationException){}Check(await File.ReadAllTextAsync(input)=="Original input");
        try{ValidationReportExport.ValidateDestination(Path.Combine(directory,"report.epub"),[]);throw new Exception("Non-JSON output accepted");}catch(InvalidDataException){}
        if(!OperatingSystem.IsWindows())
        {var alias=Path.Combine(directory,"alias.json");File.CreateSymbolicLink(alias,input);try{await ValidationReportExport.WriteAsync(report,alias,[input]);throw new Exception("Input alias overwritten");}catch(InvalidOperationException){}Check(await File.ReadAllTextAsync(input)=="Original input");}
        await ValidationReportExport.WriteAsync(report,path,[input]);using var json=System.Text.Json.JsonDocument.Parse(await File.ReadAllTextAsync(path));Check(json.RootElement.GetProperty("capturedProjectVersion").GetInt64()==7&&!Directory.EnumerateFiles(directory,"*.tmp").Any());
    }
    finally{Directory.Delete(directory,true);}
});
await Test("PDF night colors persist as view preferences without changing book or PDF data and default off for older projects", async () =>
{
    var book=await Book.LoadAsync(Path.GetFullPath(Path.Combine(AppContext.BaseDirectory,"../../../../../samples/revision.epub")));var bytes=new byte[]{1,2,3};var project=new ReviewProject {After=book,PdfBytes=bytes};project.Workspace.PdfView.NightColors=true;var original=book.Resources.ToDictionary(r=>r.Key,r=>r.Value.ToArray());
    var path=Path.Combine(Path.GetTempPath(),"pdf-night-"+Guid.NewGuid()+".bookproof");try{await project.SaveAsync(path);var loaded=await ReviewProject.LoadAsync(path);Check(loaded.Workspace.PdfView.NightColors&&loaded.PdfBytes!.SequenceEqual(bytes)&&original.All(r=>loaded.After!.Resources[r.Key].SequenceEqual(r.Value)));}finally{File.Delete(path);}
    Check(!WorkspaceState.Restore(project.Workspace,null,book,false).PdfView.NightColors);
    var legacy=System.Text.Json.JsonSerializer.Deserialize<WorkspaceState>("{\"Version\":1,\"PdfView\":{\"Zoom\":1}}");Check(!WorkspaceState.Restore(legacy,null,book,true).PdfView.NightColors);
});
if(args.Length>0)await Test("Real Kant EPUB: 80 note references, 80 bodies, 393 page markers; lossless no-edit export",async()=>
{
    var watch=System.Diagnostics.Stopwatch.StartNew();
    var book=await Book.LoadAsync(args[0]);var inspection=Inspector.Inspect(book,new ValidationProfile());
    Check(inspection.Count(x=>x.Category=="Footnotes")==80);
    Check(inspection.Count(x=>x.Category=="Pages")==393);
    Check(!inspection.Any(x=>x.Name=="Broken footnote reference"));
    Check(ComparisonEngine.Compare(book,book,new CompareOptions(Scope:TextScope.All)).Changes.Count==0);
    var bytes=await book.ExportBytesAsync();var reload=await Book.LoadBytesAsync("roundtrip.epub",bytes);
    Check(book.Resources.All(x=>reload.Resources.TryGetValue(x.Key,out var y)&&x.Value.SequenceEqual(y)),"Changed an unedited resource");
    Console.WriteLine($"  Real book: {book.Documents.Count} spine documents; {watch.ElapsedMilliseconds:N0} ms.");
});
Console.WriteLine($"\n{passed} passed; {failed} failed.");
return failed==0?0:1;
