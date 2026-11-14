using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.Styling;
using System.Text.Json;
using BookProof.Core;

namespace BookProof.App;

/// <summary>The new native workspace. The mockup entry point has no book actions.</summary>
public sealed partial class StudioWindow : Window
{
    internal readonly Dictionary<string, List<Control>> Commands = new(StringComparer.Ordinal);
    private readonly NameScope _names = new();
    private static readonly Dictionary<string, string> IconPaths = ReadIcons();
    internal Grid Shell = null!, Body = null!;
    internal ContentControl LeftHost = null!, DocumentHost = null!, InspectorHost = null!, BottomHost = null!, EditorHost = null!;
    internal TabControl DocumentTabs = null!;
    internal TabControl Ribbon = null!;
    internal TextBlock ProjectLabel = null!, SaveLabel = null!, GlobalStatus = null!, DocumentStatus = null!;
    internal string Screen;
    internal WorkspaceState State;
    internal bool Mockup;
    private bool _actionsAttached;
    internal static readonly string[] Paragraphs = [
        "Moć saznanja iz principa a priori može se nazvati čistim umom, a ispitivanje njegove mogućnosti i granica uopšte kritikom čistoga uma.",
        "Kritika moći suđenja predstavlja vezu između teorijske i praktične filozofije.",
        "Ona ima zadatak da ispita princip mogućnosti iskustva uopšte, odnosno uslove pod kojima su objekti iskustva uopšte mogući.",
        "Time se ne proširuje domen saznanja, već se razjašnjava njegova granica, koja je od najveće važnosti i za teorijsku i za praktičnu upotrebu uma.",
        "U tom smislu, ona ne stvara novu filozofiju, već kroz analizu moći suđenja određuje mesto posredovanja između prirode i slobode.",
        "Stoga će se u ovom delu nastojati da se pokaže kako je moć suđenja neophodna za celinu Kantovog sistema.",
        "Pri tom se, naravno, polazi od ranije ustanovljenih principa kritike čistoga uma."
    ];
    internal const string SampleSource = "<?xml version=\"1.0\" encoding=\"utf-8\"?>\n<html xmlns=\"http://www.w3.org/1999/xhtml\" lang=\"sr-Latn\">\n  <head>\n    <title>Predgovor</title>\n    <link rel=\"stylesheet\" href=\"../Styles/book.css\" />\n  </head>\n  <body>\n    <section id=\"predgovor\">\n      <h1>PREDGOVOR</h1>\n      <p class=\"subtitle\">Prvom izdanju</p>\n      <p>Moć saznanja iz principa <em>a priori</em>\n      može se nazvati čistim umom.</p>\n      <p>Kritika moći suđenja predstavlja vezu između\n      teorijske i praktične filozofije.</p>\n    </section>\n  </body>\n</html>";

    public StudioWindow(string screen = "compare", bool mockup = true)
    {
        Screen = screen; State = WorkspaceState.ForPreview(screen); Mockup = mockup;
        NameScope.SetNameScope(this, _names);
        Title = mockup ? "BookProof · Design preview" : "BookProof"; Width = 1480; Height = 960; MinWidth = 980; MinHeight = 680;
        Classes.Add("studio");
        Shell = new Grid { RowDefinitions = new("40,Auto,*,26") };
        Shell.Children.Add(BuildTitle());
        Ribbon = BuildRibbon(); Place(Shell, Ribbon, 1);
        Body = new Grid { ColumnDefinitions = new("220,5,*,5,230"), Margin = new Thickness(6,4) };
        LeftHost = Named("StudioLeft", new ContentControl { Content = BuildNavigation() });
        DocumentHost = Named("StudioDocument", new ContentControl { Content = BuildDocument(screen) });
        InspectorHost = Named("StudioInspector", new ContentControl { Content = BuildInspector() });
        Place(Body, LeftHost, 0, 0); Place(Body, Splitter(), 0, 1); Place(Body, DocumentHost, 0, 2); Place(Body, Splitter(), 0, 3); Place(Body, InspectorHost, 0, 4);
        Place(Shell, Body, 2);
        var status = new Grid { ColumnDefinitions = new("*,Auto"), Classes = { "studio-status" }, Margin = new Thickness(8,0) };
        GlobalStatus = Named("StudioStatus", Text("Design preview · no book actions · local processing", "muted"));
        status.Children.Add(GlobalStatus);
        Place(status, Row(Text("Light"), Text("│", "muted"), Text("100%"), new Slider { Minimum = 50, Maximum = 200, Value = 100, Width = 90 }), 0, 1);
        Place(Shell, status, 3); Content = Shell;
        if (!Mockup) AttachActions();
    }

