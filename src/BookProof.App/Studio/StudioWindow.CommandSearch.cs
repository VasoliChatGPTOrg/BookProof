using Avalonia.Controls;
using Avalonia.Input;
using BookProof.Core;

namespace BookProof.App;

public sealed partial class StudioWindow
{
    internal CommandPaletteWindow? ActiveCommandPalette {get;private set;}
    private sealed record CommandDefinition(string Id,string Title,string Category,string? Shortcut=null);
    private static readonly CommandDefinition[] SearchCommands=[
        new("source-toggle-fold","Toggle current source folding","Source","Ctrl/Cmd+Shift+F"),
        new("source-collapse-folds","Collapse source folds","Source"),new("source-expand-folds","Expand source folds","Source"),
        new("source-match-bracket","Go to matching XML tag or CSS bracket","Source","Ctrl/Cmd+Shift+B"),
        new("source-go-line","Go to source line and column","Source","Ctrl/Cmd+G"),
        new("source-match-tag","Go to matching XML tag","Source","Ctrl/Cmd+Shift+M"),
        new("source-open-reference","Open local source reference","Source","F12"),
        new("source-find","Find in current raw source","Source","Ctrl/Cmd+F"),
        new("source-replace","Replace in current raw source","Source","Ctrl/Cmd+H"),
        new("element-language","Set selected XHTML element language","Language"),new("document-language","Set current HTML document language","Language"),
        new("layout-edit","Load saved Edit workspace layout","Workspace"),new("layout-compare","Load saved Compare workspace layout","Workspace"),new("layout-pdf","Load saved PDF 3-way workspace layout","Workspace"),new("layout-save","Save current workspace layout in this project","Workspace"),new("layout-reset","Reset current workspace layout to defaults","Workspace"),
        new("move-tab-left","Move current document tab left","Documents","Ctrl/Cmd+Shift+PageUp"),new("move-tab-right","Move current document tab right","Documents","Ctrl/Cmd+Shift+PageDown"),
        new("close-document","Close current document tab","Documents","Ctrl/Cmd+W"),
        new("tool-docking","Dock float pin or hide workspace tools","Panels"),
        new("report","Export validation JSON report","Review"),
        new("show-blocking-error","Go to blocking Save or Export error","Validation"),
        new("pdf-night-colors","Toggle PDF night colors (display only)","PDF"),
        new("licenses","Licenses and third-party notices","Help"),
        new("format-source","Format XHTML attributes without changing text","EPUB"),
        new("clean-html","Preview Clean HTML transformations","EPUB"),
        new("source-complete","Complete XHTML names classes IDs links and resources","EPUB","Ctrl/Cmd+Space"),
        new("source-wrap","Wrap source selection in an inline tag","EPUB"),new("source-unwrap","Unwrap containing source inline element","EPUB"),new("source-rename","Rename containing source tag","EPUB"),
        new("verify-pdf","Toggle manual verification of selected change against PDF","Review"),
        new("pdf-reference-region","Set PDF reference rectangle","PDF"),new("pdf-clear-region","Clear PDF reference rectangle","PDF"),
        new("group-changes-file","Toggle Changes grouping by file","Review"),
        new("source-view-preferences","Code and Split preferences","View"),
        new("document-view-preferences","Document view preferences","View"),new("reset-document-view","Reset document paper and zoom","View"),
        new("hide-inspector","Hide Inspector","Panels"),new("balance-source-columns","Balance source columns","Workspace"),new("focus-source-divider","Resize source columns with keyboard","Workspace"),
        new("split-scroll-link","Toggle Code and Design linked scrolling","Synchronization"),
        new("sync-locked","Locked synchronization: follow navigation","Synchronization"),new("sync-manual","Manual synchronization: keep independent positions","Synchronization"),new("sync-now","Sync now from the active source","Synchronization","Ctrl/Cmd+Shift+J"),
        new("sync-books","Sync group: Original + Revision","Synchronization"),new("sync-pdf-original","Sync group: PDF + Original","Synchronization"),new("sync-pdf-revision","Sync group: PDF + Revision","Synchronization"),new("sync-all","Sync group: PDF + Original + Revision","Synchronization"),
        new("open-original","Open original book","File"),new("open-revision","Open revision EPUB","File"),new("open-pdf","Open original PDF","File"),new("open-project","Open project","File"),
        new("save","Save project","File","Ctrl/Cmd+S"),new("export","Export reviewed EPUB","File"),
        new("mode-edit","Edit mode","Workspace"),new("mode-compare","Compare mode","Workspace"),new("two-way","Two-way comparison","Compare"),new("three-way","Three-way PDF comparison","Compare"),
        new("view-code","Code view: HTML XML CSS","View"),new("view-split","Split view: Code and Design","View"),new("view-design","Design view: WYSIWYG","View"),
        new("pages","Pages","View"),new("continuous","Continuous layout","View"),new("current-html","Current HTML file","View"),new("entire-epub","Entire EPUB view","View"),new("ruler","Toggle document ruler","View"),
        new("ignore-whitespace","Toggle ignoring whitespace in comparison","Compare"),new("ignore-soft-hyphens","Toggle ignoring soft hyphens in comparison","Compare"),new("include-hidden","Toggle including hidden text in comparison","Compare"),
        new("compare-main","Compare main text","Compare"),new("compare-notes","Compare footnotes and endnotes","Compare"),new("compare-all","Compare main text and footnotes","Compare"),
        new("previous","Previous change","Review","Alt+Up"),new("next","Next change","Review","Alt+Down"),new("reviewed","Toggle reviewed status","Review"),new("accept","Accept selected change","Review"),new("restore","Restore original text for selected change","Review"),new("apply-next","Apply correction and next","Review"),
        new("undo","Undo active draft or committed transaction","Edit","Ctrl/Cmd+Z"),new("redo","Redo active draft or committed transaction","Edit","Ctrl/Cmd+Shift+Z"),new("apply-drafts","Apply all source drafts","EPUB","Ctrl/Cmd+Enter"),new("discard-draft","Discard active draft","EPUB"),new("validation","Validate committed revision","Review"),
        new("modify-style","Modify named style","Styles"),new("new-style","Create named style","Styles"),new("stylesheet","Open stylesheet source","EPUB"),
        new("focus-changes","Changes panel","Panels"),new("focus-book","Book explorer panel","Panels"),new("refresh-outline","Refresh Book outline","Panels","F5 in Book"),new("focus-inspector","Inspector panel","Panels"),new("focus-correction","Correction panel","Panels"),new("focus-validation","Validation panel","Panels"),new("focus-find","Find in EPUB panel","Panels","Ctrl/Cmd+F"),new("focus-pdf-alignment","PDF alignment panel","Panels"),new("auto-panels","Automatic panel layout","Panels"),
        new("theme-light","Light theme","Appearance"),new("theme-dark","Dark theme","Appearance"),new("theme-system","System theme","Appearance"),new("paper-theme","Toggle dark document paper","Appearance"),new("collapse-ribbon","Collapse or expand ribbon","View","Ctrl/Cmd+F1"),
        new("pdf-previous","Previous PDF page","PDF"),new("pdf-next","Next PDF page","PDF"),new("pdf-fit","Fit PDF width","PDF"),new("pdf-fit-page","Fit PDF page","PDF"),new("pdf-zoom-in","Zoom in PDF","PDF"),new("pdf-zoom-out","Zoom out PDF","PDF"),new("pdf-retry","Render this PDF page again","PDF"),new("set-anchor","Calibrate PDF page anchor","PDF"),new("remove-anchor","Remove PDF page anchor","PDF"),new("reset-anchors","Reset PDF page anchors","PDF")
    ];

