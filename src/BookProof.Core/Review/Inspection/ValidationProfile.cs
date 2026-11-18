using System.Text.Json;

namespace BookProof.Core;

public sealed class ValidationProfile
{
    public void ValidateConfiguration()
    {
        foreach ( var ( name, values ) in new[]
        {
            ( nameof( AllowedElements ), AllowedElements ),
            ( nameof( AllowedClasses ), AllowedClasses ),
            ( nameof( AllowedCssProperties ), AllowedCssProperties ),
            ( nameof( AllowedMetadata ), AllowedMetadata ),
            ( nameof( AllowedMetadataProperties ), AllowedMetadataProperties ),
            ( nameof( AllowedAttributes ), AllowedAttributes )
        } )
        {
            if ( values is null )
            {
                throw new InvalidDataException( ErrorText.Format( ErrorText.TheValidationProfileIsMissing, name ) );
            }
        }
    }

    public HashSet<string> AllowedElements { get; set; } = [
        HtmlTags.Html,
        HtmlTags.Head,
        HtmlTags.Title,
        HtmlTags.Meta,
        HtmlTags.Link,
        HtmlTags.Style,
        HtmlTags.Body,
        HtmlTags.Paragraph,
        HtmlTags.Div,
        HtmlTags.Span,
        HtmlTags.Section,
        HtmlTags.Article,
        HtmlTags.Header,
        HtmlTags.Footer,
        HtmlTags.Main,
        HtmlTags.Nav,
        HtmlTags.Aside,
        HtmlTags.Heading1,
        HtmlTags.Heading2,
        HtmlTags.Heading3,
        HtmlTags.Heading4,
        HtmlTags.Heading5,
        HtmlTags.Heading6,
        HtmlTags.Anchor,
        HtmlTags.Emphasis,
        HtmlTags.Italic,
        HtmlTags.Strong,
        HtmlTags.Bold,
        HtmlTags.Small,
        HtmlTags.Superscript,
        HtmlTags.Subscript,
        HtmlTags.LineBreak,
        HtmlTags.HorizontalRule,
        HtmlTags.Blockquote,
        HtmlTags.Cite,
        HtmlTags.Quote,
        HtmlTags.OrderedList,
        HtmlTags.UnorderedList,
        HtmlTags.ListItem,
        HtmlTags.DescriptionList,
        HtmlTags.DescriptionTerm,
        HtmlTags.DescriptionDetail,
        HtmlTags.Figure,
        HtmlTags.FigureCaption,
        HtmlTags.Image,
        HtmlTags.Table,
        HtmlTags.TableHead,
        HtmlTags.TableBody,
        HtmlTags.TableFoot,
        HtmlTags.TableRow,
        HtmlTags.TableHeader,
        HtmlTags.TableCell,
        HtmlTags.TableColumns,
        HtmlTags.TableColumn,
        HtmlTags.Preformatted,
        HtmlTags.Code,
        HtmlTags.Abbr,
        HtmlTags.Strikethrough,
        HtmlTags.Underline,
        HtmlTags.Ruby,
        HtmlTags.RubyText,
        HtmlTags.RubyParenthesis,
        HtmlTags.WordBreak
    ];
    public HashSet<string> AllowedClasses { get; set; } = [
        "title",
        "subtitle",
        "author",
        "chapter",
        "section",
        "body-text",
        "first-paragraph",
        "quotation",
        "poetry",
        "verse",
        "footnote",
        "footnote-ref",
        "pagebreak",
        "caption",
        "center",
        "right",
        "small-caps",
        "indent",
        "no-indent",
        "epigraph",
        "reference",
        "keep-with-footnote",
        "label",
        "block"
    ];
    public HashSet<string> AllowedCssProperties { get; set; } = [
        CssProperties.FontFamily,
        CssProperties.FontSize,
        CssProperties.FontWeight,
        CssProperties.FontStyle,
        CssProperties.FontVariant,
        CssProperties.FontVariantCaps,
        CssProperties.LineHeight,
        CssProperties.TextAlign,
        CssProperties.TextIndent,
        CssProperties.TextDecoration,
        CssProperties.TextTransform,
        CssProperties.LetterSpacing,
        CssProperties.WordSpacing,
        CssProperties.WhiteSpace,
        CssProperties.VerticalAlign,
        CssProperties.Color,
        CssProperties.BackgroundColor,
        CssProperties.Margin,
        CssProperties.MarginTop,
        CssProperties.MarginBottom,
        CssProperties.MarginLeft,
        CssProperties.MarginRight,
        CssProperties.Padding,
        CssProperties.PaddingTop,
        CssProperties.PaddingBottom,
        CssProperties.PaddingLeft,
        CssProperties.PaddingRight,
        CssProperties.Border,
        CssProperties.BorderTop,
        CssProperties.BorderBottom,
        CssProperties.BorderLeft,
        CssProperties.BorderRight,
        CssProperties.BorderCollapse,
        CssProperties.BorderSpacing,
        CssProperties.BorderColor,
        CssProperties.BorderWidth,
        CssProperties.BorderStyle,
        CssProperties.Width,
        CssProperties.Height,
        CssProperties.MaxWidth,
        CssProperties.MaxHeight,
        CssProperties.MinWidth,
        CssProperties.Display,
        CssProperties.BreakBefore,
        CssProperties.BreakAfter,
        CssProperties.BreakInside,
        CssProperties.PageBreakBefore,
        CssProperties.PageBreakAfter,
        CssProperties.PageBreakInside,
        CssProperties.Orphans,
        CssProperties.Widows,
        CssProperties.ListStyle,
        CssProperties.ListStyleType,
        CssProperties.ListStylePosition,
        CssProperties.Hyphens,
        CssProperties.EpubHyphens,
        CssProperties.WebkitHyphens,
        CssProperties.CounterReset,
        CssProperties.CounterIncrement,
        CssProperties.Content,
        CssProperties.Src
    ];
    public HashSet<string> AllowedMetadata { get; set; } = [ "title", "creator", "contributor", "language", "identifier", "publisher", "date", "description", "subject", "rights", "source", "type", "format", "relation", "coverage", "meta", "link" ];
    public HashSet<string> AllowedMetadataProperties { get; set; } = [ "dcterms:modified", "title-type", "file-as", "role", "belongs-to-collection", "collection-type", "group-position", "rendition:layout", "rendition:orientation", "rendition:spread" ];
    public HashSet<string> AllowedAttributes { get; set; } = [
        MarkupAttributes.Id,
        MarkupAttributes.Class,
        MarkupAttributes.Href,
        MarkupAttributes.Src,
        MarkupAttributes.Alt,
        MarkupAttributes.Title,
        MarkupAttributes.Lang,
        MarkupAttributes.XmlLang,
        MarkupAttributes.EpubType,
        MarkupAttributes.Role,
        MarkupAttributes.AriaLabel,
        MarkupAttributes.AriaLabelledby,
        MarkupAttributes.AriaDescribedby,
        MarkupAttributes.Xmlns,
        MarkupAttributes.XmlnsEpub,
        MarkupAttributes.Type,
        MarkupAttributes.Rel,
        MarkupAttributes.Media,
        MarkupAttributes.Charset,
        MarkupAttributes.Content,
        MarkupAttributes.HttpEquiv,
        MarkupAttributes.Name,
        MarkupAttributes.Property,
        MarkupAttributes.Refines,
        MarkupAttributes.Prefix,
        MarkupAttributes.Width,
        MarkupAttributes.Height,
        MarkupAttributes.Colspan,
        MarkupAttributes.Rowspan,
        MarkupAttributes.Scope,
        MarkupAttributes.Abbr,
        MarkupAttributes.Span,
        MarkupAttributes.Start,
        MarkupAttributes.Reversed,
        MarkupAttributes.Value,
        MarkupAttributes.Style,
        MarkupAttributes.Hidden,
        MarkupAttributes.DataPage
    ];
    public bool AllowInlineStyles { get; set; }
    public bool BlockExportOnErrors { get; set; } = true;

    public string ToJson() => JsonSerializer.Serialize( this, JsonOptions );

    public static ValidationProfile FromJson( string json ) => JsonSerializer.Deserialize<ValidationProfile>( json, JsonOptions ) ?? throw new InvalidDataException( ErrorText.InvalidProfile );

    public static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true
    };
}

public enum FindingLevel
{
    Error, Warning, Suggestion
}
