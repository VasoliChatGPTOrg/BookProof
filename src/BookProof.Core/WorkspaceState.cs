namespace BookProof.Core;

public enum WorkMode { Edit, Compare }
public enum EditorView { Code, Split, Design }
public enum DocumentFlow { Pages, Continuous }
public enum BookViewScope { CurrentHtml, EntireEpub }
public enum BookSide { Original, Revision }

/// <summary>A source location, independent of renderer coordinates or wrapped lines.</summary>
public sealed record DocumentLocation(BookSide Side, string Path, string? ElementId = null, int TextOffset = 0)
{
    public int? SourceOffset { get; init; }
}

public sealed class DocumentViewState
{
    public EditorView? Editor { get; set; }
    public int SelectionStart { get; set; }
    public int SelectionEnd { get; set; }
    public double SourceFontSize { get; set; } = 13;
    public double Zoom { get; set; } = 1;
    public double SplitRatio {get;set;}=.5;
    public DocumentLocation? Position { get; set; }
}

/// <summary>Independent axes: changing a renderer must not change mode, scope or content.</summary>
public sealed partial class WorkspaceState
{
    public const int CurrentVersion=1;
    public int Version { get; set; }=CurrentVersion;
    public WorkMode Mode { get; set; } = WorkMode.Compare;
    public EditorView Editor { get; set; } = EditorView.Design;
    public DocumentFlow Flow { get; set; } = DocumentFlow.Pages;
    public BookViewScope Scope { get; set; } = BookViewScope.CurrentHtml;
    public BookSide ActiveSide { get; set; } = BookSide.Revision;
    public string? ActivePath { get; set; }
    public bool ThreeWay { get; set; }
    public bool SyncScrolling { get; set; } = true;
    public bool FollowPdf { get; set; } = true;
    public bool ShowRuler { get; set; }
    public bool DarkPaper { get; set; }
    public bool RibbonCollapsed { get; set; }
    public int RibbonTab { get; set; }=3;
    public bool PdfFocused { get; set; }
    public bool InspectorPinned {get;set;}
    public bool NavigatorPinned {get;set;}
    public Dictionary<BookSide,string> ActiveResources { get; set; }=[];
    public Dictionary<string, DocumentViewState> Documents { get; set; } = new(StringComparer.Ordinal);
    public DocumentViewState ViewFor(BookSide side, string path)
    {
        var key = $"{side}:{path}";
        if (!Documents.TryGetValue(key, out var view)) Documents[key] = view = new();
        return view;
    }
    public static WorkspaceState ForPreview(string screen) => new()
    {
        Mode = screen is "edit" or "split" ? WorkMode.Edit : WorkMode.Compare,
        Editor = screen switch { "split" => EditorView.Split, "code" => EditorView.Code, _ => EditorView.Design },
        Flow = screen is "edit" or "code" or "pdf" ? DocumentFlow.Continuous : DocumentFlow.Pages,
        Scope = screen is "edit" or "code" or "pdf" ? BookViewScope.EntireEpub : BookViewScope.CurrentHtml,
        ThreeWay = screen == "pdf",
        RibbonTab=screen is "edit" or "split"?1:3
    };
}