    internal IReadOnlyList<CommandMatch> SearchCommandsFor(string query)
    {
        var definitions=SearchCommands.Concat(ToolDockCommandDefinitions());
        if(Session.Project.After is {} book)definitions=definitions.Concat(BookStyles.Catalog(book).Select(s=>new CommandDefinition("select-style:"+s.Id,"Apply style: "+s.Name,"Styles")));
        var terms=query.Split(' ',StringSplitOptions.RemoveEmptyEntries|StringSplitOptions.TrimEntries);
        static string Compact(string value)=>new(value.Where(char.IsLetterOrDigit).ToArray());
        return definitions.Where(d=>terms.All(t=>(d.Title+" "+d.Category+" "+d.Id).Contains(t,StringComparison.OrdinalIgnoreCase)||Compact(d.Title+d.Id).Contains(Compact(t),StringComparison.OrdinalIgnoreCase)))
            .OrderByDescending(d=>d.Title.StartsWith(query,StringComparison.OrdinalIgnoreCase)).ThenBy(d=>d.Category,StringComparer.Ordinal).ThenBy(d=>d.Title,StringComparer.Ordinal)
            .Take(60).Select(d=>new CommandMatch(d.Id,d.Title,d.Category,d.Shortcut,CommandUnavailable(d.Id))).ToArray();
    }

