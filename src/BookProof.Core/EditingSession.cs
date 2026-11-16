using System.Text;
using System.Xml;
using System.Xml.Linq;

namespace BookProof.Core;

/// <summary>A source buffer lives independently of its open/closed editor controls.</summary>
public sealed partial class SourceBuffer(BookSide side, string path, string source, bool readOnly)
{
    public BookSide Side { get; } = side;
    public string Path { get; } = path;
    public bool ReadOnly { get; } = readOnly;
    public string Baseline { get; internal set; } = source;
    public string Draft { get; private set; } = source;
    public string ValidPreview { get; private set; } = source;
    public string? Error { get; private set; }
    public SourceDiagnostic? Diagnostic {get;private set;}
    public int Revision { get; private set; }
    public bool Modified => !ReadOnly && Draft != Baseline;
    private bool _requireXhtml=true;
    public event EventHandler? Changed;
    public void Update(string value, bool requireXhtml = true)
    {
        if (ReadOnly) throw new InvalidOperationException("The original is read only.");
        if(value==Draft)return;
        var before=Draft;var beforeXhtml=_requireXhtml;var beforePreview=Error==null?null:ValidPreview;
        Draft = value; Revision++;
        _requireXhtml=requireXhtml;ValidateCurrent();RecordDraftEdit(before,beforeXhtml,beforePreview);
        Changed?.Invoke(this,EventArgs.Empty);
    }
    internal void Inspect(bool requireXhtml){_requireXhtml=requireXhtml;ValidateCurrent();}
    private void ValidateCurrent()
    {
        try
        {
            if(_requireXhtml)ValidateXhtml(Draft);
            ValidPreview=Draft;Error=null;Diagnostic=null;
        }
        catch(XmlException ex){Error=$"Line {ex.LineNumber}, column {ex.LinePosition}: {ex.Message}";Diagnostic=SourceDiagnostic.Syntax(Draft,ex);}
        catch(InvalidDataException ex){Error=ex.Message;Diagnostic=SourceDiagnostic.Root(Draft,ex.Message);}
    }
    public void Discard(){ClearDraftHistory();Draft=Baseline;ValidPreview=Baseline;ValidateCurrent();Revision++;Changed?.Invoke(this,EventArgs.Empty);}
    internal void Accept(string source){ClearDraftHistory();Baseline=source;Draft=source;ValidPreview=source;ValidateCurrent();Revision++;Changed?.Invoke(this,EventArgs.Empty);}
    internal void CommitBaseline(string source,int stagedRevision)
    {
        if(Revision==stagedRevision){Accept(source);return;}
        Baseline=source;RebaseDraftHistory(source);Revision++;Changed?.Invoke(this,EventArgs.Empty);
    }
    public static void ValidateXhtml(string source)
    {
        using var reader = XmlReader.Create(new StringReader(source), new XmlReaderSettings { DtdProcessing = DtdProcessing.Ignore, XmlResolver = null });
        var document = XDocument.Load(reader);
        if (document.Root?.Name != XName.Get("html", "http://www.w3.org/1999/xhtml"))
            throw new InvalidDataException("EPUB source requires an html root in the XHTML namespace.");
    }
}

