using System.IO.Compression;
using System.Text.Json;

namespace BookProof.Core;

public sealed class ReviewProject
{
    public Book? Before { get; set; }
    public Book? After { get; set; }
    public byte[]? PdfBytes { get; set; }
    public string? PdfName { get; set; }
    public int PdfPage { get; set; } = 1;
    public PageMapping PageMapping { get; set; } = new();
    public CompareOptions Options { get; set; } = new();
    public ValidationProfile Profile { get; set; } = new();
    public HashSet<string> Reviewed { get; set; } = [];

    public async Task SaveAsync(string path)
    {
        var temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            await using (var output = File.Create(temp))
            using (var zip = new ZipArchive(output, ZipArchiveMode.Create))
            {
                var manifest = new ProjectManifest(1, Before?.Name, After?.Name, PdfName, PdfPage, Options, Profile, PageMapping, Reviewed);
                await Write("project.json", JsonSerializer.SerializeToUtf8Bytes(manifest, ValidationProfile.JsonOptions));
                if (Before != null) await Write("before.bin", await Before.ExportBytesAsync());
                if (After != null) await Write("after.bin", await After.ExportBytesAsync());
                if (Before is { IsEpub: false }) foreach (var (name, data) in Before.Resources) await Write("before-assets/" + name, data);
                if (After is { IsEpub: false }) foreach (var (name, data) in After.Resources) await Write("after-assets/" + name, data);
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
        if (manifest.Version != 1) throw new InvalidDataException("Unsupported project version.");
        var project = new ReviewProject { Options = manifest.Options, Profile = manifest.Profile, PageMapping = manifest.Mapping, Reviewed = manifest.Reviewed, PdfName = manifest.PdfName, PdfPage = manifest.PdfPage };
        if (manifest.BeforeName != null) project.Before = await Book.LoadBytesAsync(manifest.BeforeName, await Read("before.bin") ?? throw new InvalidDataException("Missing original book."));
        if (manifest.AfterName != null) project.After = await Book.LoadBytesAsync(manifest.AfterName, await Read("after.bin") ?? throw new InvalidDataException("Missing revision book."));
        foreach (var (prefix, book) in new[] { ("before-assets/", project.Before), ("after-assets/", project.After) })
            if (book is { IsEpub: false })
            {
                foreach (var entry in zip.Entries.Where(x => x.FullName.StartsWith(prefix) && !x.FullName.EndsWith('/')))
                    book.Resources[Book.NormalizePath(entry.FullName[prefix.Length..])] = (await Read(entry.FullName))!;
                await book.AttachStylesAsync();
            }
        project.PdfBytes = await Read("source.pdf");
        return project;
        async Task<byte[]?> Read(string name)
        {
            var entry = zip.GetEntry(name); if (entry == null) return null;
            await using var stream = entry.Open(); using var memory = new MemoryStream(); await stream.CopyToAsync(memory); return memory.ToArray();
        }
    }
    private sealed record ProjectManifest(int Version, string? BeforeName, string? AfterName, string? PdfName, int PdfPage, CompareOptions Options, ValidationProfile Profile, PageMapping Mapping, HashSet<string> Reviewed);
}
