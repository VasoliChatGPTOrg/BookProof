using AngleSharp.Dom;

namespace BookProof.Core;

public static class Semantics
{
    public static bool HasType(IElement e, string type) => (e.GetAttribute("epub:type") ?? e.GetAttribute("type", "http://www.idpf.org/2007/ops") ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries).Contains(type);
    public static bool IsPage(IElement e) => HasType(e, "pagebreak") || (e.GetAttribute("role") ?? "").Split(' ').Contains("doc-pagebreak");
    public static bool IsNote(IElement e) => HasType(e, "footnote") || HasType(e, "endnote") || e.GetAttribute("role") is "doc-footnote" or "doc-endnote";
    public static bool IsNoteRef(IElement e) => HasType(e, "noteref") || e.GetAttribute("role") == "doc-noteref";
    public static bool IsBacklink(IElement e) => HasType(e, "backlink") || e.GetAttribute("role") == "doc-backlink";
    public static string PageLabel(IElement e) => e.GetAttribute("aria-label") ?? e.GetAttribute("title") ?? e.GetAttribute("data-page") ?? e.TextContent.Trim();
    public static string Key(string path, IElement e) => path + "#" + e.Id;
    public static IElement? ResolveLink(Book book, ContentDocument doc, string href, out ContentDocument? targetDoc)
    {
        targetDoc = null;
        if (Book.IsRemote(href)) return null;
        var parts = href.Split('#', 2);
        var targetPath = parts[0].Length == 0 ? doc.Path : Book.ResolvePath(doc.Path, parts[0]);
        targetDoc = book.AllDocuments.FirstOrDefault(x => x.Path == targetPath);
        return parts.Length == 2 ? targetDoc?.Dom.GetElementById(Uri.UnescapeDataString(parts[1])) : null;
    }
}

public sealed record PageMarker(string Key, string Label, string Document, int Position, int Order);
public sealed record PageCalibration(string MarkerKey, int PdfPage);
public sealed class PageMapping
{
    public int Offset { get; set; }
    public List<PageCalibration> Anchors { get; set; } = [];
    public int? Resolve(PageMarker marker, IReadOnlyList<PageMarker> pages)
    {
        var anchor = Anchors.Select(a => (a, p: pages.FirstOrDefault(p => p.Key == a.MarkerKey)))
            .Where(x => x.p != null && x.p.Order <= marker.Order).OrderByDescending(x => x.p!.Order).FirstOrDefault();
        if (anchor.p != null)
        {
            if (marker.Key == anchor.p.Key) return ValidIndex(anchor.a.PdfPage);
            if (int.TryParse(marker.Label, out var current) && int.TryParse(anchor.p.Label, out var start))
                return ValidIndex((long)anchor.a.PdfPage + current - start);
            return ValidIndex((long)anchor.a.PdfPage + marker.Order - anchor.p.Order);
        }
        return int.TryParse(marker.Label, out var printed) ? ValidIndex((long)printed + Offset) : null;
    }
    private static int? ValidIndex(long value) => value is >= 1 and <= int.MaxValue ? (int)value : null;
    public void Calibrate(PageMarker marker, int pdfPage)
    {
        Anchors.RemoveAll(x => x.MarkerKey == marker.Key);
        Anchors.Add(new PageCalibration(marker.Key, Math.Max(1, pdfPage)));
    }
}
