using System.Collections.Frozen;

namespace Vipl.BookProof.References;

/// <summary>
/// The Citation Style Language 1.0.2 vocabulary that the citation processor (References/Csl) renders: element names, the
/// attributes each element supports, and the values of the enumerated attributes. A style that uses anything else is still read,
/// and the processor reports what it does not render as a finding.
/// </summary>
internal static class CslVocabulary
{
    internal const string Namespace = "http://purl.org/net/xbiblio/csl";


    /// <summary>The CSL element names.</summary>
    internal static class Elements
    {
        internal const string Style = "style";
        internal const string Info = "info";
        internal const string Locale = "locale";
        internal const string Macro = "macro";
        internal const string Citation = "citation";
        internal const string Bibliography = "bibliography";
        internal const string Sort = "sort";
        internal const string Key = "key";
        internal const string Layout = "layout";
        internal const string Text = "text";
        internal const string Number = "number";
        internal const string Label = "label";
        internal const string Date = "date";
        internal const string DatePart = "date-part";
        internal const string Names = "names";
        internal const string Name = "name";
        internal const string NamePart = "name-part";
        internal const string EtAl = "et-al";
        internal const string Substitute = "substitute";
        internal const string Group = "group";
        internal const string Choose = "choose";
        internal const string If = "if";
        internal const string ElseIf = "else-if";
        internal const string Else = "else";
        internal const string StyleOptions = "style-options";
        internal const string Terms = "terms";
        internal const string Term = "term";
        internal const string Single = "single";
        internal const string Multiple = "multiple";
        internal const string Link = "link";
    }

    /// <summary>The style class of note styles, whose citations are rendered for footnotes or endnotes.</summary>
    internal const string NoteClass = "note";

    /// <summary>The citation sort and collapse variable that numbers cited works.</summary>
    internal const string CitationNumber = "citation-number";

    internal const string Locator = "locator";
    internal const string YearSuffix = "year-suffix";
    internal const string FirstReferenceNoteNumber = "first-reference-note-number";
    internal const string Page = "page";

    /// <summary>The citation collapse value that suppresses repeated names in a cite group, keeping each cite's year.</summary>
    internal const string YearCollapse = "year";
    internal const string YearSuffixCollapse = "year-suffix";
    internal const string YearSuffixRangedCollapse = "year-suffix-ranged";

    /// <summary>The givenname-disambiguation-rule that expands names only in ambiguous cites; the default rule.</summary>
    internal const string ByCiteRule = "by-cite";

    /// <summary>The rules that expand only the first name of each name list.</summary>
    internal static readonly FrozenSet<string> PrimaryNameRules = FrozenSet.Create( StringComparer.Ordinal, "primary-name", "primary-name-with-initials" );

    /// <summary>The rules that expand given names to initials at most.</summary>
    internal static readonly FrozenSet<string> InitialsOnlyRules = FrozenSet.Create( StringComparer.Ordinal, "all-names-with-initials", "primary-name-with-initials" );

    /// <summary>The page-range-format values, whose rules the CSL 1.0.2 appendix on page ranges states.</summary>
    internal static class PageRangeFormats
    {
        internal const string Expanded = "expanded";
        internal const string Minimal = "minimal";
        internal const string MinimalTwo = "minimal-two";

        /// <summary>The CSL 1.0.1 name of the Chicago 15th edition rules, kept as an alias in CSL 1.0.2.</summary>
        internal const string Chicago = "chicago";

        internal const string Chicago15 = "chicago-15";
        internal const string Chicago16 = "chicago-16";
    }

    private static readonly string[] Affixes = [ "prefix", "suffix" ];
    private static readonly string[] Formatting = [ "font-style", "font-variant", "font-weight", "text-decoration", "vertical-align" ];

    /// <summary>Name options that a style, citation, bibliography or name element may set and that descendants inherit.</summary>
    internal static readonly string[] InheritableNameOptions =
    [
        "and", "delimiter-precedes-et-al", "delimiter-precedes-last", "et-al-min", "et-al-use-first", "et-al-use-last", "initialize",
        "initialize-with", "name-as-sort-order", "sort-separator"
    ];

