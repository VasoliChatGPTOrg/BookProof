namespace BookProof.Core;

public sealed partial class EditingSession
{
    public Task ModifyStyleAsync(NamedStyle style, CancellationToken ct = default)
    {
        var validated = BookStyles.Validate(style);
        return StyleTransactionAsync(book => BookStyles.Save(book, validated), ct);
    }

    private async Task StyleTransactionAsync(Action<Book> edit, CancellationToken ct)
    {
        var after = Project.After ?? throw new InvalidOperationException("Open a revision EPUB first.");
        var before = await CaptureAsync(ct);
        var staged = await Book.LoadBytesAsync(after.Name, before.Bytes, ct: ct);
        var modified = Buffers.Where(b => b.Modified).ToArray();
        foreach(var buffer in modified)
        {
            if(after.GetDocumentSource(buffer.Path) != buffer.Baseline) throw new InvalidOperationException("Draft conflict in " + buffer.Path);
            await staged.ReplaceDocumentSourceAsync(buffer.Path, buffer.Draft, ct);
        }
        // Valid drafts form a separate checkpoint: undoing a style must retain preceding text edits.
        var checkpoint = modified.Length == 0 ? before : new Snapshot(await staged.ExportBytesAsync(ct), [.. Project.Reviewed]);
        edit(staged);
        foreach(var document in staged.AllDocuments.Where(d => d.Dirty)) SourceBuffer.ValidateXhtml(document.Serialize());
        var committed = await Book.LoadBytesAsync(after.Name, await staged.ExportBytesAsync(ct), ct: ct);
        ct.ThrowIfCancellationRequested();
        if(modified.Length > 0) _undo.Push(before);
        _undo.Push(checkpoint); _redo.Clear(); Project.After=committed; Dirty=true;
        if(modified.Length > 0) Project.Reviewed.Clear();
        foreach(var buffer in modified) buffer.Accept(committed.GetDocumentSource(buffer.Path));
        RefreshCleanBuffers();
    }
}