    private Control BuildTitle()
    {
        var header = new Grid { ColumnDefinitions = new("Auto,*,Auto"), Margin = new Thickness(12,4) };
        var logo = new Border { Classes = { "studio-logo" }, CornerRadius = new CornerRadius(4), Padding = new Thickness(6,0), Child = new TextBlock { Text = "B", FontSize = 21, FontWeight = FontWeight.Bold, Foreground = Brushes.White } };
        ProjectLabel = Named("StudioProjectTitle", Text("Kritika moći suđenja")); SaveLabel = Named("StudioSaveState", Text("Preview", "muted"));
        header.Children.Add(Row(logo, Text("BookProof", "brand"), Text("│", "muted"), ProjectLabel, SaveLabel));
        Place(header, Row(Field("Search commands…", 190), Cmd("settings", "Settings", "settings")), 0, 2);
        return header;
    }

    private TabControl BuildRibbon()
    {
        var tabs = Named("StudioRibbon", new TabControl { Margin = new Thickness(0), SelectedIndex = 3 });
        tabs.Items.Add(RibbonTab("File", Group("Sources", Cmd("open-original", "Original", "open"), Cmd("open-revision", "Revision", "document"), Cmd("open-pdf", "PDF source", "pdf-source")), Group("Project", Cmd("open-project", "Open project", "folder"), Cmd("save", "Save", "save"), Cmd("export", "Export EPUB", "export-epub", true))));
        tabs.Items.Add(RibbonTab("Home", Group("Clipboard", Cmd("cut", "Cut", "cut"), Cmd("copy", "Copy", "copy"), Cmd("paste", "Paste", "paste")), Group("Font", Choice("Style", "Body text", "Heading 1", "Heading 2", "Quote"), Choice("Font", "Georgia", "Serif", "Sans"), Choice("Font size", "12", "14", "16"), Cmd("bold", "Bold", "bold"), Cmd("italic", "Italic", "italic"), Cmd("underline", "Underline", "underline")), Group("Paragraph", Cmd("align-left", "Left", "align-left"), Cmd("justify", "Justify", "justify"), Cmd("list", "List", "list"), Cmd("find", "Find", "search"))));
        tabs.Items.Add(RibbonTab("Insert", Group("Content", Cmd("insert-link", "Link", "link"), Cmd("insert-image", "Image", "image"), Cmd("insert-table", "Table", "table"), Cmd("insert-footnote", "Footnote", "footnote"), Cmd("insert-page", "Page marker", "page-anchor"))));
        tabs.Items.Add(RibbonTab("Compare", Group("Sources", Cmd("open-original", "Original", "document"), Cmd("open-revision", "Revision", "document"), Cmd("open-pdf", "PDF source", "pdf-source")), Group("Changes", Cmd("previous", "Previous", "previous"), Cmd("next", "Next", "next"), Cmd("accept", "Accept", "accept"), Cmd("restore", "Reject", "reject")), Group("Review", Cmd("reviewed", "Mark reviewed", "reviewed"), Menu("Compare options", ("Semantic text", "semantic"), ("Source diff", "source-diff"), ("Ignore whitespace", "ignore-whitespace"), ("Include hidden", "include-hidden"))), Group("Workspace", Cmd("two-way", "2-way", "compare"), Cmd("three-way", "3-way", "three-way"))));
        tabs.Items.Add(RibbonTab("Review", Group("Review", Cmd("previous", "Previous", "previous"), Cmd("next", "Next", "next"), Cmd("reviewed", "Reviewed", "reviewed"), Cmd("restore", "Restore original", "restore"), Cmd("undo", "Undo", "undo"), Cmd("redo", "Redo", "redo"), Cmd("validation", "Validation", "validation"), Cmd("report", "Export report", "report"))));
        tabs.Items.Add(RibbonTab("EPUB", Group("Source", Cmd("format-source", "Format source", "format-source"), Cmd("clean-html", "Clean HTML", "clean-html"), Cmd("apply-drafts", "Apply drafts", "accept"), Cmd("discard-draft", "Discard draft", "restore")), Group("Book", Cmd("toc", "Contents", "outline"), Cmd("metadata", "Metadata", "metadata"), Cmd("stylesheet", "Stylesheet", "stylesheet"))));
        tabs.Items.Add(RibbonTab("View", Group("Document", Menu("Presentation", ("Pages", "pages"), ("Continuous", "continuous"), ("Current HTML", "current-html"), ("Entire EPUB", "entire-epub"), ("Ruler", "ruler")), Menu("Mode", ("Edit", "mode-edit"), ("Compare", "mode-compare")), Cmd("sync", "Sync scrolling", "sync")), Group("Panels", Menu("Panels", ("Changes", "panel-changes"), ("Book", "panel-book"), ("Inspector", "panel-inspector"), ("Correction", "panel-correction"), ("Reset layout", "reset-layout")), Cmd("collapse-ribbon", "Collapse ribbon", "chevron-down")), Group("Appearance", Menu("Theme", ("Light", "theme-light"), ("Dark", "theme-dark"), ("System", "theme-system"), ("Toggle document paper", "paper-theme")))));
        return tabs;
    }

