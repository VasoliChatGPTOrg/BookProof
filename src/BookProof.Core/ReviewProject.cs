using System.IO.Compression;
using System.Text.Json;

namespace BookProof.Core;

public sealed class ReviewProject
{
    public Book? Before { get; set; }
    public Book? After { get; set; }
    public byte[]? PdfBytes { get; set; }
    public List<PdfVerification> PdfVerifications {get;set;}=[];
    public List<PdfReferenceRegion> PdfRegions {get;set;}=[];
    public string? PdfName { get; set; }
    public int PdfPage { get; set; } = 1;
    public PageMapping PageMapping { get; set; } = new();
    public CompareOptions Options { get; set; } = new();
    public ValidationProfile Profile { get; set; } = new();
    public HashSet<string> Reviewed { get; set; } = [];
    public WorkspaceState Workspace { get; set; }=new();
    public List<string> LoadWarnings { get; }=[];

    public async Task SaveAsync(string path)
    {
        var temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            await using (var output = File.Create(temp))
            using (var zip = new ZipArchive(output, ZipArchiveMode.Create))
            {
                var workspace=WorkspaceState.Restore(Workspace,Before,After,PdfBytes!=null);
                var manifest = new ProjectManifest(2, Before?.Name, After?.Name, PdfName, PdfPage, Options, Profile, PageMapping, Reviewed,JsonSerializer.SerializeToElement(workspace,ValidationProfile.JsonOptions),PdfRegions,PdfVerifications);
                await Write("project.json", JsonSerializer.SerializeToUtf8Bytes(manifest, ValidationProfile.JsonOptions));
                if (Before != null) await Write("before.bin", await Before.ExportBytesAsync());
                if (After != null) await Write("after.bin", await After.ExportBytesAsync());
                if (Before is { IsEpub: false }) foreach (var (name, data) in Before.Resources.Where(r=>r.Key!=Before.Documents[0].Path)) await Write("before-assets/" + name, data);
                if (After is { IsEpub: false }) foreach (var (name, data) in After.Resources.Where(r=>r.Key!=After.Documents[0].Path)) await Write("after-assets/" + name, data);
                if (PdfBytes != null) await Write("source.pdf", PdfBytes);
                async Task Write(string name, byte[] data)
                {
                    var entry = zip.CreateEntry(name, name == "project.json" ? CompressionLevel.Optimal : CompressionLevel.NoCompression);
                    await using var stream = entry.Open(); await stream.WriteAsync(data);
                }
            }
            File.Move(temp, path, true);
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }

    public static async Task<ReviewProject> LoadAsync(string path)
    {
        using var zip = ZipFile.OpenRead(path);
        if (zip.Entries.Sum(x => x.Length) > 1536L * 1024 * 1024) throw new InvalidDataException("Project exceeds the decompressed size limit.");
        var json = await Read("project.json") ?? throw new InvalidDataException("Not a BookProof project.");
        var manifest = JsonSerializer.Deserialize<ProjectManifest>(json, ValidationProfile.JsonOptions) ?? throw new InvalidDataException("Invalid project manifest.");
        if (manifest.Version is not (1 or 2)) throw new InvalidDataException("Unsupported project version.");
        var project = new ReviewProject { Options = manifest.Options, Profile = manifest.Profile, PdfVerifications=manifest.PdfVerifications?.Where(v=>v!=null).ToList()??[], PdfRegions=manifest.PdfRegions?.Where(r=>r!=null).ToList()??[], PageMapping = manifest.Mapping, Reviewed = manifest.Reviewed, PdfName = manifest.PdfName, PdfPage = manifest.PdfPage };
        if (manifest.BeforeName != null) project.Before = await LoadBook(manifest.BeforeName,"before.bin","before-assets/");
        if (manifest.AfterName != null) project.After = await LoadBook(manifest.AfterName,"after.bin","after-assets/");
        foreach (var (prefix, book) in new[] { ("before-assets/", project.Before), ("after-assets/", project.After) })
            if (book is { IsEpub: false })
            {
                foreach (var entry in zip.Entries.Where(x => x.FullName.StartsWith(prefix) && !x.FullName.EndsWith('/')))
                {
                    var resource=Book.NormalizePath(entry.FullName[prefix.Length..]);
                    if(resource!=book.Documents[0].Path)book.Resources[resource] = (await Read(entry.FullName))!;
                }
                await book.AttachStylesAsync();
            }
        project.PdfBytes = await Read("source.pdf");
        WorkspaceState? saved=null;
        if(manifest.Workspace is {ValueKind:JsonValueKind.Object} settings)
        {
            try
            {
                saved=settings.Deserialize<WorkspaceState>(ValidationProfile.JsonOptions);
                if(saved?.Version!=WorkspaceState.CurrentVersion)project.LoadWarnings.Add("Unsupported workspace settings version; default views were restored.");
            }
            catch(JsonException) { project.LoadWarnings.Add("Invalid workspace settings; default views were restored."); }
        }
        else if(manifest.Workspace is {ValueKind:not JsonValueKind.Null})project.LoadWarnings.Add("Invalid workspace settings; default views were restored.");
        project.Workspace=WorkspaceState.Restore(saved,project.Before,project.After,project.PdfBytes!=null);
        return project;
        async Task<Book> LoadBook(string name,string binary,string assets)
        {
            var bytes=await Read(binary)??throw new InvalidDataException("Missing book: "+name);
            if(manifest.Version==1&&!name.EndsWith(".epub",StringComparison.OrdinalIgnoreCase)&&
                await Read(assets+Book.NormalizePath(name)) is {} original)
            {
                try
                {
                    // Older writers re-encoded untouched HTML without updating its declaration.
                    if(new System.Text.UTF8Encoding(false,true).GetString(bytes)==Book.Decode(original))bytes=original;
                }
                catch(Exception ex) when(ex is System.Text.DecoderFallbackException or ArgumentException) { }
            }
            return await Book.LoadBytesAsync(name,bytes);
        }
        async Task<byte[]?> Read(string name)
        {
            var entry = zip.GetEntry(name); if (entry == null) return null;
            await using var stream = entry.Open(); using var memory = new MemoryStream(); await stream.CopyToAsync(memory); return memory.ToArray();
        }
    }
    private sealed record ProjectManifest(int Version, string? BeforeName, string? AfterName, string? PdfName, int PdfPage, CompareOptions Options, ValidationProfile Profile, PageMapping Mapping, HashSet<string> Reviewed,JsonElement? Workspace=null,List<PdfReferenceRegion>? PdfRegions=null,List<PdfVerification>? PdfVerifications=null);
}
