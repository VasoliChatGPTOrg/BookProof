using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Platform.Storage;
using Avalonia.VisualTree;
using BookProof.Core;

namespace BookProof.App;

public sealed partial class StudioWindow
{
    private bool _executing;
    private bool _liveClosingApproved,_confirmingClose;
    internal Func<Task<string>>? ConfirmChoiceOverride;
    internal Task StartupTask=Task.CompletedTask;
    internal void CloseTestSession(){_liveClosingApproved=true;Close();}

    private string? _liveProjectPath;
    private void AttachActions()
    {
        Session = new EditingSession(workspace:State);
        ObserveFileSession();
        StudioAppearance.Load();UpdateAppearanceStatus();
        foreach (var (id, controls) in Commands)
            foreach (var control in controls)
            {
                if (control is Button button) button.Click += async (_, _) => await ExecuteAsync(id);
                else if (control is MenuItem menu) menu.Click += async (_, _) => await ExecuteAsync(id);
            }
        _actionsAttached=true;
        AttachStyleActions();
        AttachFindActions();
        AttachZoomActions();
        AttachPdfAlignmentActions();
        AttachCommandSearch();AttachDocumentTabActions();
        AttachRibbonActions();
        DocumentTabs.SelectionChanged += async (_, _) =>
        {
            if(_rendering || DocumentTabs.SelectedItem is not TabItem {Tag:DocumentLocation location})return;
            if(location.Side==State.ActiveSide&&location.Path==State.ActivePath)return;
            ActivateBookSource(location.Side,location.Path);await RefreshLiveAsync();
        };
        this.FindControl<TreeView>("StudioBookTree")!.SelectionChanged += async (_, _) =>
        {
            if(!_rendering&&this.FindControl<TreeView>("StudioBookTree")!.SelectedItem is TreeViewItem {Tag:ExplorerResource resource})
            {ShowResourceInspection(resource);return;}
            if(_rendering)return;
            try
            {
                await OpenExplorerLocationAsync((this.FindControl<TreeView>("StudioBookTree")!.SelectedItem as TreeViewItem)?.Tag);
            }
            catch(Exception ex){GlobalStatus.Text="Could not open resource: "+ex.Message;}
        };
        this.FindControl<ListBox>("StudioChanges")!.SelectionChanged+=(_,_)=>
        {
            if(_rendering)return;
            _liveChange=this.FindControl<ListBox>("StudioChanges")!.SelectedItem as TextChange;
            UpdateLiveCorrection();QueueSelectedChange();
        };
        this.FindControl<TextBox>("StudioChangeSearch")!.TextChanged+=(_,_)=>{if(!_rendering)FilterLiveChanges();};
        this.FindControl<ComboBox>("StudioReviewFilter")!.SelectionChanged+=(_,_)=>{if(!_rendering)FilterLiveChanges();};
        this.FindControl<NumericUpDown>("StudioPdfAlignmentPage")!.ValueChanged+=async(_,_)=>
        {
            if(_settingPdfAlignment||_livePdfCount==0)return;
            var page=Math.Clamp((int)(this.FindControl<NumericUpDown>("StudioPdfAlignmentPage")!.Value??1),1,_livePdfCount);
            if(page==Session.Project.PdfPage)return;Session.Project.PdfPage=page;Session.Touch();
            try{await RenderLivePdfAsync();}catch(Exception ex){GlobalStatus.Text=ex.Message;}
        };
        this.FindControl<NumericUpDown>("StudioPdfOffset")!.ValueChanged+=async(_,_)=>
        {
            if(_settingPdfAlignment)return;
            var offset=(int)(this.FindControl<NumericUpDown>("StudioPdfOffset")!.Value??0);
            if(offset==Session.Project.PageMapping.Offset)return;CancelSynchronization();Session.Project.PageMapping.Offset=offset;Session.Touch();SaveLabel.Text="● Unsaved";await FollowLivePdfAsync();
        };
        this.FindControl<CheckBox>("StudioPdfFollow")!.IsCheckedChanged+=(_,_)=>
        {
            if(_settingPdfAlignment)return;
            State.FollowPdf=this.FindControl<CheckBox>("StudioPdfFollow")!.IsChecked==true;
            if(!State.FollowPdf)SelectSyncGroup(SyncPanes.Books);
            else SelectSyncGroup(State.EffectiveSyncGroup|SyncPanes.Pdf);
        };
        AddHandler(KeyDownEvent,async(_,e)=>
        {
            if(e.KeyModifiers!=KeyModifiers.Alt||e.Key is not (Key.Down or Key.Up))return;
            if(e.Source is Control origin&&(origin is ComboBox||origin.GetVisualAncestors().OfType<ComboBox>().Any()))return;
            e.Handled=true;ChangeShortcutTask=ExecuteAsync(e.Key==Key.Down?"next":"previous");await ChangeShortcutTask;
        },Avalonia.Interactivity.RoutingStrategies.Tunnel,true);
        KeyDown += async (_, e) =>
        {
            if(e.Key==Key.F5&&this.FindControl<TreeView>("StudioBookTree")!.IsKeyboardFocusWithin){e.Handled=true;await ExecuteAsync("refresh-outline");return;}
            if((e.KeyModifiers.HasFlag(KeyModifiers.Control)||e.KeyModifiers.HasFlag(KeyModifiers.Meta))&&e.KeyModifiers.HasFlag(KeyModifiers.Shift)&&e.Key==Key.J){e.Handled=true;await ExecuteAsync("sync-now");return;}
            var command = !e.KeyModifiers.HasFlag(KeyModifiers.Alt)&&(e.KeyModifiers.HasFlag(KeyModifiers.Control)||e.KeyModifiers.HasFlag(KeyModifiers.Meta));
            string? id=command?e.Key switch {Key.S=>"save",Key.Enter=>"apply-drafts",Key.Z=>e.KeyModifiers.HasFlag(KeyModifiers.Shift)?"redo":"undo",Key.Y=>"redo",Key.F=>"find",_=>null}:null;
            if(id!=null){e.Handled=true;await ExecuteAsync(id);}
        };
        Closing+=async(_,e)=>
        {
            if(FileWriteInProgress){e.Cancel=true;_closeAfterWrite=true;GlobalStatus.Text="Finishing the file write before closing…";return;}
            if(_liveClosingApproved||(!Session.Dirty&&!Session.HasDrafts))return;
            e.Cancel=true;if(_confirmingClose)return;_confirmingClose=true;
            try
            {
                if(await ConfirmLiveReplacementAsync()){_liveClosingApproved=true;Avalonia.Threading.Dispatcher.UIThread.Post(Close);}
            }
            catch(Exception ex){GlobalStatus.Text=ex.Message;}
            finally{_confirmingClose=false;}
        };
        Closed+=(_,_)=>{_closed=true;CancelSourceNavigation();CancelFind();DisposeSynchronization();if(_observedSession!=null)_observedSession.Changed-=OnFileSessionChanged;CleanupLiveViews();DisposeLivePdf();};
        InitializeToolDocking();
        _ = RefreshLiveAsync();
    }

