using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using BookProof.Core;
using SkiaSharp;

namespace BookProof.App;

public partial class MainWindow : Window
{
    private ReviewProject _project = new();
    private Comparison? _comparison;
    private List<InspectionRow> _beforeInspection = [], _afterInspection = [], _semanticInspection = [];
    private List<BlockView> _beforeBlocks = [], _afterBlocks = [];
    private List<PageMarker> _baselinePages = [];
    private readonly Stack<byte[]> _undo = new();
    private TextChange? _selected;
    private PageMarker? _selectedPage;
    private Bitmap? _pdfBitmap;
    private int _pdfCount;
    private double _pdfZoom = 1;
    private bool _ready, _busy, _settingControls, _dirty;
    private string? _projectPath;
    private readonly DockWorkspace _workspace;

    public MainWindow()
    {
        InitializeComponent();
        Ribbon.PointerPressed += (_, _) => { if (_ribbonCollapsed) ExpandRibbon(); };
        _workspace = new DockWorkspace(this, Workspace,
            ("changes", "Differences", ChangesPanel, DockRegion.Left),
            ("structure", "EPUB files", StructurePanel, DockRegion.Left),
            ("original", "Original", OriginalPanel, DockRegion.Center),
            ("html", "HTML editor", HtmlPanel, DockRegion.Center),
            ("inspection", "Inspection", InspectionPanel, DockRegion.Center),
            ("revision", "Revision", RevisionPanel, DockRegion.Right),
            ("pdf", "PDF source", PdfPanel, DockRegion.Right),
            ("correction", "Corrections", CorrectionPanel, DockRegion.Bottom));
        _workspace.FloatingKeyDown += OnKeyDown;
        BeforeReader.ItemTemplate = new FuncDataTemplate<BlockView>((model, _) => model == null ? new TextBlock() : BuildBlock(model), false);
        AfterReader.ItemTemplate = new FuncDataTemplate<BlockView>((model, _) => model == null ? new TextBlock() : BuildBlock(model), false);
        KeyDown += OnKeyDown;
        Closing += async (_, e) =>
        {
            if (!_dirty || _closingApproved) return;
            e.Cancel = true;
            var choice = await ConfirmCloseAsync();
            if (choice == "save") { await RunAsync(SaveProjectAsync); if (_dirty) return; }
            if (choice == "cancel") return;
            _closingApproved = true; Close();
        };
        Closed += (_, _) => _pdfBitmap?.Dispose();
        PdfPanel.SizeChanged += (_, _) => SetPdfZoom();
        _ready = true;
        var args = Environment.GetCommandLineArgs();
        if (args.Contains("--demo")) Opened += async (_, _) => await RunAsync(LoadDemoAsync);
    }
    private bool _closingApproved;

    private async Task RunAsync(Func<Task> action)
    {
        if (_busy) return;
        _busy = true;
        Cursor = new Cursor(StandardCursorType.Wait);
        try { await action(); }
        catch (Exception ex) { Status.Text = ex.Message; await ShowMessageAsync("BookProof", ex.Message); }
        finally { _busy = false; Cursor = Cursor.Default; }
    }

