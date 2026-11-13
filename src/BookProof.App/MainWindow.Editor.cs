using System.Text.RegularExpressions;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using BookProof.Core;

namespace BookProof.App;

public partial class MainWindow
{
    private readonly List<SourceTab> _sourceTabs = [];
    private bool _buildingTree, _syncingSource, _ribbonCollapsed;

    private Book? StructureBookValue => StructureBook.SelectedIndex == 1 ? _project.Before : _project.After;
    private bool StructureIsOriginal => StructureBook.SelectedIndex == 1;
    private SourceTab? ActiveSourceTab => _sourceTabs.FirstOrDefault(t => t.Tab == HtmlTabs.SelectedItem);
    private bool HasHtmlDrafts => _sourceTabs.Any(t => t.Modified);

    private void ToggleRibbon_Click(object? sender, RoutedEventArgs e)
    {
        _ribbonCollapsed = !_ribbonCollapsed;
        Ribbon.Classes.Set("collapsed", _ribbonCollapsed);
        RibbonToggle.Content = _ribbonCollapsed ? "⌄" : "⌃";
    }
    private void Ribbon_Changed(object? sender, SelectionChangedEventArgs e)
    {
        if (!_ready || e.Source != Ribbon || Ribbon.SelectedIndex < 0) return;
        ExpandRibbon();
    }
    private void ExpandRibbon() { _ribbonCollapsed = false; Ribbon.Classes.Remove("collapsed"); RibbonToggle.Content = "⌃"; }
    private void ShowPane_Click(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string id }) _workspace.Show(id);
    }
    private void ResetLayout_Click(object? sender, RoutedEventArgs e) => _workspace.Reset();
    private void StructureBook_Changed(object? sender, SelectionChangedEventArgs e) { if (_ready) RefreshFileTree(); }
    private void StructureSearch_Changed(object? sender, TextChangedEventArgs e) { if (_ready) RefreshFileTree(); }

    private void RefreshFileTree()
    {
        _buildingTree = true;
        try
        {
            var book = StructureBookValue;
            FileTree.Items.Clear();
            if (book == null) { StructureSummary.Text = "Open an EPUB or HTML book to browse its files."; return; }
            var query = StructureSearch.Text ?? "";
            var reading = new TreeViewItem { Header = $"Reading order ({book.Documents.Count})", IsExpanded = true };
            var docs = book.AllDocuments.ToDictionary(d => d.Path);
            foreach (var (doc, index) in book.Documents.Select((d, i) => (d, i)))
            {
                var item = DocumentNode(doc.Path, $"{index + 1:00}  {doc.Path}");
                if (item != null) reading.Items.Add(item);
            }
            FileTree.Items.Add(reading);
            var files = new TreeViewItem { Header = $"Archive files ({book.Resources.Count})", IsExpanded = true };
            var folders = new Dictionary<string, TreeViewItem> { [""] = files };
            foreach (var path in book.Resources.Keys.Order(StringComparer.Ordinal))
            {
                var item = DocumentNode(path, Path.GetFileName(path));
                if (item == null) continue;
                var parent = files;
                var prefix = "";
                foreach (var part in path.Split('/').SkipLast(1))
                {
                    prefix += part + "/";
                    if (!folders.TryGetValue(prefix, out var folder))
                    {
                        folder = new TreeViewItem { Header = part + "/", IsExpanded = true };
                        folders[prefix] = folder; parent.Items.Add(folder);
                    }
                    parent = folder;
                }
                parent.Items.Add(item);
            }
            FileTree.Items.Add(files);
            StructureSummary.Text = $"{book.Documents.Count} reading documents · {book.AuxiliaryDocuments.Count} auxiliary · {book.Resources.Count} files\n" + (StructureIsOriginal ? "Original is read only." : "Select a file or heading to edit. * marks an HTML draft.");

            TreeViewItem? DocumentNode(string path, string label)
            {
                var outline = docs.ContainsKey(path) ? Book.GetSourceOutline(book.GetDocumentSource(path)) : [];
                var matchingPath = path.Contains(query, StringComparison.OrdinalIgnoreCase);
                var matches = outline.Where(o => matchingPath || o.Label.Contains(query, StringComparison.OrdinalIgnoreCase)).ToList();
                if (!matchingPath && matches.Count == 0) return null;
                var node = new TreeViewItem { Header = label, Tag = new SourceTarget(path), IsExpanded = query.Length > 0 };
                foreach (var mark in matches)
                    node.Items.Add(new TreeViewItem { Header = mark.Label, Tag = new SourceTarget(path, mark), FontSize = 11 });
                return node;
            }
        }
        finally { _buildingTree = false; }
    }

    private void FileTree_Selected(object? sender, SelectionChangedEventArgs e)
    {
        if (_buildingTree || _busy || FileTree.SelectedItem is not TreeViewItem { Tag: SourceTarget target }) return;
        OpenSource(StructureIsOriginal, target.Path, target.Landmark);
    }

    private void OpenSource(bool original, string path, SourceLandmark? landmark = null)
    {
        var book = original ? _project.Before : _project.After;
        if (book == null || !book.Resources.TryGetValue(path, out var bytes)) return;
        var item = _sourceTabs.FirstOrDefault(t => t.Original == original && t.Path == path);
        if (item == null)
        {
            var document = book.AllDocuments.FirstOrDefault(d => d.Path == path);
            var extension = Path.GetExtension(path).ToLowerInvariant();
            var textual = document != null || new[] { ".xml", ".opf", ".ncx", ".css", ".txt", ".html", ".htm", ".xhtml", ".svg" }.Contains(extension) || path == "mimetype";
            var source = document?.Serialize() ?? (textual ? Book.Decode(bytes) : $"Binary resource · {bytes.Length:N0} bytes\n{path}");
            var editor = new TextBox
            {
                Text = source, IsReadOnly = original || document == null, AcceptsReturn = true, AcceptsTab = true,
                TextWrapping = TextWrapping.NoWrap, FontFamily = new FontFamily("avares://BookProof/Assets/Fonts#DejaVu Sans Mono"), FontSize = 13,
                Padding = new Thickness(12), BorderThickness = new Thickness(0), MinHeight = 80,
            };
            ScrollViewer.SetHorizontalScrollBarVisibility(editor, Avalonia.Controls.Primitives.ScrollBarVisibility.Auto);
            ScrollViewer.SetVerticalScrollBarVisibility(editor, Avalonia.Controls.Primitives.ScrollBarVisibility.Auto);
            var tab = new TabItem { Content = editor };
            var title = new TextBlock { VerticalAlignment = VerticalAlignment.Center };
            var close = new Button { Content = "×", Padding = new Thickness(5, 0), MinHeight = 20, Margin = new Thickness(5, 0, 0, 0) };
            tab.Header = new StackPanel { Orientation = Orientation.Horizontal, Children = { title, close } };
            item = new SourceTab(original, path, editor, tab, title, source);
            _sourceTabs.Add(item); HtmlTabs.Items.Add(tab);
            var captured = item;
            editor.TextChanged += (_, _) =>
            {
                if (_syncingSource) return;
                if (captured.Modified) _dirty = true;
                UpdateSourceTitle(captured); UpdateSourceLocation(); UpdateInputs();
            };
            editor.PropertyChanged += (_, args) => { if (args.Property == TextBox.CaretIndexProperty) UpdateSourceLocation(); };
            close.Click += async (_, _) => await CloseSourceTabAsync(captured);
            UpdateSourceTitle(item);
        }
        HtmlTabs.SelectedItem = item.Tab; HtmlEmpty.IsVisible = false; _workspace.Show("html");
        if (landmark != null)
        {
            var current = item.Modified ? Book.GetSourceOutline(item.Editor.Text ?? "") : [];
            var target = current.Where(m => landmark.Id != null ? m.Id == landmark.Id : m.Label == landmark.Label)
                .OrderBy(m => Math.Abs(m.Offset - landmark.Offset)).FirstOrDefault() ?? landmark;
            var offset = Math.Clamp(target.Offset, 0, item.Editor.Text?.Length ?? 0);
            item.Editor.Focus(); item.Editor.CaretIndex = offset;
            item.Editor.SelectionStart = offset;
            item.Editor.SelectionEnd = Math.Min(item.Editor.Text?.Length ?? 0, offset + 1);
        }
        else item.Editor.Focus();
        UpdateSourceLocation();
    }

    private void HtmlTab_Changed(object? sender, SelectionChangedEventArgs e) { if (_ready) UpdateSourceLocation(); }
    private void UpdateSourceLocation()
    {
        var tab = ActiveSourceTab;
        if (tab == null) { HtmlLocation.Text = "Select an HTML/XHTML file in EPUB files."; return; }
        var source = tab.Editor.Text ?? "";
        var index = Math.Clamp(tab.Editor.CaretIndex, 0, source.Length);
        var line = source.AsSpan(0, index).Count('\n') + 1;
        var lastBreak = index == 0 ? -1 : source.LastIndexOf('\n', index - 1);
        HtmlLocation.Text = $"{(tab.Original ? "Original" : "Revision")} / {tab.Path} · line {line}, column {index - lastBreak}" + (tab.Editor.IsReadOnly ? " · read only" : tab.Modified ? " · draft (not yet applied)" : " · applied");
    }
    private static void UpdateSourceTitle(SourceTab tab)
    {
        tab.Title.Text = (tab.Original ? "Original: " : "") + Path.GetFileName(tab.Path) + (tab.Modified ? " *" : "");
        ToolTip.SetTip(tab.Tab, tab.Path + (tab.Editor.IsReadOnly ? " · read only" : ""));
    }
    private void CloseSourceTabs(bool? original)
    {
        foreach (var tab in _sourceTabs.Where(t => original == null || t.Original == original).ToList())
        { tab.Tab.Content = null; HtmlTabs.Items.Remove(tab.Tab); _sourceTabs.Remove(tab); }
        HtmlEmpty.IsVisible = _sourceTabs.Count == 0;
    }
    private async Task CloseSourceTabAsync(SourceTab tab)
    {
        if (_busy) return;
        if (tab.Modified)
        {
            var choice = await ConfirmDraftCloseAsync();
            if (choice == "cancel") return;
            if (choice == "save") { await RunAsync(ApplyHtmlDraftsAsync); if (tab.Modified) return; }
        }
        tab.Tab.Content = null; HtmlTabs.Items.Remove(tab.Tab); _sourceTabs.Remove(tab);
        HtmlEmpty.IsVisible = _sourceTabs.Count == 0; UpdateSourceLocation();
    }
    private async Task<string> ConfirmDraftCloseAsync()
    {
        var dialog = new Window { Title = "Unapplied HTML draft", Width = 460, SizeToContent = SizeToContent.Height, WindowStartupLocation = WindowStartupLocation.CenterOwner };
        var panel = new StackPanel { Margin = new Thickness(20), Spacing = 16 };
        panel.Children.Add(new TextBlock { Text = "Apply HTML drafts before closing this tab? Discard removes only this tab's draft.", TextWrapping = TextWrapping.Wrap });
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        foreach (var (label, value) in new[] { ("Apply drafts", "save"), ("Discard draft", "discard"), ("Cancel", "cancel") })
        {
            var button = new Button { Content = label };
            button.Click += (_, _) => dialog.Close(value); buttons.Children.Add(button);
        }
        panel.Children.Add(buttons); dialog.Content = panel;
        return await dialog.ShowDialog<string>(this) ?? "cancel";
    }
    private void RefreshSourceTabs()
    {
        _syncingSource = true;
        try
        {
            foreach (var tab in _sourceTabs.Where(t => !t.Modified))
            {
                var book = tab.Original ? _project.Before : _project.After;
                if (book?.AllDocuments.Any(d => d.Path == tab.Path) == true)
                {
                    var caret = tab.Editor.CaretIndex;
                    tab.Baseline = book.GetDocumentSource(tab.Path); tab.Editor.Text = tab.Baseline;
                    tab.Editor.CaretIndex = Math.Min(caret, tab.Baseline.Length);
                    UpdateSourceTitle(tab);
                }
            }
        }
        finally { _syncingSource = false; }
        UpdateSourceLocation();
    }

    private async void ApplyHtml_Click(object? sender, RoutedEventArgs e) => await RunAsync(ApplyHtmlDraftsAsync);
    private async Task ApplyHtmlDraftsAsync()
    {
        var drafts = _sourceTabs.Where(t => t.Modified).ToList();
        if (drafts.Count == 0 || _project.After == null) return;
        var snapshot = await _project.After.ExportBytesAsync();
        var replacement = await Book.LoadBytesAsync(_project.After.Name, snapshot);
        foreach (var tab in drafts)
        {
            try
            {
                if (_project.After.GetDocumentSource(tab.Path) != tab.Baseline) throw new InvalidOperationException("This document changed after the draft was opened. Discard the draft to reload it.");
                await replacement.ReplaceDocumentSourceAsync(tab.Path, tab.Editor.Text ?? "");
            }
            catch (Exception ex)
            {
                HtmlTabs.SelectedItem = tab.Tab; _workspace.Show("html");
                HtmlStatus.Text = tab.Path + ": " + ex.Message;
                throw new InvalidDataException($"HTML draft was not applied: {tab.Path}\n{ex.Message}", ex);
            }
        }
        _undo.Push(snapshot); _project.After = replacement; _project.Reviewed.Clear(); _dirty = true;
        _syncingSource = true;
        foreach (var tab in drafts)
        {
            tab.Baseline = replacement.GetDocumentSource(tab.Path); tab.Editor.Text = tab.Baseline; UpdateSourceTitle(tab);
        }
        _syncingSource = false;
        await RefreshAsync();
        HtmlStatus.Text = $"Applied {drafts.Count} HTML document(s). Differences and validation refreshed. Undo restores the previous revision.";
    }
    private void DiscardHtml_Click(object? sender, RoutedEventArgs e)
    {
        if (_busy || ActiveSourceTab is not { } tab || tab.Editor.IsReadOnly) return;
        _syncingSource = true; tab.Editor.Text = tab.Baseline; _syncingSource = false;
        UpdateSourceTitle(tab); UpdateSourceLocation(); HtmlStatus.Text = "Draft discarded. Applied revision is unchanged.";
    }
    private void RequireAppliedHtmlDrafts()
    {
        if (HasHtmlDrafts) throw new InvalidOperationException("Apply or discard HTML drafts before editing text differences or using Undo.");
    }
    private async Task<bool> ConfirmReplacementAsync()
    {
        if (!_dirty) return true;
        var choice = await ConfirmCloseAsync();
        if (choice == "cancel") return false;
        if (choice == "save") { await SaveProjectAsync(); return !_dirty; }
        return true;
    }

    private void EditSelectedHtml_Click(object? sender, RoutedEventArgs e)
    {
        _workspace.Show("structure");
        if (_project.After == null) { _workspace.Show("html"); return; }
        var projection = _comparison?.After;
        var segment = _selected == null ? null : projection?.Segments.FirstOrDefault(s => s.Start + s.Length > _selected.AfterStart && s.Start <= _selected.AfterStart + _selected.AfterLength);
        var document = segment?.Document ?? _project.After.Documents.First();
        OpenSource(false, document.Path);
        var ancestor = segment?.Node.ParentElement;
        while (ancestor != null && string.IsNullOrEmpty(ancestor.Id)) ancestor = ancestor.ParentElement;
        var source = ActiveSourceTab?.Editor.Text ?? "";
        var landmark = ancestor == null ? null : Book.GetSourceOutline(source).FirstOrDefault(m => m.Id == ancestor.Id);
        if (landmark != null) OpenSource(false, document.Path, landmark);
        else if (ActiveSourceTab is { } tab && segment != null)
        {
            var text = System.Net.WebUtility.HtmlEncode(segment.Node.Data.Trim());
            var offset = text.Length == 0 ? -1 : source.IndexOf(text, StringComparison.Ordinal);
            if (offset >= 0) { tab.Editor.CaretIndex = offset; tab.Editor.SelectionStart = offset; tab.Editor.SelectionEnd = offset + text.Length; }
        }
    }
    private void EditInspection_Click(object? sender, RoutedEventArgs e)
    {
        if (InspectionList.SelectedItem is not InspectionRow row) return;
        var original = InspectBook.SelectedIndex == 1;
        var book = original ? _project.Before : _project.After;
        var path = book?.AllDocuments.Select(d => d.Path).OrderByDescending(p => p.Length).FirstOrDefault(p => row.Location == p || row.Location.StartsWith(p + "#", StringComparison.Ordinal));
        if (path == null) { Status.Text = "Select an inspection item located in an HTML/XHTML document."; return; }
        var id = row.Location.StartsWith(path + "#", StringComparison.Ordinal) ? row.Location[(path.Length + 1)..] : null;
        var landmark = id == null ? null : Book.GetSourceOutline(book!.GetDocumentSource(path)).FirstOrDefault(m => m.Id == id);
        OpenSource(original, path, landmark);
    }

    private sealed record SourceTarget(string Path, SourceLandmark? Landmark = null);
    private sealed class SourceTab(bool original, string path, TextBox editor, TabItem tab, TextBlock title, string baseline)
    {
        public bool Original { get; } = original;
        public string Path { get; } = path;
        public TextBox Editor { get; } = editor;
        public TabItem Tab { get; } = tab;
        public TextBlock Title { get; } = title;
        public string Baseline { get; set; } = baseline;
        public bool Modified => !Editor.IsReadOnly && Editor.Text != Baseline;
    }
}