    /// <summary>
    /// The et-al options for cites of an item cited before (#687, transferred #391 open point): they replace et-al-min and
    /// et-al-use-first there, and stand on the style or the citation only.
    /// </summary>
    internal static readonly string[] SubsequentEtAlOptions = [ "et-al-subsequent-min", "et-al-subsequent-use-first" ];

    /// <summary>The bibliography options that put a substitute in place of names repeated from the entry before (#687, transferred #391 open point).</summary>
    internal static readonly string[] AuthorSubstitutionOptions = [ "subsequent-author-substitute", "subsequent-author-substitute-rule" ];

    /// <summary>Enumerated attributes whose value is a space-separated list; each listed value is checked on its own.</summary>
    internal static readonly FrozenSet<string> ListValuedAttributes = FrozenSet.Create( StringComparer.Ordinal, "position" );

    private static readonly string[] Conditions = [ "type", "variable", "is-numeric", "is-uncertain-date", "locator", "position", "disambiguate", "match" ];

    /// <summary>The attributes each supported element renders; any other attribute is reported.</summary>
    internal static readonly FrozenDictionary<string, FrozenSet<string>> SupportedAttributes = Table( new()
    {
        [ Elements.Style ] = [ "class", "version", "default-locale", "demote-non-dropping-particle", "initialize-with-hyphen", "page-range-format", "name-form",
            "name-delimiter", "names-delimiter", .. InheritableNameOptions, .. SubsequentEtAlOptions ],
        [ Elements.Locale ] = [ "lang" ],
        [ Elements.StyleOptions ] = [ "punctuation-in-quote", "limit-day-ordinals-to-day-1" ],
        [ Elements.Terms ] = [],
        [ Elements.Term ] = [ "name", "form", "gender", "gender-form", "match" ],
        [ Elements.Single ] = [],
        [ Elements.Multiple ] = [],
        [ Elements.Macro ] = [ "name" ],
        [ Elements.Citation ] = [ "disambiguate-add-year-suffix", "disambiguate-add-names", "disambiguate-add-givenname", "collapse", "givenname-disambiguation-rule",
            "cite-group-delimiter", "year-suffix-delimiter", "after-collapse-delimiter", "near-note-distance", "name-form", "name-delimiter", "names-delimiter",
            .. InheritableNameOptions, .. SubsequentEtAlOptions ],
        [ Elements.Bibliography ] = [ "hanging-indent", "second-field-align", "line-spacing", "entry-spacing", "name-form", "name-delimiter",
            "names-delimiter", .. InheritableNameOptions, .. AuthorSubstitutionOptions ],
        [ Elements.Sort ] = [],
        [ Elements.Key ] = [ "variable", "macro", "sort", "names-min", "names-use-first" ],
        [ Elements.Layout ] = [ "delimiter", .. Affixes, .. Formatting ],
        [ Elements.Text ] = [ "variable", "macro", "term", "value", "form", "plural", "display", "quotes", "strip-periods", "text-case", .. Affixes, .. Formatting ],
        [ Elements.Number ] = [ "variable", "form", "display", "text-case", .. Affixes, .. Formatting ],
        [ Elements.Label ] = [ "variable", "form", "plural", "text-case", "strip-periods", .. Affixes, .. Formatting ],
        [ Elements.Date ] = [ "variable", "form", "date-parts", "delimiter", "display", "text-case", .. Affixes, .. Formatting ],
        [ Elements.DatePart ] = [ "name", "form", "range-delimiter", "text-case", "strip-periods", .. Affixes, .. Formatting ],
        [ Elements.Names ] = [ "variable", "delimiter", "display", .. Affixes, .. Formatting ],
        [ Elements.Name ] = [ "form", "delimiter", .. InheritableNameOptions, .. Affixes, .. Formatting ],
        [ Elements.NamePart ] = [ "name", "text-case", .. Affixes, .. Formatting ],
        [ Elements.EtAl ] = [ "term", .. Formatting ],
        [ Elements.Substitute ] = [],
        [ Elements.Group ] = [ "delimiter", "display", .. Affixes, .. Formatting ],
        [ Elements.Choose ] = [],
        [ Elements.If ] = Conditions,
        [ Elements.ElseIf ] = Conditions,
        [ Elements.Else ] = []
    } );

