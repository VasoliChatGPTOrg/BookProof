using System.Collections.Frozen;

namespace Vipl.BookProof.Markup;

public static class HtmlTags
{
    public const string Html = "html";
    public const string Head = "head";
    public const string Title = "title";
    public const string Meta = "meta";
    public const string Link = "link";
    public const string Style = "style";
    public const string Body = "body";
    public const string Paragraph = "p";
    public const string Div = "div";
    public const string Span = "span";
    public const string Section = "section";
    public const string Article = "article";
    public const string Header = "header";
    public const string Footer = "footer";
    public const string Main = "main";
    public const string Nav = "nav";
    public const string Aside = "aside";
    public const string Heading1 = "h1";
    public const string Heading2 = "h2";
    public const string Heading3 = "h3";
    public const string Heading4 = "h4";
    public const string Heading5 = "h5";
    public const string Heading6 = "h6";
    public const string Anchor = "a";
    public const string Emphasis = "em";
    public const string Italic = "i";
    public const string Strong = "strong";
    public const string Bold = "b";
    public const string Small = "small";
    public const string Superscript = "sup";
    public const string Subscript = "sub";
    public const string LineBreak = "br";
    public const string HorizontalRule = "hr";
    public const string Blockquote = "blockquote";
    public const string Cite = "cite";
    public const string Quote = "q";
    public const string OrderedList = "ol";
    public const string UnorderedList = "ul";
    public const string ListItem = "li";
    public const string DescriptionList = "dl";
    public const string DescriptionTerm = "dt";
    public const string DescriptionDetail = "dd";
    public const string Figure = "figure";
    public const string FigureCaption = "figcaption";
    public const string Image = "img";
    public const string Table = "table";
    public const string TableHead = "thead";
    public const string TableBody = "tbody";
    public const string TableFoot = "tfoot";
    public const string TableRow = "tr";
    public const string TableHeader = "th";
    public const string TableCell = "td";
    public const string TableColumns = "colgroup";
    public const string TableColumn = "col";
    public const string Preformatted = "pre";
    public const string Code = "code";
    public const string Keyboard = "kbd";
    public const string Sample = "samp";
    public const string Variable = "var";
    public const string Abbr = "abbr";
    public const string Strikethrough = "s";
    public const string Underline = "u";
    public const string Ruby = "ruby";
    public const string RubyText = "rt";
    public const string RubyParenthesis = "rp";
    public const string WordBreak = "wbr";
    public const string Script = "script";
    public const string Template = "template";
    public const string Noscript = "noscript";
    public const string Textarea = "textarea";
    public const string Caption = "caption";
    public const string Isolate = "bdi";
    public const string Override = "bdo";
    public const string Svg = "svg";
    public const string SvgImage = "image";
    public const string Iframe = "iframe";
    public const string Object = "object";
    public const string Embed = "embed";
    public const string Base = "base";
    public const string Form = "form";
    public const string Area = "area";
    public const string Input = "input";
    public const string Parameter = "param";
    public const string MediaSource = "source";
    public const string Track = "track";
}

public static class MarkupAttributes
{
    public const string Id = "id";
    public const string Class = "class";
    public const string EventHandlerPrefix = "on";
    public const string Href = "href";
    public const string Src = "src";
    public const string Alt = "alt";
    public const string Title = "title";
    public const string Direction = "dir";
    public const string Lang = "lang";
    public const string XmlLang = "xml:lang";
    public const string EpubType = "epub:type";
    public const string Role = "role";
    public const string AriaLabel = "aria-label";
    public const string AriaLabelledby = "aria-labelledby";
    public const string AriaDescribedby = "aria-describedby";
    public const string AriaControls = "aria-controls";
    public const string AriaOwns = "aria-owns";
    public const string AriaFlowto = "aria-flowto";
    public const string AriaHidden = "aria-hidden";
    public const string Xmlns = "xmlns";
    public const string XmlnsEpub = "xmlns:epub";
    public const string Type = "type";
    public const string Rel = "rel";
    public const string Media = "media";
    public const string Charset = "charset";
    public const string Content = "content";
    public const string HttpEquiv = "http-equiv";
    public const string Name = "name";
    public const string Property = "property";
    public const string Refines = "refines";
    public const string UniqueIdentifier = "unique-identifier";
    public const string Prefix = "prefix";
    public const string Width = "width";
    public const string Height = "height";
    public const string Colspan = "colspan";
    public const string Rowspan = "rowspan";
    public const string Scope = "scope";
    public const string Headers = "headers";
    public const string For = "for";
    public const string Abbr = "abbr";
    public const string Span = "span";
    public const string Start = "start";
    public const string Reversed = "reversed";
    public const string Value = "value";
    public const string Style = "style";
    public const string Space = "space";
    public const string Hidden = "hidden";
    public const string DataPage = "data-page";
    public const string XmlBase = "xml:base";
    public const string DataBookproofInjected = "data-bookproof-injected";
    public const string DataBookproofGenerated = "data-bookproof-generated";
    public const string MediaType = "media-type";
    public const string MediaOverlay = "media-overlay";
    public const string FullPath = "full-path";
    public const string Idref = "idref";
    public const string Linear = "linear";
    public const string Toc = "toc";
    public const string Properties = "properties";
    public const string Version = "version";
    public const string Poster = "poster";
    public const string Data = "data";
}