    internal async Task ExecuteAsync(string id)
    {
        if(FileWriteInProgress){GlobalStatus.Text="A file write is in progress. New edits remain unsaved.";return;}
        if(id=="command-search"){await ShowCommandSearchAsync();return;}
        if((id is "save" or "export")&&FileCommandUnavailable(id) is {} unavailable)
        {if(BlockingFileIssue()!=null)await ShowFileBlockAsync(unavailable);else GlobalStatus.Text=unavailable;return;}
        if(id=="show-blocking-error")
        {if(BlockingFileIssue() is {} block)await ShowFileBlockAsync(block);else GlobalStatus.Text="No blocking source or validation error is available.";return;}
        if(_executing)return;
        _executing=true;
        try
        {
            if(_pdfFocused&&id is "view-code" or "view-split" or "view-design" or "pages" or "continuous" or "current-html" or "entire-epub" or "ruler")
            {GlobalStatus.Text="Select an EPUB source to change its editor or document presentation. PDF has its own page controls.";return;}
            if(id.StartsWith("tool:",StringComparison.Ordinal))
            {
                var parts=id.Split(':',3);if(parts.Length==3&&ToolDock?.PaneIds.Contains(parts[2])==true)await ChangeToolDockAsync(parts[1],parts[2]);return;
            }
            switch(id)
            {
                case "language":var languages=Commands["language"].OfType<Button>().Single();languages.ContextMenu!.Open(languages);break;
                case "element-language":case "document-language":LanguageTask=EditLanguageAsync(id=="document-language");await LanguageTask;break;
                case "layout-edit":case "layout-compare":case "layout-pdf":case "layout-save":case "layout-reset":await ChangeWorkspaceLayoutAsync(id);break;
                case "licenses":await ShowLicensesAsync();break;
                case "modify-style":case "new-style":await EditNamedStyleAsync(id=="new-style");break;
                case "group-changes-file":State.GroupChangesByFile=!State.GroupChangesByFile;FilterLiveChanges();break;
                case "ignore-whitespace":case "ignore-soft-hyphens":case "include-hidden":await ToggleComparisonOptionAsync(id);break;
                case "compare-main":await SetComparisonContentAsync(TextScope.MainText);break;
                case "compare-notes":await SetComparisonContentAsync(TextScope.Footnotes);break;
                case "compare-all":await SetComparisonContentAsync(TextScope.All);break;
                case "theme-light":case "theme-dark":case "theme-system":
                    var theme=id=="theme-light"?AppearancePreference.Light:id=="theme-dark"?AppearancePreference.Dark:AppearancePreference.System;
                    StudioAppearance.Apply(theme);UpdateAppearanceStatus();GlobalStatus.Text=$"Appearance: {theme} · local processing";return;
                case "paper-theme":State.DarkPaper=!State.DarkPaper;await RefreshLiveAsync();GlobalStatus.Text=State.DarkPaper?"Dark document paper":"Light document paper";break;
                case "open-original":case "open-revision":
                    var side=id=="open-original"?BookSide.Original:BookSide.Revision;
                    var input=await PickLiveAsync(side+" book",side==BookSide.Original?["*.epub","*.html","*.xhtml"]:["*.epub"]);
                    if(input!=null)await OpenBookFromPathAsync(side,input);break;
                case "open-pdf":
                    var pdfPath=await PickLiveAsync("Original PDF",["*.pdf"]);if(pdfPath==null)return;
                    await OpenPdfFromPathAsync(pdfPath);break;
                case "three-way":State.ThreeWay=true;SetWorkMode(WorkMode.Compare);await RefreshLiveAsync();break;
                case "two-way":State.ThreeWay=false;await RefreshLiveAsync();break;
                case "pdf-previous":await MoveLivePdfAsync(-1);break;
                case "pdf-next":await MoveLivePdfAsync(1);break;
                case "verify-pdf":TogglePdfVerification();UpdateSelectedChangeDetails();break;
                case "pdf-reference-region":await EditPdfRegionAsync(false);break;
                case "pdf-clear-region":await EditPdfRegionAsync(true);break;
                case "pdf-retry":await RenderLivePdfAsync();break;
                case "pdf-night-colors":await TogglePdfNightColorsAsync();break;
                case "pdf-fit":_pdfFitPage=false;_pdfFitWidth=true;ApplyLivePdfZoom();break;
                case "pdf-fit-page":_pdfFitPage=true;_pdfFitWidth=false;ApplyLivePdfZoom();break;
                case "pdf-zoom-in":case "pdf-zoom-out":
                    _pdfFitPage=false;_pdfFitWidth=false;_livePdfZoom=Math.Clamp(_livePdfZoom+(id=="pdf-zoom-in" ? .25 : -.25),.1,4);ApplyLivePdfZoom();break;
                case "set-anchor":case "remove-anchor":
                    if(PdfAnchorUnavailable(id) is {} anchorReason){GlobalStatus.Text=anchorReason;return;}
                    CancelSynchronization();
                    var marker=SelectedLiveSourceMarker();
                    if(id=="remove-anchor"&&_pdfSelectedAnchor is {} selectedAnchor)
                    {Session.Project.PageMapping.Anchors.Remove(selectedAnchor);_pdfSelectedAnchor=null;Session.Touch();SaveLabel.Text="● Unsaved";await FollowLivePdfAsync();break;}
                    if(marker==null||Session.Project.PdfBytes==null){GlobalStatus.Text="Select an original page marker or a change with a known source page first.";return;}
                    if(id=="set-anchor")Session.Project.PageMapping.Calibrate(marker,Session.Project.PdfPage);
                    else Session.Project.PageMapping.Anchors.RemoveAll(a=>a.MarkerKey==marker.Key);
                    Session.Touch();SaveLabel.Text="● Unsaved";await FollowLivePdfAsync();break;
                case "reset-anchors":CancelSynchronization();Session.Project.PageMapping.Anchors.Clear();Session.Touch();SaveLabel.Text="● Unsaved";await FollowLivePdfAsync();break;
                case "mode-edit": SetWorkMode(WorkMode.Edit);await RefreshLiveAsync();break;
                case "mode-compare": SetWorkMode(WorkMode.Compare);await RefreshLiveAsync();break;
                case "view-code": await SetActiveEditorAsync(EditorView.Code);break;
                case "view-split": await SetActiveEditorAsync(EditorView.Split);break;
                case "view-design": await SetActiveEditorAsync(EditorView.Design);break;
                case "format-source":await FormatSourceAsync();break;
                case "clean-html":await CleanSourceAsync();break;
                case "source-toggle-fold":case "source-collapse-folds":case "source-expand-folds":ChangeSourceFolding(id);break;
                case "source-go-line":case "source-match-bracket":case "source-match-tag":case "source-open-reference":SourceNavigationTask=NavigateSourceAsync(id);await SourceNavigationTask;break;
                case "source-find":await FindSourceAsync(false);break;
                case "source-replace":await FindSourceAsync(true);break;
                case "source-complete":await CompleteSourceAsync();break;
                case "source-wrap":case "source-unwrap":case "source-rename":await EditSourceStructureAsync(id);break;
                case "source-view-preferences":await EditSourceViewAsync();break;
                case "document-view-preferences":await EditPresentationAsync(false);break;
                case "reset-document-view":await EditPresentationAsync(true);break;
                case "pages":
                    if(State.Editor==EditorView.Code){GlobalStatus.Text="Pages are available in Design or Split view. Code uses continuous source lines.";return;}
                    State.Flow=DocumentFlow.Pages;await RefreshLiveAsync();break;
                case "continuous":State.Flow=DocumentFlow.Continuous;await RefreshLiveAsync();break;
                case "ruler":
                    if(State.Editor==EditorView.Code){GlobalStatus.Text="The ruler is available in Design or Split.";return;}
                    State.ShowRuler=!State.ShowRuler;await RefreshLiveAsync();break;
                case "current-html":await SetBookScopeAsync(BookViewScope.CurrentHtml);break;
                case "entire-epub":await SetBookScopeAsync(BookViewScope.EntireEpub);break;
                case "apply-drafts":await Session.ApplyDraftsAsync();await RefreshLiveAsync();break;
                case "discard-draft":
                    var current=Session.Buffers.FirstOrDefault(b=>b.Side==State.ActiveSide&&b.Path==State.ActivePath);current?.Discard();await RefreshLiveAsync();break;
                case "undo":await UndoOrRedoAsync(false);break;
                case "redo":await UndoOrRedoAsync(true);break;
                case "move-tab-left":case "move-tab-right":if(!_pdfFocused&&State.ActivePath is {} moving)await MoveDocumentTabAsync(new(State.ActiveSide,moving),id=="move-tab-left"?-1:1);break;
                case "close-document":if(!_pdfFocused&&State.ActivePath is {} closing)await CloseDocumentTabAsync(new(State.ActiveSide,closing));else GlobalStatus.Text="Select an open book document to close.";break;
                case "save":await SaveLiveAsync();break;
                case "export":await ExportLiveAsync();break;
                case "open-project":
                    var path=await PickLiveAsync("Open project",["*.bookproof"]);if(path==null)return;
                    await LoadProjectLiveAsync(path,confirmReplacement:true);break;
                case "stylesheet":
                    var css=Session.Project.After?.Resources.Keys.FirstOrDefault(p=>p.EndsWith(".css",StringComparison.OrdinalIgnoreCase));
                    if(css!=null){State.ActiveSide=BookSide.Revision;State.ActivePath=css;State.Scope=BookViewScope.CurrentHtml;State.ViewFor(BookSide.Revision,css).Editor=EditorView.Code;State.Editor=EditorView.Code;await RefreshLiveAsync();}
                    break;
                case "previous":await MoveLiveChangeAsync(-1);break;
                case "next":await MoveLiveChangeAsync(1);break;
                case "accept":case "reviewed":
                    if(_liveChange!=null){Session.MarkReviewed(_liveChange,id=="accept"||!Session.Project.Reviewed.Contains(_liveChange.Fingerprint));FilterLiveChanges();UpdateLiveCorrection();SaveLabel.Text="● Unsaved";}
                    break;
                case "restore":case "apply-next":
                    if(_liveChange==null||_liveComparison==null)return;
                    var replacement=id=="restore"?_liveChange.BeforeText:this.FindControl<TextBox>("StudioAfterChange")!.Text??"";
                    var originalAnchor=_liveChange.BeforeStart;
                    await Session.ReplaceChangeAsync(_liveComparison,_liveChange,replacement);await RefreshLiveAsync();
                    if(_liveChange==null)
                    {
                        var queue=this.FindControl<ListBox>("StudioChanges")!;var items=queue.Items.OfType<TextChange>().ToArray();
                        queue.SelectedItem=items.Where(c=>c.BeforeStart>=originalAnchor).OrderBy(c=>c.BeforeStart).FirstOrDefault()??items.LastOrDefault();
                        await SelectedChangeTask;
                    }
                    break;
                case "find":await FocusToolAsync("focus-find");break;
                case "find-run":QueueFind(true);await FindTask;break;
                case "find-next":await MoveFindAsync(1);break;
                case "find-previous":await MoveFindAsync(-1);break;
                case "find-selected":await NavigateFindResultAsync();break;
                case "replace":await PreviewFindReplacementAsync(false);break;
                case "replace-all":await PreviewFindReplacementAsync(true);break;
                case "undo-replacement":await UndoFindReplacementAsync();break;
                case "report":await ExportValidationReportAsync();break;
                case "validation":CaptureValidation();UpdateFileCommands();await FocusToolAsync("focus-validation");break;
                case "sync":var sync=Commands["sync"].OfType<Button>().Single(b=>b.ContextMenu!=null);sync.ContextMenu!.Open(sync);break;
                case "sync-books":case "sync-pdf-original":case "sync-pdf-revision":case "sync-all":SelectSyncGroup(SyncGroups.Single(g=>g.Id==id).Group);break;
                case "sync-locked":SetSyncMode(SynchronizationMode.Locked);break;
                case "sync-manual":SetSyncMode(SynchronizationMode.Manual);break;
                case "sync-now":await StartSynchronization(true);break;
                case "split-scroll-link":ToggleSplitScrolling();break;
                case "collapse-ribbon":SetRibbonCollapsed(!State.RibbonCollapsed);break;
                case "auto-panels":RestoreAutomaticPanels();break;
                case "tool-docking":OpenToolDockOptions();break;
                case "hide-inspector":if(ToolDock!=null)await ChangeToolDockAsync("hide","inspector");else HideInspector();break;
                case "balance-source-columns":BalanceSourceColumns();break;
                case "focus-source-divider":FocusSourceDivider();break;
                case "refresh-outline":RefreshBookOutline();GlobalStatus.Text="Book outline refreshed from current drafts";break;
                case "zoom-active":await SetActiveZoomAsync(ZoomSlider.Value/100);break;
                case "zoom-reset":await SetActiveZoomAsync(1);break;
                default:
                    if(id.StartsWith("select-style:",StringComparison.Ordinal))await ApplySelectedStyleAsync(id[13..]);
                    else if(id.StartsWith("focus-",StringComparison.Ordinal))await FocusToolAsync(id);
                    break;
            }
        }
        catch(Exception ex){GlobalStatus.Text=ex.Message;}
        finally{_executing=false;}
    }

