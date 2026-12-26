using System.Globalization;
using System.Text.Json.Serialization;
using Vipl.BookProof.Validation.Localization;

namespace Vipl.BookProof.Validation;

public sealed record InspectionRow( string Category, string Name, string Value, string Location, string Severity = InspectionRow.InformationSeverity, string Detail = "" )
{
    public const string ErrorSeverity = "Error";
    public const string WarningSeverity = "Warning";
    public const string InformationSeverity = "Info";
    public const string IssueCategory = "Issues";
    public const string ChangeCategory = "Changes";

    public FindingLevel Level => Severity switch
    {
        ErrorSeverity => FindingLevel.Error,
        WarningSeverity => FindingLevel.Warning,
        _ => FindingLevel.Suggestion
    };

    /// <summary>The family of the rule that reported this finding, which the validation counters and category filter use.</summary>
    [ JsonIgnore ]
    public ValidationRuleFamily Family => ValidationRuleFamilies.Of( Category, Rule );

    [ JsonIgnore ]
    public InspectionRule? Rule { get; private init; }
    internal string? LocalizedName { get; init; }
    internal string? LocalizedValue { get; init; }
    internal string? LocalizedDetail { get; init; }
    internal string? LocalizedLocation { get; init; }

    [ JsonIgnore ]
    public string DisplayName => LocalizedName ?? ( Rule is { } rule ? RuleCaption( rule ).Localized() : Name );

    [ JsonIgnore ]
    public string DisplayValue => LocalizedValue ?? Value;

    [ JsonIgnore ]
    public string DisplayDetail => LocalizedDetail ?? Detail;

    [ JsonIgnore ]
    public string DisplayLocation => LocalizedLocation ?? Location;

    public static InspectionRow ForRule( string category, InspectionRule rule, string value, string location, string severity, InspectionMessage? detail = null ) =>
        new( category, RuleCaption( rule ).Invariant(), value, location, severity, detail?.Invariant() ?? "" )
        {
            Rule = rule,
            LocalizedDetail = detail?.Localized()
        };

    public static InspectionRow ForRule( string category, InspectionRule rule, string value, InspectionMessage location, string severity ) =>
        ForRule( category, rule, value, location.Invariant(), severity ) with
        {
            LocalizedLocation = location.Localized()
        };

    public static InspectionRow ForRule( string category, InspectionRule rule, InspectionMessage value, string location, string severity, InspectionMessage detail ) =>
        ForRule( category, rule, value.Invariant(), location, severity, detail ) with
        {
            LocalizedValue = value.Localized()
        };

    /// <summary>Keep stable comparison text for reports alongside the reader's localized captions.</summary>
    public static InspectionRow ForChange( InspectionMessage name, InspectionMessage value, InspectionMessage location, InspectionMessage detail ) =>
        new( ChangeCategory, name.Invariant(), value.Invariant(), location.Invariant(), WarningSeverity, detail.Invariant() )
        {
            LocalizedLocation = location.Localized(),
            LocalizedName = name.Localized(),
            LocalizedValue = value.Localized(),
            LocalizedDetail = detail.Localized()
        };

    private static InspectionMessage RuleCaption( InspectionRule rule ) => new( "InspectionRule" + rule );

    public InspectionSource? Source { get; init; }

    public override string ToString() => $"{Severity,- 7}  {Name}   {Value}";
}

public enum InspectionRule
{
    BrokenFootnoteReference,
    BrokenInternalLink,
    CssHidesContent,
    CssImport,
    CssParse,
    DuplicateId,
    EventHandler,
    ExecutableUrl,
    ExternalCssResource,
    ExternalResource,
    FootnoteAdded,
    FootnoteAnchorContextChanged,
    FootnoteBodies,
    FootnoteLabelChanged,
    FootnoteMoved,
    FootnoteMovedIntoText,
    FootnoteMovedOutOfText,
    FootnoteReferences,
    FootnoteRemoved,
    FootnoteTextChanged,
    GeneratedCssContent,
    HiddenContent,
    Import,
    InlineStyle,
    MissingFootnoteBacklink,
    MissingStylesheet,
    PageContextChanged,
    PageIdMissing,
    PageLabelChanged,
    PageLabelMissing,
    PageListTargetIsNotAPageMarker,
    PageMarkerAdded,
    PageMarkerRemoved,
    RepeatedPageLabel,
    UnapprovedAttribute,
    UnapprovedCssProperty,
    UnapprovedClass,
    UnapprovedElement,
    UnapprovedMetadata,
    UnreferencedFootnote,
    EpubPackageVersion,
    EpubNavigationDocument,
    EpubContentCompatibility,
    XhtmlSyntax
}

public readonly record struct InspectionMessage( string Key, params object?[] Values )
{
    internal string Invariant() => string.Format( CultureInfo.InvariantCulture, ErrorText.Lookup( ValidationErrors.Resources, Key, CultureInfo.InvariantCulture ), Values );

    internal string Localized() => ErrorText.Format( ErrorText.Lookup( ValidationErrors.Resources, Key, CultureInfo.CurrentUICulture ), Values );
}