    private async void Original_Click(object? sender, RoutedEventArgs e) => await RunAsync(async () =>
    {
        var path = await PickAsync("Original EPUB or HTML", new FilePickerFileType("Books") { Patterns = ["*.epub", "*.html", "*.htm", "*.xhtml"] });
        if (path == null) return;
        Status.Text = "Reading original…";
        _project.Before = await Task.Run(() => Book.LoadAsync(path));
        CloseSourceTabs(true);
        _project.Reviewed.Clear(); _project.PageMapping = new PageMapping(); _selectedPage = null;
        _dirty = true; await RefreshAsync();
    });
    private async void Revision_Click(object? sender, RoutedEventArgs e) => await RunAsync(async () =>
    {
        var path = await PickAsync("Revision EPUB", new FilePickerFileType("EPUB") { Patterns = ["*.epub"] });
        if (path == null) return;
        if (!await ConfirmReplacementAsync()) return;
        Status.Text = "Reading revision…";
        var book = await Task.Run(() => Book.LoadAsync(path));
        if (!book.IsEpub) throw new InvalidDataException("The revision must be an EPUB.");
        _project.After = book; CloseSourceTabs(false); _undo.Clear(); _project.Reviewed.Clear(); _dirty = true; await RefreshAsync();
    });
    private async void Pdf_Click(object? sender, RoutedEventArgs e) => await RunAsync(async () =>
    {
        var path = await PickAsync("Source PDF", new FilePickerFileType("PDF") { Patterns = ["*.pdf"] });
        if (path == null) return;
        if (new FileInfo(path).Length > 768L * 1024 * 1024) throw new InvalidDataException("PDF exceeds the 768 MiB limit.");
        var bytes = await File.ReadAllBytesAsync(path);
        var count = await Task.Run(() => PDFtoImage.Conversion.GetPageCount(new MemoryStream(bytes)));
        _project.PdfBytes = bytes; _project.PdfName = Path.GetFileName(path); _project.PdfPage = 1; _pdfCount = count; _dirty = true;
        UpdateInputs(); _workspace.Show("pdf"); await RenderPdfAsync();
    });
    private void RemovePdf_Click(object? sender, RoutedEventArgs e)
    {
        if (_busy) return;
        _project.PdfBytes = null; _project.PdfName = null; _pdfCount = 0; _pdfRenderGeneration++; PdfImage.Source = null;
        _pdfBitmap?.Dispose(); _pdfBitmap = null; _dirty = true; UpdateInputs();
    }

    private async Task RefreshAsync()
    {
        Status.Text = "Projecting text and inspecting EPUB semantics…";
        var selectedIndex = _selected?.Number - 1 ?? 0;
        var result = await Task.Run(() =>
        {
            var comparison = _project.Before != null && _project.After != null ? ComparisonEngine.Compare(_project.Before, _project.After, _project.Options) : null;
            var left = _project.Before == null ? [] : Inspector.Inspect(_project.Before, _project.Profile);
            var right = _project.After == null ? [] : Inspector.Inspect(_project.After, _project.Profile);
            var semantic = _project.Before != null && _project.After != null ? Inspector.CompareSemantics(_project.Before, _project.After) : [];
            var pages = _project.Before == null ? [] : TextProjection.Build(_project.Before, new CompareOptions()).Pages;
            return (comparison, left, right, semantic, pages);
        });
        (_comparison, _beforeInspection, _afterInspection, _semanticInspection, _baselinePages) = result;
        _selected = null;
        _beforeBlocks = _comparison?.Before.Blocks.Select(x => new BlockView(x, _comparison.Before, true)).ToList() ?? [];
        _afterBlocks = _comparison?.After.Blocks.Select(x => new BlockView(x, _comparison.After, false)).ToList() ?? [];
        BeforeReader.ItemsSource = _beforeBlocks; AfterReader.ItemsSource = _afterBlocks;
        FilterChanges(); FilterInspection(); UpdateInputs(); RefreshSourceTabs(); RefreshFileTree();
        if (_comparison?.Changes.Count > 0)
        {
            var change = _comparison.Changes[Math.Clamp(selectedIndex, 0, _comparison.Changes.Count - 1)];
            ChangeList.SelectedItem = ChangeList.Items.OfType<ChangeView>().FirstOrDefault(x => x.Change == change) ?? ChangeList.Items.OfType<ChangeView>().FirstOrDefault();
        }
        else
        {
            BeforeChange.Text = AfterChange.Text = "";
            SelectedLabel.Text = _comparison == null ? "Choose an original and a revision." : "No textual differences under the selected comparison settings.";
        }
        var errors = _afterInspection.Count(x => x.Severity == "Error") + _semanticInspection.Count(x => x.Severity == "Error");
        Status.Text = $"{_comparison?.Changes.Count ?? 0:N0} text changes · {_baselinePages.Count:N0} source page markers · {errors} validation errors · local processing";
    }