    private string? CommandUnavailable(string id)
    {
        var after=Session.Project.After;var both=after!=null&&Session.Project.Before!=null;
        var book=Session.BookFor(State.ActiveSide);var content=book?.AllDocuments.Any(d=>d.Path==State.ActivePath)==true;
        var active=Session.Buffers.FirstOrDefault(b=>b.Side==State.ActiveSide&&b.Path==State.ActivePath);
        if(FileWriteInProgress)return "Wait for the current file write to finish.";
        if(id is "source-toggle-fold" or "source-collapse-folds" or "source-expand-folds")return SourceFoldingUnavailable();
        if(id is "source-match-bracket" or "source-go-line" or "source-match-tag" or "source-open-reference" or "source-find" or "source-replace")return SourceNavigationUnavailable(id);
        if(id is "language" or "element-language" or "document-language")return LanguageUnavailable(id!="element-language");
        if(id.StartsWith("tool:",StringComparison.Ordinal))return ToolDock==null||_closingDocument?"Wait for the current tool or document operation.":null;
        if(id.StartsWith("layout-",StringComparison.Ordinal))return WorkspaceLayoutUnavailable(id);
        if(id=="show-blocking-error")return BlockingFileIssue()==null?"No blocking source or validation error is available.":null;
        if(id is "move-tab-left" or "move-tab-right")return _pdfFocused||State.ActivePath==null?"Select an open book document to reorder.":null;
        if(id=="close-document")return _pdfFocused||State.ActivePath==null?"Select an open book document to close.":null;
        if(id=="report")return ReportUnavailable();
        if(id=="verify-pdf")return PdfVerificationUnavailable();
        if(id is "format-source" or "clean-html")return _pdfFocused||State.ActiveSide!=BookSide.Revision||!content?"Select a writable revision XHTML resource first.":active?.Error!=null?"Fix the invalid source draft before transforming it.":null;
        if(id=="source-complete")return _pdfFocused||State.ActiveSide!=BookSide.Revision||!content||State.Editor==EditorView.Design||!CodeEditors.ContainsKey("Revision:"+State.ActivePath)?"Select writable revision XHTML in Code or Split first.":null;
        if(id is "source-wrap" or "source-unwrap" or "source-rename")return _pdfFocused||State.ActiveSide!=BookSide.Revision||!content||State.Editor==EditorView.Design||!CodeEditors.ContainsKey("Revision:"+State.ActivePath)?"Select writable revision XHTML in Code or Split first.":active?.Error!=null?"Fix the invalid source draft before changing structure.":null;
        if(id=="sync-now")return SyncUnavailable();
        if(id is "balance-source-columns" or "focus-source-divider")return ActiveSourceColumns==null?"Show at least two source columns first.":null;
        if(id=="split-scroll-link")return SplitScrollingUnavailable();
        if(id is "save" or "export")return FileCommandUnavailable(id);
        if(id.StartsWith("select-style:",StringComparison.Ordinal))return CanApplyNamedStyle()?null:"Select a writable revision paragraph first.";
        if(id is "set-anchor" or "remove-anchor" or "reset-anchors")return PdfAnchorUnavailable(id);
        if(id is "pdf-reference-region" or "pdf-clear-region")return PdfRegionUnavailable();
        if(id.StartsWith("pdf-",StringComparison.Ordinal))return Session.Project.PdfBytes==null?"Open an original PDF first.":null;
        return id switch {
            "export" or "modify-style" or "new-style" or "mode-edit"=>after==null?"Open a revision EPUB first.":null,
            "stylesheet"=>after?.Resources.Keys.Any(p=>p.EndsWith(".css",StringComparison.OrdinalIgnoreCase))!=true?"This revision has no stylesheet resource.":null,
            "compare-main" or "compare-notes" or "compare-all" or "ignore-whitespace" or "ignore-soft-hyphens" or "include-hidden"=>!both?"Open an original and revision to compare content.":null,
            "previous" or "next"=>this.FindControl<ListBox>("StudioChanges")!.ItemCount==0?"No changes match the current filters.":null,
            "accept" or "restore" or "apply-next" or "reviewed"=>_liveChange==null?"Select a visible change first.":null,
            "view-code" or "continuous" or "current-html" or "entire-epub"=>_pdfFocused||book==null?"Select a book source first.":null,
            "source-view-preferences"=>_pdfFocused||book==null||!WorkspaceState.IsTextResource(book,State.ActivePath)?"Select a textual book resource first.":null,
            "document-view-preferences" or "reset-document-view"=>_pdfFocused||!content?"Select an HTML/XHTML book source first.":null,
            "view-split" or "view-design"=>_pdfFocused||!content?"Select an HTML/XHTML book document first.":null,
            "pages" or "ruler"=>_pdfFocused||!content||State.Editor==EditorView.Code?"Use Design or Split in a book source.":null,
            "undo"=>active?.CanUndo==true&&!_pdfFocused?null:!Session.CanUndo||Session.HasDrafts?"No active draft edit to undo; apply/discard drafts before undoing a committed transaction.":null,
            "redo"=>active?.CanRedo==true&&!_pdfFocused?null:!Session.CanRedo||Session.HasDrafts?"No active draft edit to redo; apply/discard drafts before redoing a committed transaction.":null,
            "apply-drafts"=>!Session.HasDrafts?"There are no modified drafts.":null,
            "discard-draft"=>active?.Modified!=true?"The active resource has no draft to discard.":null,
            _=>null
        };
    }

