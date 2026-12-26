using System.Collections.Frozen;

namespace Vipl.BookProof.Markup;

public static class HtmlGrammar
{
    /// <summary>ARIA roles that remove an element's own semantics, such as a decorative image.</summary>
    public static ImmutableArray<string> PresentationRoles { get; } = [ "presentation", "none" ];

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
        HtmlTags.Keyboard,
        HtmlTags.Sample,
        HtmlTags.Quote,
        HtmlTags.Superscript,
        HtmlTags.Subscript,
        HtmlTags.Small,
        HtmlTags.Abbr,
        HtmlTags.Cite
    ];
    public static ImmutableArray<string> Paragraphs { get; } = [ HtmlTags.Paragraph, .. Headings ];
    public static ImmutableArray<string> ResourceReferenceAttributes { get; } = [ MarkupAttributes.Src, MarkupAttributes.Href, MarkupAttributes.Poster, MarkupAttributes.Data ];

    /// <summary>Attributes whose value lists IDs in the same document.</summary>
    public static ImmutableArray<string> IdListAttributes { get; } = [
        MarkupAttributes.AriaLabelledby,
        MarkupAttributes.AriaDescribedby,
        MarkupAttributes.AriaControls,
        MarkupAttributes.AriaOwns,
        MarkupAttributes.AriaFlowto,
        MarkupAttributes.Headers,
        MarkupAttributes.For
    ];

    public static FrozenSet<string> Phrasing { get; } = Set( [ .. EditableInline,
        HtmlTags.Anchor,
        HtmlTags.Image,
        HtmlTags.LineBreak,
        HtmlTags.WordBreak,
        HtmlTags.Ruby,
        HtmlTags.RubyText,
        HtmlTags.RubyParenthesis,
        HtmlTags.Isolate,
        HtmlTags.Override ] );

    /// <summary>Elements that HTML writes without an end tag, because they never have content.</summary>
    public static FrozenSet<string> VoidElements { get; } = Set( [ HtmlTags.Area,
        HtmlTags.Base,
        HtmlTags.LineBreak,
        HtmlTags.TableColumn,
        HtmlTags.Embed,
        HtmlTags.HorizontalRule,
        HtmlTags.Image,
        HtmlTags.Input,
        HtmlTags.Link,
        HtmlTags.Meta,
        HtmlTags.Parameter,
        HtmlTags.MediaSource,
        HtmlTags.Track,
        HtmlTags.WordBreak ] );

    /// <summary>Elements whose text is code, keyboard input, program output or a variable name rather than prose; text corrections skip them.</summary>
    public static FrozenSet<string> ComputerText { get; } = Set( [ HtmlTags.Code, HtmlTags.Keyboard, HtmlTags.Sample, HtmlTags.Variable ] );

    /// <summary>Sectioning, list, description and figure elements that hold flow content.</summary>
    public static ImmutableArray<string> FlowContainers { get; } = [
        HtmlTags.Div,
        HtmlTags.Section,
        HtmlTags.Article,
        HtmlTags.Header,
        HtmlTags.Footer,
        HtmlTags.Aside,
        HtmlTags.Nav,
        HtmlTags.Blockquote,
        HtmlTags.ListItem,
        HtmlTags.DescriptionTerm,
        HtmlTags.DescriptionDetail,
        HtmlTags.FigureCaption,
        HtmlTags.Figure
    ];
    /// <summary>Containers whose children may be separated by a thematic break: the body and sectioning or grouping blocks.</summary>
    public static FrozenSet<string> ThematicBreakParents { get; } = Set( [ HtmlTags.Body, HtmlTags.Main, HtmlTags.Div, HtmlTags.Section, HtmlTags.Article,
        HtmlTags.Header, HtmlTags.Footer, HtmlTags.Aside, HtmlTags.Nav, HtmlTags.Blockquote ] );

    /// <summary>Sectioning and grouping containers whose child paragraphs are running body text, unlike lists, tables, quotations and asides.</summary>
    public static FrozenSet<string> RunningTextContainers { get; } = Set( [ HtmlTags.Body, HtmlTags.Main, HtmlTags.Section, HtmlTags.Article, HtmlTags.Div ] );

    public static FrozenSet<string> PhrasingParents { get; } = Set( [ .. Phrasing, .. Paragraphs, .. FlowContainers, HtmlTags.Body, HtmlTags.Main, HtmlTags.TableCell, HtmlTags.TableHeader ] );
    public static FrozenSet<string> ProjectionBlocks { get; } = Set( [ .. Paragraphs, .. FlowContainers, HtmlTags.Preformatted, HtmlTags.TableRow ] );
    private static FrozenSet<string> RestrictedCompletions { get; } = Set( [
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
    ] );
    public static ImmutableArray<string> DesignBlocks { get; } = [ .. Headings, HtmlTags.Paragraph, HtmlTags.ListItem, HtmlTags.Blockquote, HtmlTags.Preformatted, HtmlTags.TableCell, HtmlTags.TableHeader, HtmlTags.FigureCaption ];
    public static ImmutableArray<string> ContextParagraphContainers { get; } = [ HtmlTags.Div, HtmlTags.Section, HtmlTags.Article, HtmlTags.Aside,
        HtmlTags.Main, HtmlTags.Header, HtmlTags.Footer, HtmlTags.Blockquote, HtmlTags.TableCell, HtmlTags.TableHeader ];
    public static ImmutableArray<string> ContextTextBlocks { get; } = [ .. DesignBlocks, HtmlTags.DescriptionTerm, HtmlTags.DescriptionDetail, HtmlTags.Caption ];
    public static ImmutableArray<string> StyleBlocks { get; } = [ .. Paragraphs, HtmlTags.Blockquote ];
    public static FrozenSet<string> DesignExcludedContainers { get; } = Set( [ HtmlTags.Script, HtmlTags.Style, HtmlTags.Template ] );
    public static FrozenSet<string> DesignSupportedElements { get; } = Set( [ .. Phrasing,
        .. FlowContainers,
        .. DesignBlocks,
        HtmlTags.Body,
        HtmlTags.Main,
        HtmlTags.Table,
        HtmlTags.TableHead,
        HtmlTags.TableBody,
        HtmlTags.TableFoot,
        HtmlTags.TableRow,
        HtmlTags.Caption,
        HtmlTags.DescriptionList,
        HtmlTags.OrderedList,
        HtmlTags.UnorderedList,
        HtmlTags.HorizontalRule ] );
    public static FrozenSet<string> ProjectionExcludedContainers { get; } = Set( [ .. DesignExcludedContainers, HtmlTags.Head, HtmlTags.Noscript ] );
    public static FrozenSet<string> BoldElements { get; } = Set( [ HtmlTags.Bold, HtmlTags.Strong ] );
    public static FrozenSet<string> SemanticTextRoles { get; } = Set( [ HtmlTags.Strong, HtmlTags.Emphasis, HtmlTags.Code, HtmlTags.Abbr, HtmlTags.Cite, HtmlTags.Quote, HtmlTags.Blockquote, HtmlTags.Anchor ] );
    public static FrozenSet<string> ItalicElements { get; } = Set( [ HtmlTags.Italic, HtmlTags.Emphasis, HtmlTags.Cite ] );
    public static string DesignBlockSelector { get; } = string.Join( ",", DesignBlocks );

    public static string TitleSelector { get; } = string.Join( ",", new[] { HtmlTags.Heading1, HtmlTags.Heading2, HtmlTags.Title } );

    private const string EventHandlerPrefix = "on";
    public const string StylesheetRelation = "stylesheet";
    public const string IconRelation = "icon";
    public const string TableColumnScope = "col";
    public const string TableRowScope = "row";
    public const string StylesheetLinks = HtmlTags.Link + "[" + MarkupAttributes.Rel + "~='" + StylesheetRelation + "'][" + MarkupAttributes.Href + "]";
    public const string InjectedDecoration = "[" + MarkupAttributes.DataBookproofInjected + "]";
    public const string InjectedStyles = HtmlTags.Style + InjectedDecoration;
    public const string NamedMetadata = HtmlTags.Meta + "[" + MarkupAttributes.Name + "]";
    public const string IdentifiedElements = "[" + MarkupAttributes.Id + "]";
    public const string CharsetMetadata = HtmlTags.Meta + "[" + MarkupAttributes.Charset + "]";
    public const string HttpEquivMetadata = HtmlTags.Meta + "[" + MarkupAttributes.HttpEquiv + "]";
    public const string LocalLinks = HtmlTags.Anchor + "[" + MarkupAttributes.Href + "]";
    public const string StandaloneAssets = HtmlTags.Link + "[" + MarkupAttributes.Href + "]," + HtmlTags.Image + "[" + MarkupAttributes.Src + "]";

    public static bool IsExecutableElement( string tag ) => tag is HtmlTags.Script or HtmlTags.Iframe or HtmlTags.Object or HtmlTags.Embed;

    /// <summary>Inline event handlers such as onclick run script, so profiles report them and completion never offers them.</summary>
    public static bool IsEventHandlerAttribute( string name ) => name.StartsWith( EventHandlerPrefix, StringComparison.OrdinalIgnoreCase );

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

    private static FrozenSet<string> Set( IEnumerable<string> names ) => names.ToFrozenSet( StringComparer.Ordinal );
}