    private void UpdateInputs()
    {
        _settingControls = true;
        OriginalName.Text = _project.Before?.Name ?? "FineReader export or another baseline";
        RevisionName.Text = _project.After?.Name ?? "LLM-edited book to review";
        PdfName.Text = _project.PdfName ?? "Scan for visual verification";
        ProjectTitle.Text = (_project.After?.Title ?? _project.Before?.Title ?? "New review") + (_dirty ? "  •" : "");
        ExportButton.IsEnabled = _project.After != null;
        PdfPageNumber.Maximum = Math.Max(1, _pdfCount); PdfPageNumber.Value = _project.PdfPage;
        PdfPageCount.Text = $"/ {_pdfCount}"; PdfOffset.Value = _project.PageMapping.Offset;
        ScopeBox.SelectedIndex = (int)_project.Options.Scope;
        IgnoreSpacing.IsChecked = _project.Options.IgnoreWhitespace;
        IgnoreSoftHyphens.IsChecked = _project.Options.IgnoreSoftHyphens;
        HiddenText.IsChecked = _project.Options.IncludeHidden;
        _settingControls = false;
        UpdateReviewProgress();
    }
    private async void Options_Changed(object? sender, RoutedEventArgs e)
    {
        if (!_ready || _settingControls || _busy) return;
        _project.Options = new CompareOptions(IgnoreSpacing.IsChecked == true, IgnoreSoftHyphens.IsChecked == true, HiddenText.IsChecked == true, (TextScope)Math.Max(0, ScopeBox.SelectedIndex));
        _dirty = true; await RunAsync(RefreshAsync);
    }
    private async void Compare_Click(object? sender, RoutedEventArgs e) => await RunAsync(RefreshAsync);
    private void Filter_Changed(object? sender, RoutedEventArgs e) { if (_ready) FilterChanges(); }
    private void FilterChanges()
    {
        var search = ChangeSearch.Text ?? "";
        var changes = _comparison?.Changes ?? [];
        var selected = _selected;
        ChangeList.ItemsSource = changes.Where(c => PendingOnly.IsChecked != true || !_project.Reviewed.Contains(c.Fingerprint))
            .Where(c => (c.BeforeText + c.AfterText).Contains(search, StringComparison.OrdinalIgnoreCase))
            .Select(c => new ChangeView(c, _project.Reviewed.Contains(c.Fingerprint))).ToList();
        if (selected != null) ChangeList.SelectedItem = ChangeList.Items.OfType<ChangeView>().FirstOrDefault(x => x.Change == selected);
        ChangeCount.Text = $"DIFFERENCES  {changes.Count:N0}";
        UpdateReviewProgress();
    }
    private void UpdateReviewProgress()
    {
        var all = _comparison?.Changes ?? [];
        var reviewed = all.Count(c => _project.Reviewed.Contains(c.Fingerprint));
        ReviewProgress.Text = $"{reviewed:N0} / {all.Count:N0} reviewed · neutral reading typography; CSS audited separately";
    }
    private async void Change_Selected(object? sender, SelectionChangedEventArgs e)
    {
        if (ChangeList.SelectedItem is not ChangeView item || _comparison == null) return;
        _selected = item.Change;
        BeforeChange.Text = _selected.BeforeText; AfterChange.Text = _selected.AfterText;
        SelectedLabel.Text = $"Change {_selected.Number} / {_comparison.Changes.Count} · {_selected.Kind}" + (_project.Reviewed.Contains(_selected.Fingerprint) ? " · reviewed" : " · pending");
        ScrollTo(BeforeReader, _beforeBlocks, _comparison.Before.BlockAt(_selected.BeforeStart));
        ScrollTo(AfterReader, _afterBlocks, _comparison.After.BlockAt(_selected.AfterStart));
        _selectedPage = _comparison.Before.PageAt(_selected.BeforeStart);
        await NavigateMappedPdfAsync();
    }
    private static void ScrollTo(ListBox reader, List<BlockView> blocks, ReadingBlock? block)
    {
        var item = blocks.FirstOrDefault(x => x.Block == block);
        if (item == null) return;
        reader.SelectedItem = item; reader.ScrollIntoView(item);
    }
    private void Previous_Click(object? sender, RoutedEventArgs e) => MoveChange(-1);
    private void Next_Click(object? sender, RoutedEventArgs e) => MoveChange(1);
    private void MoveChange(int delta)
    {
        if (ChangeList.ItemCount == 0) return;
        ChangeList.SelectedIndex = Math.Clamp(ChangeList.SelectedIndex + delta, 0, ChangeList.ItemCount - 1);
        if (ChangeList.SelectedItem != null) ChangeList.ScrollIntoView(ChangeList.SelectedItem);
    }
    private void OnKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.KeyModifiers == KeyModifiers.Alt && e.Key is Key.Down or Key.Up) { MoveChange(e.Key == Key.Down ? 1 : -1); e.Handled = true; }
        if ((e.KeyModifiers.HasFlag(KeyModifiers.Control) || e.KeyModifiers.HasFlag(KeyModifiers.Meta)) && e.Key == Key.S) { SaveProject_Click(this, new RoutedEventArgs()); e.Handled = true; }
        if (e.KeyModifiers.HasFlag(KeyModifiers.Control) && e.Key == Key.F1) { ToggleRibbon_Click(this, new RoutedEventArgs()); e.Handled = true; }
        if ((e.KeyModifiers.HasFlag(KeyModifiers.Control) || e.KeyModifiers.HasFlag(KeyModifiers.Meta)) && e.Key == Key.Enter) { ApplyHtml_Click(this, new RoutedEventArgs()); e.Handled = true; }
    }
    private void Reviewed_Click(object? sender, RoutedEventArgs e)
    {
        if (_busy || _selected == null) return;
        var old = _selected;
        _project.Reviewed.Add(old.Fingerprint); _dirty = true; FilterChanges();
        if (PendingOnly.IsChecked == true) ChangeList.SelectedIndex = 0;
        else { ChangeList.SelectedItem = ChangeList.Items.OfType<ChangeView>().FirstOrDefault(x => x.Change == old); MoveChange(1); }
        UpdateInputs();
    }
    private async void Apply_Click(object? sender, RoutedEventArgs e) => await RunAsync(async () => await EditAsync(AfterChange.Text ?? ""));
    private async void Restore_Click(object? sender, RoutedEventArgs e) => await RunAsync(async () => { if (_selected != null) await EditAsync(_selected.BeforeText); });
    private async Task EditAsync(string value)
    {
        if (_selected == null || _comparison == null || _project.After == null) return;
        RequireAppliedHtmlDrafts();
        var snapshot = await _project.After.ExportBytesAsync();
        TextEditor.Replace(_comparison.After, _selected.AfterStart, _selected.AfterLength, value);
        _undo.Push(snapshot); _dirty = true; await RefreshAsync();
    }
    private async void Undo_Click(object? sender, RoutedEventArgs e) => await RunAsync(async () =>
    {
        if (_undo.Count == 0 || _project.After == null) return;
        RequireAppliedHtmlDrafts();
        _project.After = await Book.LoadBytesAsync(_project.After.Name, _undo.Pop()); _dirty = true; await RefreshAsync();
    });

    private Control BuildBlock(BlockView model)
    {
        var block = model.Block;
        var p = model.Projection;
        var panel = new StackPanel { Spacing = 6, Margin = new Thickness(4, 8, 4, 15) };
        var page = p.PageAt(block.Start);
        panel.Children.Add(new TextBlock { Text = block.Label.Length > 0 ? block.Label : Path.GetFileName(block.Document) + (page == null ? "" : " · p. " + page.Label), FontSize = 10, Foreground = Brush.Parse("#87918F"), TextTrimming = TextTrimming.CharacterEllipsis });
        var text = new SelectableTextBlock { TextWrapping = TextWrapping.Wrap, FontSize = block.Kind.StartsWith('h') ? 21 : 16, FontFamily = new FontFamily("avares://BookProof/Assets/Fonts#DejaVu Serif"), LineHeight = 26, Foreground = Brush.Parse("#25312F") };
        var end = block.Start + block.Length;
        var changes = (_comparison?.Changes ?? []).Where(c =>
        {
            var s = model.Left ? c.BeforeStart : c.AfterStart; var l = model.Left ? c.BeforeLength : c.AfterLength;
            return s <= end && s + l >= block.Start;
        }).ToList();
        foreach (var segment in p.Segments.Where(s => s.Start < end && s.Start + s.Length > block.Start))
        {
            var a = Math.Max(block.Start, segment.Start); var b = Math.Min(end, segment.Start + segment.Length);
            var cuts = new SortedSet<int> { a, b };
            foreach (var c in changes)
            {
                var start = model.Left ? c.BeforeStart : c.AfterStart; var length = model.Left ? c.BeforeLength : c.AfterLength;
                if (start > a && start < b) cuts.Add(start);
                if (start + length > a && start + length < b) cuts.Add(start + length);
            }
            var positions = cuts.ToArray();
            for (var i = 0; i < positions.Length - 1; i++)
            {
                var start = positions[i]; var length = positions[i + 1] - start;
                var raw = p.Text.Substring(start, length);
                if (block.Kind != "pre") raw = Regex.Replace(raw, @"\s+", " ");
                var changed = changes.Any(c => start < (model.Left ? c.BeforeStart + c.BeforeLength : c.AfterStart + c.AfterLength) && start + length > (model.Left ? c.BeforeStart : c.AfterStart));
                text.Inlines!.Add(new Run(raw) { FontWeight = segment.Style.Bold || block.Kind.StartsWith('h') ? FontWeight.Bold : FontWeight.Normal,
                    FontStyle = segment.Style.Italic ? FontStyle.Italic : FontStyle.Normal,
                    BaselineAlignment = segment.Style.Superscript ? BaselineAlignment.Superscript : segment.Style.Subscript ? BaselineAlignment.Subscript : BaselineAlignment.Baseline,
                    Background = changed ? Brush.Parse(model.Left ? "#FFE0D8" : "#CFEADD") : Brushes.Transparent });
            }
        }
        panel.Children.Add(text);
        var annotations = p.Annotations.Where(a => a.Position >= block.Start && a.Position <= end).ToList();
        if (annotations.Count > 0)
        {
            var chips = new WrapPanel { Orientation = Orientation.Horizontal };
            foreach (var annotation in annotations)
            {
                var chip = new Button { Content = annotation.Kind == "Page" ? "p. " + annotation.Label : "Note " + annotation.Label,
                    FontSize = 10, Padding = new Thickness(6,2), Margin = new Thickness(0,0,5,4), Background = Brush.Parse("#EDF2F0") };
                chip.Click += async (_, _) =>
                {
                    if (annotation.Kind == "Footnote") await ShowMessageAsync("Footnote " + annotation.Label, annotation.Detail);
                    else
                    {
                        _selectedPage = _baselinePages.FirstOrDefault(x => x.Key == annotation.Key) ?? _baselinePages.FirstOrDefault(x => x.Label == annotation.Label);
                        await NavigateMappedPdfAsync();
                    }
                };
                chips.Children.Add(chip);
            }
            panel.Children.Add(chips);
        }
        if (changes.Any(c => (model.Left ? c.BeforeLength : c.AfterLength) == 0))
            panel.Children.Add(new TextBlock { Text = model.Left ? "+ Added text in revision" : "− Text removed from original", FontSize = 10, Foreground = Brush.Parse("#A66B34") });
        return panel;
    }

    private void InspectFilter_Changed(object? sender, RoutedEventArgs e) { if (_ready) FilterInspection(); }
    private void FilterInspection()
    {
        var rows = InspectBook.SelectedIndex switch { 1 => _beforeInspection, 2 => _semanticInspection, _ => _afterInspection };
        var category = (InspectCategory.SelectedItem as ComboBoxItem)?.Content?.ToString() ?? "All";
        var search = InspectSearch.Text ?? "";
        var filtered = rows.Where(x => category == "All" || x.Category == category)
            .Where(x => (x.Name + x.Value + x.Location + x.Severity).Contains(search, StringComparison.OrdinalIgnoreCase)).ToList();
        InspectionList.ItemsSource = filtered;
        InspectionCount.Text = $"{filtered.Count:N0} items · {rows.Count(x => x.Severity == "Error")} errors · {rows.Count(x => x.Severity == "Warning")} warnings";
    }
    private void Inspection_Selected(object? sender, SelectionChangedEventArgs e)
    {
        if (InspectionList.SelectedItem is InspectionRow item) InspectionDetail.Text = item.Location + "\n\n" + (item.Detail.Length > 0 ? item.Detail : item.Value);
    }
    private async void Profile_Click(object? sender, RoutedEventArgs e)
    {
        if (_busy) return;
        var editor = new TextBox { Text = _project.Profile.ToJson(), AcceptsReturn = true, TextWrapping = TextWrapping.NoWrap, FontFamily = new FontFamily("avares://BookProof/Assets/Fonts#DejaVu Sans Mono"), FontSize = 12, Margin = new Thickness(16) };
        var save = new Button { Content = "Apply profile", Classes = { "primary" }, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(16) };
        var window = new Window { Title = "Validation profile · JSON", Width = 760, Height = 760, WindowStartupLocation = WindowStartupLocation.CenterOwner };
        var panel = new DockPanel(); DockPanel.SetDock(save, Dock.Bottom); panel.Children.Add(save); panel.Children.Add(editor); window.Content = panel;
        save.Click += async (_, _) =>
        {
            try { _project.Profile = ValidationProfile.FromJson(editor.Text ?? ""); _dirty = true; window.Close(); await RunAsync(RefreshAsync); }
            catch (Exception ex) { await ShowMessageAsync("Invalid profile", ex.Message, window); }
        };
        await window.ShowDialog(this);
    }
    private async void AdoptClasses_Click(object? sender, RoutedEventArgs e) => await RunAsync(async () =>
    {
        foreach (var row in _beforeInspection.Where(x => x.Category == "Classes")) _project.Profile.AllowedClasses.Add(row.Name.TrimStart('.'));
        _dirty = true; await RefreshAsync();
    });
    private async void Report_Click(object? sender, RoutedEventArgs e) => await RunAsync(async () =>
    {
        var path = await SavePathAsync("inspection.json", new FilePickerFileType("JSON report") { Patterns = ["*.json"] });
        if (path == null) return;
        await File.WriteAllTextAsync(path, JsonSerializer.Serialize(new { original = _beforeInspection, revision = _afterInspection, semanticChanges = _semanticInspection, profile = _project.Profile }, ValidationProfile.JsonOptions));
        Status.Text = "Inspection report saved.";
    });
    private async void GoToInspectionPage_Click(object? sender, RoutedEventArgs e)
    {
        if (InspectionList.SelectedItem is not InspectionRow row) return;
        _selectedPage = _baselinePages.FirstOrDefault(p => p.Key == row.Location);
        if (_selectedPage == null && row.Category == "Pages")
        {
            var label = row.Name.Split('·').Last().Trim(); _selectedPage = _baselinePages.FirstOrDefault(p => p.Label == label);
        }
        if (_selectedPage == null) { Status.Text = "Select a page marker from the original's Pages category."; return; }
        _workspace.Show("pdf"); await NavigateMappedPdfAsync();
    }

    private async Task NavigateMappedPdfAsync()
    {
        if (_selectedPage == null) { MappedLabel.Text = "No preceding EPUB page marker at this position."; return; }
        var mapped = _project.PageMapping.Resolve(_selectedPage, _baselinePages);
        MappedLabel.Text = $"EPUB p. {_selectedPage.Label} → " + (mapped.HasValue ? $"PDF {mapped}" : "calibration required");
        if (_project.PdfBytes == null || !mapped.HasValue || mapped < 1 || mapped > _pdfCount) return;
        _project.PdfPage = mapped.Value;
        _settingControls = true; PdfPageNumber.Value = mapped; _settingControls = false;
        await RenderPdfAsync();
    }
    private int _pdfRenderGeneration;
    private async Task RenderPdfAsync()
    {
        if (_project.PdfBytes == null || _pdfCount == 0) return;
        var bytes = _project.PdfBytes; var page = _project.PdfPage; var generation = ++_pdfRenderGeneration;
        try
        {
            var png = await Task.Run(() =>
            {
                using var stream = new MemoryStream(bytes);
                using var bitmap = PDFtoImage.Conversion.ToImage(stream, page: page - 1, options: new PDFtoImage.RenderOptions(Dpi: 144));
                using var data = bitmap.Encode(SKEncodedImageFormat.Png, 100);
                return data.ToArray();
            });
            if (generation != _pdfRenderGeneration) return;
            var image = new Bitmap(new MemoryStream(png));
            PdfImage.Source = image; _pdfBitmap?.Dispose(); _pdfBitmap = image;
            SetPdfZoom();
        }
        catch (Exception ex) { Status.Text = "PDF rendering failed: " + ex.Message; }
    }
    private async void PdfPage_Changed(object? sender, NumericUpDownValueChangedEventArgs e)
    {
        if (!_ready || _settingControls || _project.PdfBytes == null) return;
        _project.PdfPage = Math.Clamp((int)(PdfPageNumber.Value ?? 1), 1, Math.Max(1, _pdfCount)); _dirty = true; await RenderPdfAsync();
    }
    private void PdfPrevious_Click(object? sender, RoutedEventArgs e) => PdfPageNumber.Value = Math.Max(1, (PdfPageNumber.Value ?? 1) - 1);
    private void PdfNext_Click(object? sender, RoutedEventArgs e) => PdfPageNumber.Value = Math.Min(_pdfCount, (PdfPageNumber.Value ?? 1) + 1);
    private void Offset_Changed(object? sender, NumericUpDownValueChangedEventArgs e)
    {
        if (!_ready || _settingControls) return;
        _project.PageMapping.Offset = (int)(PdfOffset.Value ?? 0); _dirty = true; _ = NavigateMappedPdfAsync();
    }
    private async void Calibrate_Click(object? sender, RoutedEventArgs e)
    {
        if (_selectedPage == null || _project.PdfBytes == null) { Status.Text = "Select a page marker or a difference with a known source page first."; return; }
        _project.PageMapping.Calibrate(_selectedPage, _project.PdfPage); _dirty = true; await NavigateMappedPdfAsync();
    }
    private async void ResetAnchors_Click(object? sender, RoutedEventArgs e) { _project.PageMapping.Anchors.Clear(); _dirty = true; await NavigateMappedPdfAsync(); }
    private void PdfZoomIn_Click(object? sender, RoutedEventArgs e) { _pdfZoom = Math.Min(4, _pdfZoom + .25); SetPdfZoom(); }
    private void PdfZoomOut_Click(object? sender, RoutedEventArgs e) { _pdfZoom = Math.Max(.25, _pdfZoom - .25); SetPdfZoom(); }
    private void PdfFit_Click(object? sender, RoutedEventArgs e) { _pdfZoom = 1; SetPdfZoom(); }
    private void SetPdfZoom() { if (_pdfBitmap != null) PdfImage.Width = Math.Max(100, PdfPanel.Bounds.Width - 18) * _pdfZoom; }

    private async void SaveProject_Click(object? sender, RoutedEventArgs e) => await RunAsync(SaveProjectAsync);
    private async Task SaveProjectAsync()
    {
        await ApplyHtmlDraftsAsync();
        var path = _projectPath ?? await SavePathAsync("review.bookproof", new FilePickerFileType("BookProof project") { Patterns = ["*.bookproof"] });
        if (path == null) return;
        Status.Text = "Saving self-contained review project…";
        await _project.SaveAsync(path); _projectPath = path; _dirty = false; UpdateInputs(); Status.Text = "Project saved, including books, PDF, review state and page mapping.";
    }
    private async void OpenProject_Click(object? sender, RoutedEventArgs e) => await RunAsync(async () =>
    {
        var path = await PickAsync("Open review project", new FilePickerFileType("BookProof project") { Patterns = ["*.bookproof"] });
        if (path == null) return;
        if (_dirty && await ConfirmCloseAsync() is var choice)
        {
            if (choice == "cancel") return;
            if (choice == "save") { await SaveProjectAsync(); if (_dirty) return; }
        }
        _project = await ReviewProject.LoadAsync(path); CloseSourceTabs(null); _projectPath = path; _undo.Clear(); _dirty = false;
        _pdfCount = _project.PdfBytes == null ? 0 : await Task.Run(() => PDFtoImage.Conversion.GetPageCount(new MemoryStream(_project.PdfBytes)));
        await RefreshAsync(); if (_project.PdfBytes != null) await RenderPdfAsync();
    });
    private async void Export_Click(object? sender, RoutedEventArgs e) => await RunAsync(async () =>
    {
        if (_project.After == null) return;
        await ApplyHtmlDraftsAsync();
        var errors = _afterInspection.Concat(_semanticInspection).Where(x => x.Severity == "Error").ToList();
        if (_project.Profile.BlockExportOnErrors && errors.Count > 0)
        {
            _workspace.Show("inspection");
            throw new InvalidOperationException($"Export blocked by the active profile: {errors.Count} validation errors. Inspect Issues / Semantic changes. The profile's BlockExportOnErrors setting can be changed explicitly.");
        }
        var path = await SavePathAsync(Path.GetFileNameWithoutExtension(_project.After.Name) + ".reviewed.epub", new FilePickerFileType("EPUB") { Patterns = ["*.epub"] });
        if (path == null) return;
        var temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try { await File.WriteAllBytesAsync(temp, await _project.After.ExportBytesAsync()); File.Move(temp, path, true); }
        finally { if (File.Exists(temp)) File.Delete(temp); }
        Status.Text = "Reviewed EPUB exported. Review state remains in the BookProof project.";
    });

    private async Task<string?> PickAsync(string title, FilePickerFileType type)
    {
        var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions { Title = title, FileTypeFilter = [type], AllowMultiple = false });
        return files.FirstOrDefault()?.TryGetLocalPath();
    }
    private async Task<string?> SavePathAsync(string name, FilePickerFileType type)
        => (await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions { SuggestedFileName = name, FileTypeChoices = [type], ShowOverwritePrompt = true }))?.TryGetLocalPath();
    private async Task ShowMessageAsync(string title, string message, Window? owner = null)
    {
        var window = new Window { Title = title, Width = 550, SizeToContent = SizeToContent.Height, WindowStartupLocation = WindowStartupLocation.CenterOwner, CanResize = false };
        var panel = new StackPanel { Margin = new Thickness(24), Spacing = 18 };
        panel.Children.Add(new TextBlock { Text = message, TextWrapping = TextWrapping.Wrap });
        var button = new Button { Content = "OK", HorizontalAlignment = HorizontalAlignment.Right }; button.Click += (_, _) => window.Close(); panel.Children.Add(button);
        window.Content = panel; await window.ShowDialog(owner ?? this);
    }
    private async Task<string> ConfirmCloseAsync()
    {
        var window = new Window { Title = "Unsaved review", Width = 490, SizeToContent = SizeToContent.Height, WindowStartupLocation = WindowStartupLocation.CenterOwner, CanResize = false };
        var panel = new StackPanel { Margin = new Thickness(22), Spacing = 18 };
        panel.Children.Add(new TextBlock { Text = "Save the current review project before continuing?", TextWrapping = TextWrapping.Wrap });
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        foreach (var (label, value) in new[] { ("Save", "save"), ("Discard", "discard"), ("Cancel", "cancel") })
        { var b = new Button { Content = label }; b.Click += (_, _) => window.Close(value); buttons.Children.Add(b); }
        panel.Children.Add(buttons); window.Content = panel;
        return await window.ShowDialog<string>(this) ?? "cancel";
    }
    private async Task LoadDemoAsync()
    {
        var dir = Path.Combine(AppContext.BaseDirectory, "samples");
        if (!Directory.Exists(dir)) dir = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../samples"));
        _project.Before = await Book.LoadAsync(Path.Combine(dir, "original.html"));
        _project.After = await Book.LoadAsync(Path.Combine(dir, "revision.epub"));
        var pdf = Path.Combine(dir, "source.pdf");
        if (File.Exists(pdf))
        {
            _project.PdfBytes = await File.ReadAllBytesAsync(pdf); _project.PdfName = "source.pdf";
            _pdfCount = PDFtoImage.Conversion.GetPageCount(new MemoryStream(_project.PdfBytes));
        }
        await RefreshAsync(); await RenderPdfAsync(); _dirty = false; UpdateInputs();
    }
    private sealed record BlockView(ReadingBlock Block, TextProjection Projection, bool Left);
    private sealed record ChangeView(TextChange Change, bool Reviewed)
    {
        public string KindLabel => $"{(Reviewed ? "✓" : "○")}  {Change.Number:000}  {Change.Kind.ToUpperInvariant()}";
        public string Preview => Regex.Replace(Change.AfterText.Length > 0 ? Change.AfterText : Change.BeforeText, @"\s+", " ").Trim();
    }
}