    private void AttachCommandSearch()
    {
        AddHandler(KeyDownEvent,async(_,e)=>
        {
            var modifier=e.KeyModifiers.HasFlag(KeyModifiers.Control)||e.KeyModifiers.HasFlag(KeyModifiers.Meta);
            if(!modifier||!(e.Key==Key.P&&e.KeyModifiers.HasFlag(KeyModifiers.Shift)||e.Key==Key.Q&&!OperatingSystem.IsMacOS()))return;
            e.Handled=true;await ExecuteAsync("command-search");
        },Avalonia.Interactivity.RoutingStrategies.Tunnel,true);
    }

    private async Task ShowCommandSearchAsync()
    {
        if(_executing||ActiveCommandPalette!=null)return;
        string? command;
        try
        {
            ActiveCommandPalette=new CommandPaletteWindow(SearchCommandsFor);
            command=await ActiveCommandPalette.ShowDialog<string?>(this);
        }
        finally {ActiveCommandPalette=null;}
        if(command==null||_closed)return;
        var reason=CommandUnavailable(command);if(reason!=null){GlobalStatus.Text=reason;return;}
        await ExecuteAsync(command);
        if((command is "view-code" or "view-split")&&State.ActivePath is {} path&&CodeEditors.TryGetValue(State.ActiveSide+":"+path,out var editor))editor.TextArea.Focus();
    }

    private async Task FocusToolAsync(string id)
    {
        if(ToolDock!=null)
        {
            if(id=="focus-correction"&&State.Mode!=WorkMode.Compare){SetWorkMode(WorkMode.Compare);await RefreshLiveAsync();}
            var pane=id["focus-".Length..];SelectToolPane(pane);if(pane=="find"){EnsureFindPaneSpace();this.FindControl<TextBox>("StudioFind")!.Focus();}if(pane=="pdf-alignment")EnsurePdfAlignmentSpace();GlobalStatus.Text="Opened "+pane;return;
        }
        TabControl tabs;
        if(id is "focus-changes" or "focus-book")
        {State.NavigatorPinned=true;ApplyResponsiveWorkspace();tabs=this.FindControl<TabControl>("StudioNavigator")!;tabs.SelectedIndex=id=="focus-book"?1:0;}
        else if(id=="focus-inspector")
        {State.InspectorHidden=false;State.InspectorPinned=true;ApplyResponsiveWorkspace();tabs=this.FindControl<TabControl>("StudioInspectorTabs")!;}
        else
        {
            if(id=="focus-correction"&&State.Mode!=WorkMode.Compare){SetWorkMode(WorkMode.Compare);await RefreshLiveAsync();}
            ShowBottomTools();tabs=this.FindControl<TabControl>("StudioToolTabs")!;
            tabs.SelectedIndex=id switch {"focus-correction"=>0,"focus-validation"=>1,"focus-find"=>2,_=>3};
        }
        (tabs.SelectedItem as Control)?.Focus();
        if(id=="focus-find"){EnsureFindPaneSpace();this.FindControl<TextBox>("StudioFind")!.Focus();}
        if(id=="focus-pdf-alignment")EnsurePdfAlignmentSpace();
        GlobalStatus.Text="Opened "+(tabs.SelectedItem as TabItem)?.Header;
    }
}
