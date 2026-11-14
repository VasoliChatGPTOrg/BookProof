using AngleSharp;
using AngleSharp.Dom;
using AngleSharp.Html.Parser;
using AngleSharp.Xhtml;

namespace BookProof.Core;

/// <summary>Local XHTML editing surface. Text operations retain existing inline nodes and IDs.</summary>
public sealed class DesignDocument : IDisposable
{
    private readonly IDocument _document;
    public IReadOnlyList<IElement> Blocks { get; }
    public DesignDocument(string source)
    {
        _document = new HtmlParser().ParseDocument(source);
        Blocks = _document.Body?.QuerySelectorAll("h1,h2,h3,h4,h5,h6,p,li,blockquote,pre,td,th,figcaption")
            .Where(e => !e.QuerySelectorAll("p,li,blockquote,pre,td,th").Any())
            .Where(e => !e.Ancestors<IElement>().Any(a => a.LocalName is "script" or "style" or "template" || a.HasAttribute("hidden")))
            .ToList() ?? [];
    }
    public string Source => "<?xml version=\"1.0\" encoding=\"utf-8\"?>\n" + _document.DocumentElement!.ToHtml(XhtmlMarkupFormatter.Instance);
    public static IEnumerable<IText> TextNodes(INode node)
    {
        foreach (var child in node.ChildNodes)
        {
            if (child is IText text) yield return text;
            else foreach (var descendant in TextNodes(child)) yield return descendant;
        }
    }
    public void ReplaceBlockText(IElement element, string value)
    {
        var nodes = TextNodes(element).ToArray(); var original = string.Concat(nodes.Select(n => n.Data));
        var prefix = 0;
        while (prefix < original.Length && prefix < value.Length && original[prefix] == value[prefix]) prefix++;
        var suffix = 0;
        while (suffix < original.Length-prefix && suffix < value.Length-prefix && original[^(suffix+1)] == value[^(suffix+1)]) suffix++;
        var removed = original.Length-prefix-suffix;
        var inserted = value.Substring(prefix, value.Length-prefix-suffix);
        if (removed == 0 && inserted.Length == 0) return;
        if (nodes.Length == 0) { element.AppendChild(_document.CreateTextNode(value)); return; }
        var offset = 0; var first = true;
        foreach (var node in nodes)
        {
            var length = node.Data.Length;
            if (removed == 0 && first && offset <= prefix && prefix <= offset+length)
            { node.Data = node.Data.Insert(prefix-offset, inserted); first = false; }
            else if (removed > 0 && offset < prefix+removed && offset+length > prefix)
            {
                var start = Math.Max(0,prefix-offset); var end = Math.Min(length,prefix+removed-offset);
                node.Data = node.Data[..start] + (first ? inserted : "") + node.Data[end..]; first = false;
            }
            offset += length;
        }
    }
    public void Dispose() => _document.Dispose();
}