    private Control BuildNavigation()
    {
        var tabs = new TabControl();
        var changes = new Grid { RowDefinitions = new("Auto,Auto,Auto,*,Auto") };
        changes.Children.Add(Named("StudioChangeCount",Heading("24 changes"))); Place(changes, Named("StudioChangeSearch",Field("Search changes…")), 1);
        Place(changes, Row(Named("StudioReviewFilter",Choice("Review filter", "All", "Pending", "Reviewed")), Named("StudioReviewedCount",Text("8 reviewed", "muted"))), 2);
        var list = Named("StudioChanges", new ListBox { SelectedIndex = 0 });
        var entries = new[] { ("OCR correction", "sudjenja → suđenja", "error"), ("Punctuation", "iskustva, → iskustva;", "warning"), ("Missing word", "… u granicama → u samim granicama", "plus"), ("Paragraph break", "Join paragraphs → Insert break", "paragraph"), ("Italic style", "čisti um → čisti um", "italic") };
        foreach (var (title, excerpt, icon) in entries)
            list.Items.Add(Row(Glyph(icon), new StackPanel { Spacing = 3, Children = { Text(title, "strong"), Text("Predgovor.xhtml · ¶3 · p. 7", "muted"), new TextBlock { Text = excerpt, TextWrapping = TextWrapping.Wrap, MaxWidth = 165 } } }));
        Place(changes, list, 3); Place(changes, new StackPanel { Margin = new Thickness(8), Spacing = 5, Children = { Named("StudioReviewProgressLabel",Text("8 of 24 reviewed", "muted")), Named("StudioReviewProgress",new ProgressBar { Value = 33, Height = 4 }) } }, 4);
        tabs.Items.Add(new TabItem { Header = "Changes", Content = changes });
        var tree = Named("StudioBookTree", new TreeView { Margin = new Thickness(5) });
        tree.Items.Add(new TreeViewItem { Header = "Kritika moći suđenja.epub", IsExpanded = true, Items = { new TreeViewItem { Header = "Text", IsExpanded = true, Items = { new TreeViewItem { Header = "Predgovor.xhtml" }, new TreeViewItem { Header = "Uvod.xhtml" } } }, new TreeViewItem { Header = "Styles", Items = { new TreeViewItem { Header = "book.css" } } }, new TreeViewItem { Header = "Images" }, new TreeViewItem { Header = "Fonts" }, new TreeViewItem { Header = "package.opf" } } });
        tabs.Items.Add(new TabItem { Header = "Book", Content = tree });
        return Surface(tabs);
    }