    /// <summary>The values the processor renders for each enumerated attribute; another value is reported and rendered as the default.</summary>
    internal static readonly FrozenDictionary<string, FrozenSet<string>> SupportedValues = Table( new()
    {
        [ "class" ] = [ "in-text", NoteClass ],
        [ "font-style" ] = [ "normal", "italic", "oblique" ],
        [ "font-variant" ] = [ "normal", "small-caps" ],
        [ "font-weight" ] = [ "normal", "bold", "light" ],
        [ "text-decoration" ] = [ "none", "underline" ],
        [ "vertical-align" ] = [ "baseline", "sup", "sub" ],
        [ "display" ] = [ "block", "left-margin", "right-inline", "indent" ],
        [ "text-case" ] = [ "lowercase", "uppercase", "capitalize-first", "capitalize-all", "sentence", "title" ],
        [ "quotes" ] = [ "true", "false" ],
        [ "strip-periods" ] = [ "true", "false" ],
        [ "plural" ] = [ "contextual", "always", "never", "true", "false" ],
        [ "demote-non-dropping-particle" ] = [ "never", "sort-only", "display-and-sort" ],
        [ "initialize-with-hyphen" ] = [ "true", "false" ],
        [ "initialize" ] = [ "true", "false" ],
        [ "page-range-format" ] =
        [
            PageRangeFormats.Expanded, PageRangeFormats.Minimal, PageRangeFormats.MinimalTwo, PageRangeFormats.Chicago, PageRangeFormats.Chicago15,
            PageRangeFormats.Chicago16
        ],
        [ "and" ] = [ "text", "symbol" ],
        [ "delimiter-precedes-et-al" ] = [ "contextual", "after-inverted-name", "always", "never" ],
        [ "delimiter-precedes-last" ] = [ "contextual", "after-inverted-name", "always", "never" ],
        [ "name-as-sort-order" ] = [ "first", "all" ],
        [ "disambiguate-add-year-suffix" ] = [ "true", "false" ],
        [ "disambiguate-add-names" ] = [ "true", "false" ],
        [ "disambiguate-add-givenname" ] = [ "true", "false" ],
        [ "givenname-disambiguation-rule" ] = [ "all-names", "all-names-with-initials", .. PrimaryNameRules, ByCiteRule ],
        [ "collapse" ] = [ CitationNumber, YearCollapse, YearSuffixCollapse, YearSuffixRangedCollapse ],
        [ "subsequent-author-substitute-rule" ] = [ .. CslAuthorSubstitution.Rules ],
        [ "hanging-indent" ] = [ "true", "false" ],
        [ "second-field-align" ] = [ "flush", "margin" ],
        [ "sort" ] = [ "ascending", "descending" ],
        [ "match" ] = [ "all", "any", "none" ],
        [ "position" ] = [ "first", "subsequent", "ibid", "ibid-with-locator", "near-note" ],
        [ "disambiguate" ] = [ "true" ],
        [ "punctuation-in-quote" ] = [ "true", "false" ],
        [ "limit-day-ordinals-to-day-1" ] = [ "true", "false" ]
    } );

    /// <summary>The element forms the processor renders; the form attribute's values differ by element.</summary>
    internal static readonly FrozenDictionary<string, FrozenSet<string>> SupportedForms = Table( new()
    {
        [ Elements.Text ] = [ "long", "short", "verb", "verb-short", "symbol" ],
        [ Elements.Label ] = [ "long", "short", "verb", "verb-short", "symbol" ],
        [ Elements.Term ] = [ "long", "short", "verb", "verb-short", "symbol" ],
        [ Elements.Number ] = [ "numeric", "ordinal", "long-ordinal", "roman" ],
        [ Elements.Date ] = [ "text", "numeric" ],
        [ Elements.DatePart ] = [ "long", "short", "numeric", "numeric-leading-zeros", "ordinal" ],
        [ Elements.Name ] = [ "long", "short", "count" ]
    } );

    private static FrozenDictionary<string, FrozenSet<string>> Table( Dictionary<string, string[]> entries ) =>
        entries.ToFrozenDictionary( entry => entry.Key, entry => entry.Value.ToFrozenSet( StringComparer.Ordinal ), StringComparer.Ordinal );

    /// <summary>Elements whose children are only metadata or locale data, not rendering elements.</summary>
    internal static bool IsMetadata( string element ) => element is Elements.Info;
}
