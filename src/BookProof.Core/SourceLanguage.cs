using System.Text.Json.Serialization;
using System.Xml;

namespace BookProof.Core;

public enum LanguageMode { Tag,Inherit,Unknown }
public sealed record LanguageSetting(LanguageMode Mode,string? Tag=null);
public sealed record SourceLanguageTarget([property:JsonIgnore]string Source,int Offset,int End,string Name,string LocalName,string? Language,string? XmlLanguage,string? InheritedLanguage,bool Document,int Line,int Column,string? Id)
{
    public override string ToString()=>Name+" at source offset "+Offset;
}

/// <summary>Patch only the chosen XHTML element's language attributes, retaining all other source bytes.</summary>
public static class SourceLanguage
{
    private const string Xhtml="http://www.w3.org/1999/xhtml",Xml="http://www.w3.org/XML/1998/namespace";
    private sealed record Attribute(string Name,int Start,int End,int ValueStart,int ValueLength);
    private sealed record Element(int Start,int OpenEnd,int End,string Name,string Local,string Namespace,string? Language,string? XmlLanguage,string? Inherited,Attribute[] Attributes,int Line,int Column,string? Id)
    {internal string? Effective=>Language??XmlLanguage??Inherited;}
    public static SourceLanguageTarget Describe(string source,int anchor,int active,bool document=false,CancellationToken ct=default)
    {
        if(anchor<0||active<0||anchor>source.Length||active>source.Length)throw new InvalidDataException("The source selection is out of date.");
        var elements=Read(source,ct);var target=document?elements.Where(element=>element.Local=="html"&&element.Namespace==Xhtml).OrderByDescending(element=>element.End-element.Start).First():elements.Where(element=>element.Start<=Math.Min(anchor,active)&&element.End>=Math.Max(anchor,active)&&(active<element.End||active!=anchor)).OrderBy(element=>element.End-element.Start).FirstOrDefault();
        if(target==null||target.Namespace!=Xhtml)throw new InvalidDataException("Choose an XHTML element or the current XHTML document.");
        return new(source,target.Start,target.End,target.Name,target.Local,target.Language,target.XmlLanguage,target.Inherited,document,target.Line,target.Column,target.Id);
    }
    public static SourceCleanupPreview Preview(string source,SourceLanguageTarget target,LanguageSetting setting,ValidationProfile profile,CancellationToken ct=default)
    {
        if(source!=target.Source)throw new InvalidOperationException("The source changed. Reopen the language dialog for the current target.");profile.ValidateConfiguration();
        if(!Enum.IsDefined(setting.Mode))throw new InvalidDataException("Choose Tag, Inherit or Unknown language.");
        var value=setting.Mode==LanguageMode.Inherit?null:setting.Mode==LanguageMode.Unknown?"":LanguageTag.Normalize(setting.Tag??"");
        var elements=Read(source,ct);var element=elements.SingleOrDefault(element=>element.Start==target.Offset&&element.End==target.End&&element.Name==target.Name&&element.Namespace==Xhtml)??throw new InvalidDataException("The language target is no longer available.");
        if(target.Document&&element.Start!=elements.Min(item=>item.Start))throw new InvalidDataException("The document-language target is out of date.");
        if(value!=null&&(!profile.AllowedElements.Contains(element.Local)||!profile.AllowedAttributes.Contains("lang")||!profile.AllowedAttributes.Contains("xml:lang")))throw new InvalidDataException("The active profile does not permit both language attributes on this element. Inherit can remove existing language attributes.");
        var changes=new List<SourceCleanupChange>();var missing=new List<string>();
        foreach(var name in new[]{"lang","xml:lang"})
        {
            var attribute=element.Attributes.SingleOrDefault(attribute=>attribute.Name==name);
            if(attribute==null){if(value!=null)missing.Add(name);continue;}
            var start=value==null?attribute.Start:attribute.ValueStart;var length=value==null?attribute.End-attribute.Start:attribute.ValueLength;var before=source.Substring(start,length);var after=value??"";
            if(before!=after)changes.Add(new(start,length,before,after,value==null?"Inherit language":"Set language"));
        }
        if(missing.Count>0)
        {
            var position=element.OpenEnd-1;if(source[position-1]=='/')position--;var attributes=string.Concat(missing.Select(name=>" "+name+"=\""+value+"\""));changes.Add(new(position,0,"",attributes,"Set language"));
        }
        changes=changes.OrderBy(change=>change.Start).ToList();var result=source;foreach(var change in changes.AsEnumerable().Reverse()){ct.ThrowIfCancellationRequested();result=result.Remove(change.Start,change.Length).Insert(change.Start,change.After);}
        SourceBuffer.ValidateXhtml(result);return new(source,result,changes);
    }
    private static List<Element> Read(string source,CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();var lines=new List<int>{0};for(var index=0;index<source.Length;index++)if(source[index]=='\r'){if(index+1<source.Length&&source[index+1]=='\n')index++;lines.Add(index+1);}else if(source[index]=='\n')lines.Add(index+1);
        using var reader=XmlReader.Create(new StringReader(source),new XmlReaderSettings {DtdProcessing=DtdProcessing.Ignore,XmlResolver=null});var stack=new Stack<Element>();var elements=new List<Element>();var roots=0;
        int Offset(){var info=(IXmlLineInfo)reader;return lines[info.LineNumber-1]+info.LinePosition-1;}
        while(reader.Read())
        {
            ct.ThrowIfCancellationRequested();if(reader.NodeType==XmlNodeType.Element)
            {
                if(reader.Depth==0){roots++;if(reader.LocalName!="html"||reader.NamespaceURI!=Xhtml)throw new InvalidDataException("Language editing requires an XHTML html root.");}
                var line=((IXmlLineInfo)reader).LineNumber;var column=((IXmlLineInfo)reader).LinePosition-1;var id=reader.GetAttribute("id");var start=Offset()-1;var end=SourceFormatting.TagEnd(source,start);var language=reader.GetAttribute("lang","");var xmlLanguage=reader.GetAttribute("lang",Xml);var attributes=new List<Attribute>();var inherited=stack.TryPeek(out var parent)?parent.Effective:null;
                for(var index=0;index<reader.AttributeCount;index++)
                {
                    reader.MoveToAttribute(index);if(reader.Name!="lang"&&!(reader.LocalName=="lang"&&reader.NamespaceURI==Xml))continue;
                    var attributeStart=Offset();var value=attributeStart+reader.Name.Length;while(char.IsWhiteSpace(source[value]))value++;value++;while(char.IsWhiteSpace(source[value]))value++;var quote=source[value++];var finish=source.IndexOf(quote,value);attributes.Add(new(reader.Name,attributeStart,finish+1,value,finish-value));
                }
                reader.MoveToElement();var element=new Element(start,end,end,reader.Name,reader.LocalName,reader.NamespaceURI,language,xmlLanguage,inherited,attributes.ToArray(),line,column,id);if(reader.IsEmptyElement)elements.Add(element);else stack.Push(element);
            }
            else if(reader.NodeType==XmlNodeType.EndElement){var element=stack.Pop();elements.Add(element with {End=SourceFormatting.TagEnd(source,Offset()-2)});}
        }
        if(roots!=1)throw new InvalidDataException("Language editing requires one XHTML document root.");return elements;
    }
}