    internal Control BuildDocument(string screen)
    {
        var editor = new Grid { RowDefinitions = new("30,*,24,5,155") };
        var documents = DocumentTabs = Named("StudioDocumentTabs", new TabControl { SelectedIndex = 0 });
        documents.Items.Add(new TabItem { Header = Row(Glyph("document"), Text("Predgovor.xhtml"), Cmd("close-tab", "Close document", "close")) });
        documents.Items.Add(new TabItem { Header = "Uvod.xhtml" });
        editor.Children.Add(documents);
        Control content = screen switch
        {
            "edit" => SourcePane("REVISION", "Kant_revision.epub", Paper(false, true)),
            "split" => Columns(SourcePane("HTML SOURCE", "Predgovor.xhtml", CodePreview()), SourcePane("DESIGN", "Linked preview · editable", Paper(false, false))),
            "code" => Columns(SourcePane("ORIGINAL", "Kant_original.epub", CodePreview(true)), SourcePane("REVISION", "Kant_revision.epub", CodePreview())),
            "pdf" => Columns(SourcePane("ORIGINAL PDF", "Kant_scan.pdf", PdfPreview()), SourcePane("ORIGINAL EPUB", "Kant_original.epub", Paper(true, false)), SourcePane("REVISED EPUB", "Kant_revision.epub", Paper(false, false))),
            _ => Columns(SourcePane("ORIGINAL", "Kant_original.epub", Paper(true, false)), SourcePane("REVISION", "Kant_revision.epub", Paper(false, false)))
        };
        Place(editor, EditorHost = Named("StudioEditorContent", new ContentControl { Content = content }), 1);
        var local = new Grid { ColumnDefinitions = new("*,Auto"), Margin = new Thickness(8,0) };
        DocumentStatus = Named("StudioDocumentStatus", Text("Revision · Predgovor.xhtml", "muted")); local.Children.Add(DocumentStatus);
        Place(local, Row(EditorModeButton("view-code", "Code"), EditorModeButton("view-split", "Split"), EditorModeButton("view-design", "Design"), EditorModeButton("sync", "Sync")), 0, 1);
        Place(editor, local, 2); Place(editor, Splitter(true), 3);
        BottomHost = Named("StudioBottom", new ContentControl { Content = BuildBottom() }); Place(editor, BottomHost, 4);
        return editor;
    }

    private Control BuildInspector()
    {
        var stack = new StackPanel { Margin = new Thickness(10), Spacing = 12 };
        stack.Children.Add(Heading("Inspector"));
        var tabs = new TabControl();
        var fields = new StackPanel { Spacing = 10, Margin = new Thickness(0,8) };
        fields.Children.Add(Labeled("Style", Choice("Paragraph style", "Body text", "Heading 1", "Heading 2", "Quote")));
        fields.Children.Add(Labeled("Font", Choice("Document font", "Georgia", "Serif", "Sans")));
        fields.Children.Add(Labeled("Size", Choice("Document size", "12 pt", "14 pt", "16 pt")));
        fields.Children.Add(Row(Cmd("bold", "Bold", "bold"), Cmd("italic", "Italic", "italic"), Cmd("underline", "Underline", "underline")));
        fields.Children.Add(Row(Cmd("align-left", "Left", "align-left"), Cmd("align-center", "Center", "align-center"), Cmd("justify", "Justify", "justify")));
        fields.Children.Add(Labeled("Spacing", Choice("Line spacing", "1.4", "1.5", "2.0")));
        fields.Children.Add(Labeled("Language", Choice("Language", "Serbian (Latin)", "Serbian (Cyrillic)", "English")));
        tabs.Items.Add(new TabItem { Header = "Text", Content = fields });
        tabs.Items.Add(new TabItem { Header = "Structure", Content = new StackPanel { Spacing = 8, Children = { Text("body › section › p", "muted"), Labeled("Tag", Field("p")), Labeled("Class", Field("body-text")), Labeled("ID", Field("paragraph-3")), Cmd("inspect-source", "Go to source", "code") } } });
        tabs.Items.Add(new TabItem { Header = "CSS", Content = new StackPanel { Spacing = 10, Children = { Heading("p.body-text"), Labeled("font-family", Field("Georgia")), Labeled("font-size", Field("1em")), Labeled("line-height", Field("1.5")), Labeled("text-indent", Field("1.25em")), Cmd("stylesheet", "Open stylesheet", "stylesheet") } } });
        stack.Children.Add(tabs);
        stack.Children.Add(new Expander { Header = "EPUB structure", IsExpanded = true, Content = new TreeView { Items = { new TreeViewItem { Header = "body", IsExpanded = true, Items = { new TreeViewItem { Header = "section#predgovor", IsExpanded = true, Items = { new TreeViewItem { Header = "h1" }, new TreeViewItem { Header = "p.subtitle" }, new TreeViewItem { Header = "p.body-text" } } } } } } } });
        stack.Children.Add(new Expander { Header = "Validation", IsExpanded = true, Content = Row(Glyph("validation"), Text("No issues · preview", "muted")) });
        stack.Children.Add(new Expander { Header = "Typography", Content = new StackPanel { Children = { new CheckBox { Content = "Smart quotes", IsChecked = true }, new CheckBox { Content = "Nonbreaking spaces" }, new CheckBox { Content = "Show formatting marks" } } } });
        stack.Children.Add(new Expander { Header = "PDF source", Content = Row(Cmd("open-pdf", "Open PDF", "pdf-source"), Cmd("three-way", "3-way", "three-way")) });
        return Surface(new ScrollViewer { Content = stack });
    }