/// <summary>The vocabulary of a generated bibliography: its DPUB-ARIA role, the value that marks it as generated and its CSL classes.</summary>
public static class BibliographySemantics
{
    public const string Role = "doc-bibliography";
    public const string Generated = "bibliography";
    public const string SectionClass = "bibliography";
    public const string LegacyGeneratedClass = "bookproof-generated-bibliography";
    public const string GeneratedContainers = HtmlTags.Section + ", " + HtmlTags.Div + "." + LegacyGeneratedClass;
    public const string BodyClass = "csl-bib-body";
    public const string EntryClass = "csl-entry";
    public const string BlockClass = "csl-block";
    public const string LeftMarginClass = "csl-left-margin";
    public const string RightInlineClass = "csl-right-inline";
    public const string IndentClass = "csl-indent";

    // The complete style attributes the citation formatter writes on a span of a generated bibliography.
    public const string NormalWeightStyle = "font-weight:normal";
    public const string UprightStyle = "font-style:normal";
    public const string SmallCapsStyle = "font-variant:small-caps";
    public const string UnderlineStyle = "text-decoration:underline";

    /// <summary>Whether the value is a complete style attribute written by the citation formatter.</summary>
    public static bool WritesInlineStyle( string value ) => value is NormalWeightStyle or UprightStyle or SmallCapsStyle or UnderlineStyle;

    /// <summary>
    /// The classes BookProof writes inside a generated bibliography: the section, its body and entries, and the CSL display
    /// classes of its entries. The reader's validation profile did not choose this vocabulary, so validation approves it there.
    /// </summary>
    public static readonly FrozenSet<string> GeneratedClasses = FrozenSet.Create( StringComparer.Ordinal,
        SectionClass, LegacyGeneratedClass, BodyClass, EntryClass, BlockClass, LeftMarginClass, RightInlineClass, IndentClass );

    public static bool IsGeneratedContainer( string tag, string? namespaceUri, string? marker, string? classes ) =>
        namespaceUri == XmlNamespaces.Xhtml && ( tag == HtmlTags.Section && marker == Generated ||
            tag == HtmlTags.Div && classes?.Split( [ ' ', '\t', '\n', '\f', '\r' ], StringSplitOptions.RemoveEmptyEntries ).Contains( LegacyGeneratedClass, StringComparer.Ordinal ) == true );
}

public static class EpubElements
{
    public const string Package = "package";
    public const string Rootfile = "rootfile";
    public const string Manifest = "manifest";
    public const string Metadata = "metadata";
    public const string Spine = "spine";
    public const string Item = "item";
    public const string Itemref = "itemref";
    public const string Reference = "reference";
    public const string Title = "title";
    public const string Creator = "creator";
    public const string Language = "language";
    public const string Identifier = "identifier";
    public const string Meta = "meta";
}

/// <summary>The names of the container's encryption file (EPUB 3.3, section 4.2.6.3.2) and the methods it states for obfuscated fonts.</summary>
public static class EncryptionNames
{
    public const string EncryptedData = "EncryptedData";
    public const string EncryptionMethod = "EncryptionMethod";
    public const string CipherReference = "CipherReference";
    public const string Algorithm = "Algorithm";
    public const string Uri = "URI";

    /// <summary>The obfuscation of the EPUB specification (section 4.4).</summary>
    public const string EpubObfuscation = "http://www.idpf.org/2008/embedding";

    /// <summary>The older obfuscation of Adobe's tools, which readers accept beside that of the specification.</summary>
    public const string AdobeObfuscation = "http://ns.adobe.com/pdf/enc#RC";
}

/// <summary>What a manifest item states about the content of its document (EPUB 3.3, section 5.6.2).</summary>
public static class ManifestProperties
{
    public const string MathMl = "mathml";
    public const string Svg = "svg";
    public const string Scripted = "scripted";
    public const string RemoteResources = "remote-resources";
}

public static class XmlNamespaces
{
    public const string Xhtml = "http://www.w3.org/1999/xhtml";
    public const string Xml = "http://www.w3.org/XML/1998/namespace";
    public const string Xmlns = "http://www.w3.org/2000/xmlns/";
    public const string Epub = "http://www.idpf.org/2007/ops";
    public const string Svg = "http://www.w3.org/2000/svg";
    public const string MathMl = "http://www.w3.org/1998/Math/MathML";
    public const string Package = "http://www.idpf.org/2007/opf";
    public const string Container = "urn:oasis:names:tc:opendocument:xmlns:container";
    public const string Ncx = "http://www.daisy.org/z3986/2005/ncx/";
    public const string Xlink = "http://www.w3.org/1999/xlink";
    public const string ExsltRegularExpressions = "http://exslt.org/regular-expressions";
    public const string DublinCore = "http://purl.org/dc/elements/1.1/";
    public const string DublinCorePrefix = "dc";
}
