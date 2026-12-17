using Vipl.BookProof.Validation.Localization;
using System.Collections.ObjectModel;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Vipl.BookProof.Validation;

/// <summary>An immutable validation profile; EditingSession replaces the whole profile so every change is versioned.</summary>
public sealed record ValidationProfile
{
    public EpubRuleset Ruleset { get; init; }

    public void ValidateConfiguration()
    {
        if ( !Enum.IsDefined( Ruleset ) )
        {
            throw new InvalidDataException( ValidationErrors.InvalidProfile );
        }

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
                throw new InvalidDataException( ErrorText.Format( ValidationErrors.TheValidationProfileIsMissing, name ) );
            }
        }
    }

    public IReadOnlySet<string> AllowedElements { get; init; } = Set( [
        .. HtmlGrammar.Headings,
        .. HtmlGrammar.EditableInline,
        HtmlTags.Html,
        HtmlTags.Head,
        HtmlTags.Title,
        HtmlTags.Meta,
        HtmlTags.Link,
        HtmlTags.Style,
        HtmlTags.Body,
        HtmlTags.Paragraph,
        HtmlTags.Div,
        HtmlTags.Section,
        HtmlTags.Article,
        HtmlTags.Header,
        HtmlTags.Footer,
        HtmlTags.Main,
        HtmlTags.Nav,
        HtmlTags.Aside,
        HtmlTags.Anchor,
        HtmlTags.LineBreak,
        HtmlTags.HorizontalRule,
        HtmlTags.Blockquote,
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
        HtmlTags.Caption,
        HtmlTags.TableHead,
        HtmlTags.TableBody,
        HtmlTags.TableFoot,
        HtmlTags.TableRow,
        HtmlTags.TableHeader,
        HtmlTags.TableCell,
        HtmlTags.TableColumns,
        HtmlTags.TableColumn,
        HtmlTags.Preformatted,
        HtmlTags.Ruby,
        HtmlTags.RubyText,
        HtmlTags.RubyParenthesis,
        HtmlTags.WordBreak
    ] );
    public IReadOnlySet<string> AllowedClasses { get; init; } = Set( [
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
    ] );
    public IReadOnlySet<string> AllowedCssProperties { get; init; } = Set( [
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
    ] );
    public IReadOnlySet<string> AllowedMetadata { get; init; } = Set( [ "title", "creator", "contributor", "language", "identifier", "publisher", "date", "description", "subject", "rights", "source", "type", "format", "relation", "coverage", "meta", "link" ] );
    public IReadOnlySet<string> AllowedMetadataProperties { get; init; } = Set( [ "dcterms:modified", "title-type", "file-as", "role", "belongs-to-collection", "collection-type", "group-position", "rendition:layout", "rendition:orientation", "rendition:spread" ] );
    public IReadOnlySet<string> AllowedAttributes { get; init; } = Set( [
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
        MarkupAttributes.Headers,
        MarkupAttributes.Abbr,
        MarkupAttributes.Span,
        MarkupAttributes.Start,
        MarkupAttributes.Reversed,
        MarkupAttributes.Value,
        MarkupAttributes.Style,
        MarkupAttributes.Hidden,
        MarkupAttributes.DataPage
    ] );
    public bool AllowInlineStyles { get; init; }
    public bool AllowGeneratedStyleClasses { get; init; } = true;
    public bool BlockExportOnErrors { get; init; } = true;

    /// <summary>An ordinal name set that keeps its listed order for stable JSON and cannot be changed through the profile.</summary>
    public static IReadOnlySet<string> Set( IEnumerable<string> names ) => new ReadOnlySet<string>( new HashSet<string>( names, StringComparer.Ordinal ) );

    public string ToJson() => JsonSerializer.Serialize( this, ValidationJson.Default.ValidationProfile );

    public static ValidationProfile FromJson( string json ) => JsonSerializer.Deserialize( json, ValidationJson.Default.ValidationProfile ) ?? throw new InvalidDataException( ValidationErrors.InvalidProfile );

    /// <summary>
    /// The options of the profile, the workspace settings and the project manifest: indented, case-insensitive names and
    /// ordered name sets. Generated metadata resolves the types that <see cref="ValidationJson"/> declares.
    /// </summary>
    public static readonly JsonSerializerOptions JsonOptions = ValidationJson.Default.Options;
}

/// <summary>Reads profile name sets as read-only ordinal sets and writes them in their listed order.</summary>
public sealed class ProfileNameSetConverter : JsonConverter<IReadOnlySet<string>>
{
    public override IReadOnlySet<string>? Read( ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options )
        => JsonSerializer.Deserialize( ref reader, options.GetTypeInfo<string[]>() ) is { } names ? ValidationProfile.Set( names ) : null;

    public override void Write( Utf8JsonWriter writer, IReadOnlySet<string> value, JsonSerializerOptions options )
        => JsonSerializer.Serialize( writer, [ .. value ], options.GetTypeInfo<string[]>() );
}

public enum FindingLevel
{
    Error, Warning, Suggestion
}

[ JsonSourceGenerationOptions( WriteIndented = true, PropertyNameCaseInsensitive = true, Converters = [ typeof( ProfileNameSetConverter ) ] ) ]
[ JsonSerializable( typeof( ValidationProfile ) ) ]
[ JsonSerializable( typeof( string[] ) ) ]
internal sealed partial class ValidationJson : JsonSerializerContext;