    private TabControl BuildBottom()
    {
        var tabs = Named("StudioToolTabs", new TabControl());
        var correction = new Grid { RowDefinitions = new("28,*"), ColumnDefinitions = new("*,*,Auto"), ColumnSpacing = 8, Margin = new Thickness(8,0,8,8) };
        var caption = Named("StudioCorrectionCaption",Text("Change 1 of 24 · OCR correction", "muted")); Grid.SetColumnSpan(caption, 3); correction.Children.Add(caption);
        Place(correction, Labeled("Original", Named("StudioBeforeChange", new TextBox { Text = "Kritika moći sudjenja", IsReadOnly = true })), 1);
        Place(correction, Labeled("Revision", Named("StudioAfterChange", new TextBox { Text = "Kritika moći suđenja" })), 1, 1);
        Place(correction, Row(Cmd("restore", "Restore", "restore"), Cmd("apply-next", "Apply & next", "apply-next", true), Cmd("reviewed", "Mark reviewed", "reviewed")), 1, 2);
        tabs.Items.Add(new TabItem { Header = "Correction", Content = correction });
        tabs.Items.Add(new TabItem { Header = "Validation", Content = Named("StudioProblems", new ListBox { Items = { "No validation has run — design preview", "Problems show severity, description, file and location." } }) });
        tabs.Items.Add(new TabItem { Header = "Find in EPUB", Content = new StackPanel { Margin = new Thickness(8), Spacing = 8, Children = { Row(Named("StudioFind", Field("Find…", 190)), Named("StudioReplace", Field("Replace…", 190)), Cmd("find-next", "Next", "next"), Cmd("replace", "Replace", "replace"), Cmd("replace-all", "Replace all")), Row(new CheckBox { Content = "Match case" }, new CheckBox { Content = "Whole word" }, new CheckBox { Content = "Regex" }, Choice("Search scope", "Current HTML", "Entire EPUB")) } } });
        tabs.Items.Add(new TabItem { Header = "PDF alignment", Content = new StackPanel { Margin = new Thickness(8), Spacing = 8, Children = { Row(Text("PDF page"), new NumericUpDown { Minimum = 1, Value = 7, Width = 85 }, Text("Offset"), new NumericUpDown { Value = 0, Width = 85 }, Cmd("set-anchor", "Set page anchor", "page-anchor"), Cmd("reset-anchors", "Reset anchors")), Row(Cmd("verify-pdf", "Verify selected change", "reviewed"), Text("Verification is a manual review action.", "muted")) } } });
        return tabs;
    }