    private async Task SetActiveEditorAsync(EditorView editor)
    {
        if(State.ActivePath==null)return;
        if(editor!=EditorView.Code&&Session.BookFor(State.ActiveSide)?.AllDocuments.Any(d=>d.Path==State.ActivePath)!=true)
        {GlobalStatus.Text="Design and Split are available for HTML/XHTML documents. This resource uses Code.";return;}
        CaptureWorkspaceReading();var view=State.ViewFor(State.ActiveSide,State.ActivePath);view.Editor=editor;
        if(editor!=EditorView.Split)view.ActiveSubview=editor;
        State.Editor=editor;
        _focusRestoredDocument=true;await RefreshLiveAsync(false);
    }

    private async Task<string?> PickLiveAsync(string title,string[] patterns)
    {
        if(OpenPathOverride!=null)return await OpenPathOverride(title,patterns);
        var picked=await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions{Title=title,AllowMultiple=false,FileTypeFilter=[new FilePickerFileType(title){Patterns=patterns}]});
        return picked.FirstOrDefault()?.TryGetLocalPath();
    }
    private async Task<string?> SaveLivePathAsync(string name,string pattern)
        =>SavePathOverride!=null?await SavePathOverride(name,pattern):(await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions{SuggestedFileName=name,ShowOverwritePrompt=true,FileTypeChoices=[new FilePickerFileType(pattern){Patterns=[pattern]}]}))?.TryGetLocalPath();
    private async Task SaveLiveAsync()
    {
        var session=Session;var path=_liveProjectPath??await SaveLivePathAsync(Session.Project.RequiresCompatibilityCopy?"review-compatibility-copy.bookproof":"review.bookproof","*.bookproof");if(path==null||!ReplacementSessionCurrent(session))return;
        await SaveProjectToAsync(path);
    }
    private async Task ExportLiveAsync()
    {
        var book=Session.Project.After;if(book==null)return;
        var path=await SaveLivePathAsync(System.IO.Path.GetFileNameWithoutExtension(book.Name)+".reviewed.epub","*.epub");if(path==null)return;
        await ExportRevisionToAsync(path);
    }
    internal async Task LoadDemoLiveAsync()
    {
        await LoadBookAsync(BookSide.Original,await Book.LoadBytesAsync("original.html",BundledAssets.Sample("original.html")));
        await LoadBookAsync(BookSide.Revision,await Book.LoadBytesAsync("revision.epub",BundledAssets.Sample("revision.epub")));
        await LoadLivePdfAsync(BundledAssets.Sample("source.pdf"),"source.pdf",markDirty:false);
        Session.MarkSaved();await RefreshLiveAsync();SaveLabel.Text="Demo";GlobalStatus.Text="Demo loaded · local processing";
        Ribbon.SelectedIndex=3;
    }
    private async Task<bool> ConfirmLiveReplacementAsync()
    {
        if(_closed||FileWriteInProgress)return false;var session=Session;var version=session.ChangeVersion;
        if(!session.Dirty&&!session.HasDrafts)return true;
        var result=ConfirmChoiceOverride!=null?await ConfirmChoiceOverride():await ShowUnsavedDialogAsync();
        if(!ReplacementSessionCurrent(session)||session.ChangeVersion!=version){GlobalStatus.Text="Project changed while the confirmation was open. Repeat the operation.";return false;}
        if(result=="save"){await SaveLiveAsync();return ReplacementSessionCurrent(session)&&!session.Dirty&&!session.HasDrafts;}
        if(result!="discard")return false;
        foreach(var buffer in session.Buffers.Where(b=>b.Modified))buffer.Discard();
        session.MarkSaved();return true;
    }
    private async Task<string?> ShowUnsavedDialogAsync()
    {
        var dialog=new Window{Name="StudioUnsavedDialog",Classes={"studio"},Title="Unsaved project",Width=460,SizeToContent=SizeToContent.Height,WindowStartupLocation=WindowStartupLocation.CenterOwner};
        var panel=new StackPanel{Margin=new Thickness(20),Spacing=16,Children={new TextBlock {Text="Save the current project before continuing? Save includes all source drafts. Discard discards all unapplied source drafts across open and inactive files. Cancel keeps the current session.",TextWrapping=Avalonia.Media.TextWrapping.Wrap}}};
        var choices=Row();
        foreach(var (label,value) in new[]{("Save","save"),("Discard","discard"),("Cancel","cancel")}){var b=new Button{Content=label};b.Click+=(_,_)=>dialog.Close(value);choices.Children.Add(b);}
        panel.Children.Add(choices);dialog.Content=panel;return await dialog.ShowDialog<string>(this);
    }
}
