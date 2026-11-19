using System.Collections.Frozen;

namespace BookProof.Core.Markup;

public static class HtmlGrammar
{
    public static ImmutableArray<string> Headings { get; } = [ HtmlTags.Heading1, HtmlTags.Heading2, HtmlTags.Heading3, HtmlTags.Heading4, HtmlTags.Heading5, HtmlTags.Heading6 ];
    public static ImmutableArray<string> EditableInline { get; } = [
        HtmlTags.Span,
        HtmlTags.Emphasis,
        HtmlTags.Strong,
        HtmlTags.Bold,
        HtmlTags.Italic,
        HtmlTags.Underline,
        HtmlTags.Strikethrough,
        HtmlTags.Code,
        HtmlTags.Quote,
        HtmlTags.Superscript,
        HtmlTags.Subscript,
        HtmlTags.Small,
        HtmlTags.Abbr,
        HtmlTags.Cite
    ];
    public static ImmutableArray<string> Paragraphs { get; } = [ HtmlTags.Paragraph, .. Headings ];
    public static ImmutableArray<string> ResourceReferenceAttributes { get; } = [ MarkupAttributes.Src, MarkupAttributes.Href, MarkupAttributes.Poster, MarkupAttributes.Data ];
    public static FrozenSet<string> Phrasing { get; } = EditableInline.Concat( new[]
    {
        HtmlTags.Anchor, HtmlTags.Image, HtmlTags.LineBreak, HtmlTags.WordBreak, HtmlTags.Ruby,
        HtmlTags.RubyText, HtmlTags.RubyParenthesis, HtmlTags.Isolate, HtmlTags.Override
    } ).ToFrozenSet( StringComparer.Ordinal );
    public static FrozenSet<string> PhrasingParents { get; } = Phrasing.Concat( Paragraphs ).Concat( new[]
    {
        HtmlTags.Body,
        HtmlTags.Div,
        HtmlTags.Section,
        HtmlTags.Article,
        HtmlTags.Header,
        HtmlTags.Footer,
        HtmlTags.Main,
        HtmlTags.Aside,
        HtmlTags.Nav,
        HtmlTags.Blockquote,
        HtmlTags.ListItem,
        HtmlTags.TableCell,
        HtmlTags.TableHeader,
        HtmlTags.DescriptionTerm,
        HtmlTags.DescriptionDetail,
        HtmlTags.FigureCaption,
        HtmlTags.Figure
    } ).ToFrozenSet( StringComparer.Ordinal );
    public static FrozenSet<string> ProjectionBlocks { get; } = Paragraphs.Concat( new[]
    {
        HtmlTags.Div,
        HtmlTags.Section,
        HtmlTags.Article,
        HtmlTags.Header,
        HtmlTags.Footer,
        HtmlTags.Blockquote,
        HtmlTags.Aside,
        HtmlTags.ListItem,
        HtmlTags.DescriptionTerm,
        HtmlTags.DescriptionDetail,
        HtmlTags.Preformatted,
        HtmlTags.TableRow,
        HtmlTags.FigureCaption,
        HtmlTags.Figure,
        HtmlTags.Nav
    } ).ToFrozenSet( StringComparer.Ordinal );
    public static FrozenSet<string> RestrictedCompletions { get; } = new[]
    {
        HtmlTags.Html,
        HtmlTags.Head,
        HtmlTags.Body,
        HtmlTags.Title,
        HtmlTags.Meta,
        HtmlTags.Link,
        HtmlTags.Style,
        HtmlTags.ListItem,
        HtmlTags.DescriptionTerm,
        HtmlTags.DescriptionDetail,
        HtmlTags.Caption,
        HtmlTags.TableColumns,
        HtmlTags.TableColumn,
        HtmlTags.TableHead,
        HtmlTags.TableBody,
        HtmlTags.TableFoot,
        HtmlTags.TableRow,
        HtmlTags.TableCell,
        HtmlTags.TableHeader
    }.ToFrozenSet( StringComparer.Ordinal );
    public static ImmutableArray<string> DesignBlocks { get; } = [ .. Headings, HtmlTags.Paragraph, HtmlTags.ListItem, HtmlTags.Blockquote, HtmlTags.Preformatted, HtmlTags.TableCell, HtmlTags.TableHeader, HtmlTags.FigureCaption ];
    public static ImmutableArray<string> StyleBlocks { get; } = [ .. Paragraphs, HtmlTags.Blockquote ];
    public static FrozenSet<string> DesignExcludedContainers { get; } = new[] { HtmlTags.Script, HtmlTags.Style, HtmlTags.Template }.ToFrozenSet( StringComparer.Ordinal );
    public static FrozenSet<string> ProjectionExcludedContainers { get; } = DesignExcludedContainers.Concat( new[] { HtmlTags.Head, HtmlTags.Noscript } ).ToFrozenSet( StringComparer.Ordinal );
    public static FrozenSet<string> BoldElements { get; } = new[] { HtmlTags.Bold, HtmlTags.Strong }.ToFrozenSet( StringComparer.Ordinal );
    public static FrozenSet<string> ItalicElements { get; } = new[] { HtmlTags.Italic, HtmlTags.Emphasis, HtmlTags.Cite }.ToFrozenSet( StringComparer.Ordinal );
    public static string DesignBlockSelector { get; } = string.Join( ",", DesignBlocks );