    internal Control Paper(bool original, bool entire)
    {
        var text = new StackPanel { Margin = new Thickness(28,20), Spacing = 14 };
        text.Children.Add(new TextBlock { Text = "PREDGOVOR", FontSize = 25, FontWeight = FontWeight.Bold, HorizontalAlignment = HorizontalAlignment.Center, FontFamily = Serif });
        text.Children.Add(new TextBlock { Text = "Prvom izdanju", FontSize = 16, FontStyle = FontStyle.Italic, HorizontalAlignment = HorizontalAlignment.Center, FontFamily = Serif, Margin = new Thickness(0,0,0,12) });
        for (var i = 0; i < Paragraphs.Length; i++)
        {
            var p = Paragraphs[i]; if (original) p = p.Replace("suđenja", "sudjenja");
            var block = new SelectableTextBlock { Text = p, TextWrapping = TextWrapping.Wrap, FontSize = 16, LineHeight = 25, FontFamily = Serif };
            text.Children.Add(block);
        }
        if (entire)
        {
            text.Children.Add(Text("──── Text/Uvod.xhtml · Chapter boundary ────", "muted"));
            text.Children.Add(new TextBlock { Text = "UVOD", FontFamily = Serif, FontSize = 25, FontWeight = FontWeight.Bold });
            foreach (var p in Paragraphs.Take(3)) text.Children.Add(new SelectableTextBlock { Text = p, TextWrapping = TextWrapping.Wrap, FontFamily = Serif, FontSize = 16, LineHeight = 25 });
        }
        return new ScrollViewer { Content = new Border { Classes = { "studio-paper" }, Child = text, Margin = new Thickness(7), MinHeight = 560 } };
    }
    private Control CodePreview(bool original = false) => new TextBox { Text = original ? SampleSource.Replace("suđenja", "sudjenja") : SampleSource, IsReadOnly = true, AcceptsReturn = true, AcceptsTab = true, FontFamily = Mono, FontSize = 13, BorderThickness = new Thickness(0), Padding = new Thickness(12), TextWrapping = TextWrapping.NoWrap };
    private Control PdfPreview() => new Grid { RowDefinitions = new("32,*"), Children = { Row(Cmd("pdf-previous", "Previous PDF page", "previous"), Text("7 / 286"), Cmd("pdf-next", "Next PDF page", "next"), Choice("PDF zoom", "Fit width", "100%", "150%")), At(new Border { Classes = { "studio-scan" }, Margin = new Thickness(7), Child = Paper(false, false) }, 1) } };
    internal Control SourcePane(string title, string filename, Control content)
    {
        var grid = new Grid { RowDefinitions = new("30,*") };
        var header=new Grid{ColumnDefinitions=new("Auto,*")};
        header.Children.Add(Row(Glyph(title.Contains("ORIGINAL")?"lock":title=="HTML SOURCE"?"code":"edit"),Text(title,"strong")));
        var file=Text(filename,"muted");file.TextTrimming=TextTrimming.CharacterEllipsis;file.Margin=new Thickness(8,0,0,0);ToolTip.SetTip(file,filename);Place(header,file,0,1);
        grid.Children.Add(new Border { Classes = { "studio-source" }, Padding = new Thickness(10,5), Child = header });
        Place(grid, content, 1); return Surface(grid);
    }
    internal static FontFamily Serif => new("avares://BookProof/Assets/Fonts#DejaVu Serif");
    internal static FontFamily Mono => new("avares://BookProof/Assets/Fonts#DejaVu Sans Mono");
    internal T Named<T>(string name, T control) where T : Control { control.Name = name; _names.Register(name, control); return control; }
    private Button EditorModeButton(string id,string label)
    {
        var button=Cmd(id,label);button.MinHeight=20;button.Padding=new Thickness(4,0);button.FontSize=11;return button;
    }
    internal Button Cmd(string id, string label, string? icon = null, bool primary = false)
    {
        var button = new Button { Tag = id, Padding = new Thickness(8,5), MinHeight = 27, VerticalAlignment = VerticalAlignment.Center, Classes = { primary ? "studio-primary" : "studio-command" } };
        button.Content = icon == null ? Text(label) : Row(Glyph(icon), Text(label));
        AutomationProperties.SetName(button, label); ToolTip.SetTip(button, label);
        Track(id, button);
        if(_actionsAttached){button.Click+=async(_,_)=>await ExecuteAsync(id);_viewCleanup.Add(()=>Commands[id].Remove(button));}
        return button;
    }
    private Menu Menu(string title, params (string Label, string Id)[] entries)
    {
        var parent = new MenuItem { Header = title + " ▾" };
        foreach (var (label, id) in entries) { var item = new MenuItem { Header = label, Tag = id }; parent.Items.Add(item); Track(id, item); }
        return new Menu { Items = { parent }, VerticalAlignment = VerticalAlignment.Center };
    }
    private void Track(string id, Control control) { if (!Commands.TryGetValue(id, out var list)) Commands[id] = list = []; list.Add(control); }
    internal Control Glyph(string id) => new Viewbox { Width = 17, Height = 17, Child = new Avalonia.Controls.Shapes.Path { Width = 24, Height = 24, Data = Geometry.Parse(IconPaths.GetValueOrDefault(id, IconPaths["document"])), StrokeThickness = 1.75, StrokeLineCap = PenLineCap.Round, StrokeJoin = PenLineJoin.Round, Classes = { "studio-icon" } } };
    private static Dictionary<string, string> ReadIcons()
    {
        using var stream = AssetLoader.Open(new Uri("avares://BookProof/Assets/Icons/icons.json")); using var json = JsonDocument.Parse(stream);
        return json.RootElement.GetProperty("icons").EnumerateArray().ToDictionary(i => i.GetProperty("id").GetString()!, i => string.Join(" ", i.GetProperty("paths").EnumerateArray().Select(p => p.GetString())));
    }
    internal static TextBlock Text(string text, string? kind = null) { var c = new TextBlock { Text = text, VerticalAlignment = VerticalAlignment.Center }; if (kind != null) c.Classes.Add("studio-" + kind); return c; }
    private static TextBlock Heading(string text) => new() { Text = text, FontWeight = FontWeight.SemiBold, Margin = new Thickness(8) };
    internal static TextBox Field(string placeholder, double width = double.NaN) { var t = new TextBox { PlaceholderText = placeholder, Width = width, MinHeight = 29 }; AutomationProperties.SetName(t, placeholder); return t; }
    private static ComboBox Choice(string label, params string[] values) { var box = new ComboBox { ItemsSource = values, SelectedIndex = 0, MinWidth = 65, MinHeight = 27 }; AutomationProperties.SetName(box, label); return box; }
    private static Control Labeled(string label, Control control) => new StackPanel { Spacing = 4, Children = { Text(label, "muted"), control } };
    internal static StackPanel Row(params Control[] controls) { var s = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 7, VerticalAlignment = VerticalAlignment.Center }; foreach (var c in controls) s.Children.Add(c); return s; }
    private static Control Group(string label, params Control[] controls) => new Border { Classes = { "studio-group" }, BorderThickness = new Thickness(0,0,1,0), Padding = new Thickness(10,3), Child = new StackPanel { Spacing = 2, Children = { Row(controls), new TextBlock { Text = label, FontSize = 10, HorizontalAlignment = HorizontalAlignment.Center, Classes = { "studio-muted" } } } } };
    private static TabItem RibbonTab(string name, params Control[] groups) => new() { Header = name, Content = new ScrollViewer { HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto, VerticalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled, Content = Row(groups) } };
    internal static Border Surface(Control control) => new() { Classes = { "studio-surface" }, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(4), Child = control };
    internal static Control Columns(params Control[] panes) { var grid = new Grid { ColumnDefinitions = new(string.Join(",5,", panes.Select(_ => "*"))) }; for (var i=0;i<panes.Length;i++) { Place(grid,panes[i],0,i*2); if(i>0)Place(grid,Splitter(),0,i*2-1); } return grid; }
    private static GridSplitter Splitter(bool horizontal = false) => new() { Background = Brushes.Transparent, ResizeDirection = horizontal ? GridResizeDirection.Rows : GridResizeDirection.Columns };
    private static T At<T>(T c, int row, int column = 0) where T : Control { Grid.SetRow(c,row); Grid.SetColumn(c,column); return c; }
    internal static void Place(Grid grid, Control control, int row, int col = 0) => grid.Children.Add(At(control,row,col));
}
