using AngleSharp;
using AngleSharp.Dom;
using AngleSharp.Css;
using AngleSharp.Css.Dom;
using AngleSharp.Html.Parser;
using AngleSharp.Xhtml;
using System.Xml;

namespace BookProof.Core;

/// <summary>Local XHTML editing surface. Text operations retain existing inline nodes and IDs.</summary>
public sealed class DesignDocument : IDisposable
{
    private readonly IDocument _document;
    private readonly Dictionary<int,int> _sourceEnds;
    private readonly string _source;
    public IReadOnlyList<IElement> Blocks { get; }
    public DesignDocument(string source, Book? book = null, string? path = null)
    {
        _source=source;
        _document = new HtmlParser(new HtmlParserOptions { IsKeepingSourceReferences=true }, BrowsingContext.New(Configuration.Default.WithCss())).ParseDocument(source);
        _sourceEnds=ReadSourceEnds(source);
        Blocks = GetBlocks(_document);
        if(book != null && path != null)
            foreach(var link in _document.QuerySelectorAll("link[rel~='stylesheet'][href]"))
            {
                var href=link.GetAttribute("href")!;
                if(Book.IsRemote(href))continue;
                var resource=Book.ResolvePath(path,href);
                if(!book.Resources.TryGetValue(resource,out var bytes))continue;
                var style=_document.CreateElement("style");style.SetAttribute("data-bookproof-injected",resource);style.TextContent=Book.Decode(bytes);_document.Head?.AppendChild(style);
            }
    }
    internal static IReadOnlyList<IElement> GetBlocks(IDocument document) => document.Body?.QuerySelectorAll("h1,h2,h3,h4,h5,h6,p,li,blockquote,pre,td,th,figcaption")
            .Where(e => !e.QuerySelectorAll("h1,h2,h3,h4,h5,h6,p,li,blockquote,pre,td,th,figcaption").Any())
            .Where(e => !e.Ancestors<IElement>().Any(a => a.LocalName is "script" or "style" or "template" || a.HasAttribute("hidden")))
            .ToList() ?? [];

    public IReadOnlyDictionary<string,string> Formatting(IElement element)
    {
        var css=_document.DefaultView?.GetComputedStyle(element);
        return css?.ToDictionary(p => p.Name,p => p.Value,StringComparer.Ordinal) ?? [];
    }
    public string Source
    {
        get
        {
            using var clone=(IDocument)_document.Clone(true);
            foreach(var style in clone.QuerySelectorAll("[data-bookproof-injected]"))style.Remove();
            return "<?xml version=\"1.0\" encoding=\"utf-8\"?>\n" + clone.DocumentElement!.ToHtml(ContentDocument.Formatter);
        }
    }
    public int? BlockAtSourceOffset(int offset)
    {
        for(var i=0;i<Blocks.Count;i++)
            if(Blocks[i].SourceReference?.Position.Index is {} start && start<=offset && _sourceEnds.TryGetValue(start,out var end) && offset<end)return i;
        return null;
    }
    public int? BlockAtAnchor(string? elementId,int? sourceOffset)
    {
        if(sourceOffset is {} offset&&BlockAtSourceOffset(offset) is {} sourceBlock)return sourceBlock;
        var target=string.IsNullOrEmpty(elementId)?null:_document.GetElementById(elementId);
        if(target==null)return null;
        for(var i=0;i<Blocks.Count;i++)
            if(Blocks[i]==target||target.Ancestors<IElement>().Contains(Blocks[i])||Blocks[i].Ancestors<IElement>().Contains(target))return i;
        return null;
    }
    public DocumentLocation LocationAtSource(BookSide side,string path,int sourceOffset)
    {
        var offset=Math.Clamp(sourceOffset,0,_source.Length);
        if(BlockAtSourceOffset(offset) is not {} index)return new(side,path){SourceOffset=offset};
        var block=Blocks[index];var start=block.SourceReference!.Position.Index;
        using var prefix=new HtmlParser().ParseDocument(_source[start..offset]);
        var textOffset=Math.Clamp(prefix.Body?.TextContent.Length??0,0,block.TextContent.Length);
        return new(side,path,string.IsNullOrEmpty(block.Id)?null:block.Id,textOffset){SourceOffset=offset,BlockIndex=index};
    }
    private static Dictionary<int,int> ReadSourceEnds(string source)
    {
        var result=new Dictionary<int,int>();var lines=new List<int>{0};
        for(var i=0;i<source.Length;i++)if(source[i]=='\n')lines.Add(i+1);
        var stack=new Stack<int>();
        try
        {
            using var reader=XmlReader.Create(new StringReader(source),new XmlReaderSettings { DtdProcessing=DtdProcessing.Ignore, XmlResolver=null });
            while(reader.Read())
            {
                if(reader.NodeType is not (XmlNodeType.Element or XmlNodeType.EndElement))continue;
                var info=(IXmlLineInfo)reader;var name=lines[info.LineNumber-1]+info.LinePosition-1;
                var start=source.LastIndexOf('<',Math.Min(name,source.Length-1));
                if(reader.NodeType==XmlNodeType.Element&&!reader.IsEmptyElement){stack.Push(start);continue;}
                var opening=reader.NodeType==XmlNodeType.Element?start:stack.Pop();
                var quote='\0';var end=start;
                for(;end<source.Length;end++)
                {
                    var c=source[end];
                    if(quote!='\0'){if(c==quote)quote='\0';}
                    else if(c is '\'' or '"')quote=c;
                    else if(c=='>')break;
                }
                result[opening]=end+1;
            }
        }
        catch(XmlException){result.Clear();}
        return result;
    }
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