    public static string TitleSelector { get; } = string.Join( ",", new[] { HtmlTags.Heading1, HtmlTags.Heading2, HtmlTags.Title } );

    private const string EventHandlerPrefix = "on";
    public const string StylesheetRelation = "stylesheet";
    public const string StylesheetLinks = HtmlTags.Link + "[" + MarkupAttributes.Rel + "~='" + StylesheetRelation + "'][" + MarkupAttributes.Href + "]";
    public const string InjectedDecoration = "[" + MarkupAttributes.DataBookproofInjected + "]";
    internal const string InjectedStyles = HtmlTags.Style + InjectedDecoration;
    internal const string NamedMetadata = HtmlTags.Meta + "[" + MarkupAttributes.Name + "]";
    internal const string CharsetMetadata = HtmlTags.Meta + "[" + MarkupAttributes.Charset + "]";
    internal const string HttpEquivMetadata = HtmlTags.Meta + "[" + MarkupAttributes.HttpEquiv + "]";
    internal const string LocalLinks = HtmlTags.Anchor + "[" + MarkupAttributes.Href + "]";
    internal const string StandaloneAssets = HtmlTags.Link + "[" + MarkupAttributes.Href + "]," + HtmlTags.Image + "[" + MarkupAttributes.Src + "]";

    internal static bool IsExecutableElement( string tag ) => tag is HtmlTags.Script or HtmlTags.Iframe or HtmlTags.Object or HtmlTags.Embed;

    /// <summary>Inline event handlers such as onclick run script, so profiles report them and completion never offers them.</summary>
    internal static bool IsEventHandlerAttribute( string name ) => name.StartsWith( EventHandlerPrefix, StringComparison.OrdinalIgnoreCase );

    public static bool CanCompleteChild( string? parent, string tag ) => parent switch
    {
        null => tag == HtmlTags.Html,
        HtmlTags.Html => tag is HtmlTags.Head or HtmlTags.Body,
        HtmlTags.Head => tag is HtmlTags.Title or HtmlTags.Meta or HtmlTags.Link or HtmlTags.Style,
        HtmlTags.UnorderedList or HtmlTags.OrderedList => tag == HtmlTags.ListItem,
        HtmlTags.DescriptionList => tag is HtmlTags.DescriptionTerm or HtmlTags.DescriptionDetail,
        HtmlTags.Table => tag is HtmlTags.Caption or HtmlTags.TableColumns or HtmlTags.TableHead or HtmlTags.TableBody or HtmlTags.TableFoot or HtmlTags.TableRow,
        HtmlTags.TableHead or HtmlTags.TableBody or HtmlTags.TableFoot => tag == HtmlTags.TableRow,
        HtmlTags.TableRow => tag is HtmlTags.TableHeader or HtmlTags.TableCell,
        HtmlTags.TableColumns => tag == HtmlTags.TableColumn,
        HtmlTags.Style or HtmlTags.Script or HtmlTags.Title or HtmlTags.Textarea => false,
        HtmlTags.Anchor => Phrasing.Contains( tag ) && tag != HtmlTags.Anchor,
        _ when Phrasing.Contains( parent ) || Paragraphs.Contains( parent ) => Phrasing.Contains( tag ),
        _ => !RestrictedCompletions.Contains( tag )
    };
}