/// <summary>Shared document, draft and transaction model; rendering never owns book data.</summary>
public sealed partial class EditingSession
{
    public ReviewProject Project { get; private set; }
    public WorkspaceState Workspace { get; }
    public List<SourceBuffer> Buffers { get; } = [];
    public bool Dirty { get; private set; }
    public event EventHandler? Changed;
    public long ChangeVersion {get;private set;}
    public bool HasDrafts => Buffers.Any(b => b.Modified);
    private readonly Stack<Snapshot> _undo = new(), _redo = new();
    public bool CanUndo => _undo.Count > 0;
    public bool CanRedo => _redo.Count > 0;
    public EditingSession(ReviewProject? project = null, WorkspaceState? workspace = null)
    {
        Project = project ?? new(); Workspace = workspace ?? Project.Workspace;Project.Workspace=Workspace;
    }
    public Book? BookFor(BookSide side) => side == BookSide.Original ? Project.Before : Project.After;
    public void SetBook(BookSide side, Book book)
    {
        if (HasDrafts) throw new InvalidOperationException("Apply or discard drafts before replacing a book.");
        if (side == BookSide.Revision && !book.IsEpub) throw new InvalidDataException("The revision must be an EPUB.");
        if(BookFor(side)!=null)
        {
            foreach(var key in Workspace.Documents.Keys.Where(k=>k.StartsWith(side+":",StringComparison.Ordinal)).ToArray())Workspace.Documents.Remove(key);
            Workspace.ActiveResources.Remove(side);Workspace.ReadingResources.Remove(side);Workspace.CodeReadingResources.Remove(side);Workspace.DesignReadingResources.Remove(side);
        }
        if (side == BookSide.Original) { Project.Before = book; Project.PageMapping = new(); }
        else { Project.After = book; _undo.Clear(); _redo.Clear(); }
        Workspace.OpenDocuments.Remove(side);
        Buffers.RemoveAll(b => b.Side == side);
        Project.Reviewed.Clear(); Workspace.Mode = Project.Before == null ? WorkMode.Edit : WorkMode.Compare;
        Workspace.ActiveSide = side;
        Workspace.ActivePath = book.Documents.FirstOrDefault()?.Path;
        Touch();
    }
    public SourceBuffer Open(BookSide side, string path)
    {
        var existing = Buffers.FirstOrDefault(b => b.Side == side && b.Path == path);
        if (existing != null) return existing;
        var book = BookFor(side) ?? throw new InvalidOperationException("Open a book first.");
        if (!book.Resources.TryGetValue(path, out var bytes)) throw new InvalidDataException("Resource no longer exists: " + path);
        var document = book.AllDocuments.FirstOrDefault(d => d.Path == path);
        var editable = side == BookSide.Revision && document != null;
        var buffer = new SourceBuffer(side, path, document?.Serialize() ?? Book.Decode(bytes), !editable);
        buffer.Inspect(book.IsEpub&&document!=null);Buffers.Add(buffer); return buffer;
    }
    public void UpdateDraft(SourceBuffer buffer, string source)
    {
        if (!Buffers.Contains(buffer)) throw new InvalidOperationException("Buffer belongs to another session.");
        var revision=buffer.Revision;buffer.Update(source, BookFor(buffer.Side)?.IsEpub == true);if(buffer.Revision!=revision)Touch();
    }
    public async Task ApplyDraftsAsync(CancellationToken ct = default)
    {
        var modified = Buffers.Where(b => b.Modified).Select(b=>(Buffer:b,Revision:b.Revision,Draft:b.Draft,Baseline:b.Baseline)).ToArray();
        if (modified.Length == 0) return;
        var after = Project.After ?? throw new InvalidOperationException("Open a revision first.");
        var snapshot = await CaptureAsync(ct);
        var staged = await Book.LoadBytesAsync(after.Name, snapshot.Bytes, after.SourcePath, ct);
        foreach (var buffer in modified)
        {
            if (after.GetDocumentSource(buffer.Buffer.Path) != buffer.Baseline)
                throw new InvalidOperationException("Draft conflict in " + buffer.Buffer.Path + "; reload or discard the draft.");
            try { await staged.ReplaceDocumentSourceAsync(buffer.Buffer.Path, buffer.Draft, ct); }
            catch (Exception ex) when (ex is XmlException or InvalidDataException)
            { throw new InvalidDataException(buffer.Buffer.Path + ": " + ex.Message, ex); }
        }
        ct.ThrowIfCancellationRequested();
        if(!ReferenceEquals(Project.After,after))throw new InvalidOperationException("The revision changed while applying drafts; retry with the current book.");
        _undo.Push(snapshot); _redo.Clear(); Project.After = staged; Project.Reviewed.Clear(); Touch();
        foreach (var buffer in modified) buffer.Buffer.CommitBaseline(staged.GetDocumentSource(buffer.Buffer.Path),buffer.Revision);
        RefreshCleanBuffers();
    }
    public async Task ReplaceChangeAsync(Comparison comparison, TextChange change, string replacement, CancellationToken ct = default)
    {
        if (HasDrafts) throw new InvalidOperationException("Apply or discard source drafts before correcting differences.");
        var after = Project.After ?? throw new InvalidOperationException("Open a revision first.");
        var snapshot = await CaptureAsync(ct);
        var staged = await Book.LoadBytesAsync(after.Name, snapshot.Bytes, after.SourcePath, ct);
        var fresh = ComparisonEngine.Compare(Project.Before!, staged, Project.Options, ct);
        var selected = fresh.Changes.FirstOrDefault(c => c.Fingerprint == change.Fingerprint)
            ?? throw new InvalidOperationException("This change is stale; compare again.");
        TextEditor.Replace(fresh.After, selected.AfterStart, selected.AfterLength, replacement);
        if(staged.IsEpub)
            foreach(var document in staged.AllDocuments.Where(d=>d.Dirty))SourceBuffer.ValidateXhtml(document.Serialize());
        ct.ThrowIfCancellationRequested(); _undo.Push(snapshot); _redo.Clear(); Project.After = staged;
        Project.Reviewed.Clear(); Touch(); RefreshCleanBuffers();
    }
    public void MarkReviewed(TextChange change, bool reviewed)
    {
        if (reviewed) Project.Reviewed.Add(change.Fingerprint); else Project.Reviewed.Remove(change.Fingerprint);
        Touch();
    }
    public void Touch() {ChangeVersion++;Dirty=true;Changed?.Invoke(this,EventArgs.Empty);}
    public void MarkSaved() {Dirty=false;Changed?.Invoke(this,EventArgs.Empty);}
    public bool MarkSaved(long expectedVersion)
    {
        if(expectedVersion!=ChangeVersion||HasDrafts)return false;
        MarkSaved();return true;
    }
    public async Task UndoAsync(CancellationToken ct = default) => await RestoreAsync(_undo, _redo, ct);
    public async Task RedoAsync(CancellationToken ct = default) => await RestoreAsync(_redo, _undo, ct);
    private async Task RestoreAsync(Stack<Snapshot> from, Stack<Snapshot> to, CancellationToken ct)
    {
        if (HasDrafts) throw new InvalidOperationException("Apply or discard drafts before Undo/Redo.");
        if (from.Count == 0 || Project.After == null) return;
        var previous = from.Peek();
        var staged = await Book.LoadBytesAsync(Project.After.Name, previous.Bytes, Project.After.SourcePath, ct);
        var current = await CaptureAsync(ct); ct.ThrowIfCancellationRequested();
        from.Pop(); to.Push(current); Project.After = staged; Project.Reviewed = new(previous.Reviewed); Touch(); RefreshCleanBuffers();
    }
    private async Task<Snapshot> CaptureAsync(CancellationToken ct) => new(await Project.After!.ExportBytesAsync(ct), [.. Project.Reviewed]);
    private void RefreshCleanBuffers()
    {
        foreach (var buffer in Buffers.Where(b => !b.Modified && b.Side == BookSide.Revision))
            if (Project.After?.Resources.TryGetValue(buffer.Path,out var bytes)==true)
                buffer.Accept(Project.After.AllDocuments.Any(d=>d.Path==buffer.Path)?Project.After.GetDocumentSource(buffer.Path):Book.Decode(bytes));
    }
    private sealed record Snapshot(byte[] Bytes, string[] Reviewed);
}
