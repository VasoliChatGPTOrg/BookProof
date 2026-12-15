using System.Collections.Frozen;
using static Vipl.BookProof.References.CslVocabulary;

namespace Vipl.BookProof.References;

/// <summary>Layout options of a style's bibliography that its consumer applies to the entries, as the style states them.</summary>
public sealed record CslBibliographyLayout( bool HangingIndent, string? SecondFieldAlign, int LineSpacing, int EntrySpacing );

/// <summary>
/// An independent CSL 1.0 style, read once and rendered any number of times. Reading checks that the style is well-formed CSL within
/// <see cref="CslLimits"/>, that every macro it calls exists and that no macro calls itself; it lists each element, attribute and
/// value the processor does not render in <see cref="Findings"/> instead of dropping them silently.
/// </summary>
public sealed class CslStyle
{
    private const string SupportedVersionPrefix = "1.0";
    private const string IndependentParentRelation = "independent-parent";

    private CslStyle( CslElement root, CslElement citation, CslElement? bibliography, FrozenDictionary<string, CslElement> macros,
        ImmutableArray<CslFinding> findings )
    {
        Root = root;
        Citation = citation;
        Bibliography = bibliography;
        Macros = macros;
        Findings = findings;
        var info = root.Child( Elements.Info );
        Id = info?.Child( "id" )?.Text.Trim();
        Title = info?.Child( "title" )?.Text.Trim();
        Updated = info?.Child( "updated" )?.Text.Trim();
        CitationFormat = info?.ChildrenNamed( "category" ).Select( category => category[ "citation-format" ] ).FirstOrDefault( format => format is not null );
        Locales = [ .. root.ChildrenNamed( Elements.Locale ) ];
        RendersYearSuffix = root.DescendantsAndSelf().Any( element => element.Name == Elements.Text && element[ "variable" ] == YearSuffix );
        UsesDisambiguateCondition = root.DescendantsAndSelf().Any( element => element.Name is Elements.If or Elements.ElseIf && element[ "disambiguate" ] == "true" );
        BibliographyLayout = bibliography is null ? null : new( bibliography.IsTrue( "hanging-indent" ), bibliography[ "second-field-align" ],
            bibliography.Integer( "line-spacing" ) ?? 1, bibliography.Integer( "entry-spacing" ) ?? 1 );
    }

    public string? Id { get; }
    public string? Title { get; }

    /// <summary>When the style was last changed, as its info/updated element states it; the project keeps it as the style's version.</summary>
    public string? Updated { get; }

    /// <summary>The style's declared citation format (author-date, author, numeric, label or note), or null when it declares none.</summary>
    public string? CitationFormat { get; }

    public bool IsNoteStyle => Root[ "class" ] == NoteClass;

    public string? DefaultLocale => Root[ "default-locale" ];

    public bool HasBibliography => Bibliography is not null;

    public CslBibliographyLayout? BibliographyLayout { get; }

    /// <summary>The elements, attributes and values of the style that the processor does not render, in document order.</summary>
    public ImmutableArray<CslFinding> Findings { get; }

    internal CslElement Root { get; }
    internal CslElement Citation { get; }
    internal CslElement? Bibliography { get; }
    internal FrozenDictionary<string, CslElement> Macros { get; }
    internal ImmutableArray<CslElement> Locales { get; }

    /// <summary>Whether the style places the year suffix itself; otherwise it follows the first rendered year.</summary>
    internal bool RendersYearSuffix { get; }

    /// <summary>Whether a condition of the style tests disambiguate="true", which only an otherwise ambiguous cite passes.</summary>
    internal bool UsesDisambiguateCondition { get; }

    public static CslStyle Parse( ReadOnlyMemory<byte> utf8, CancellationToken ct = default ) =>
        Parse( CslXml.Decode( utf8, CslLimits.MaximumStyleCharacters, StyleTooLarge, ReferenceUiText.CslStyleMalformed ), ct );

    public static CslStyle Parse( string xml, CancellationToken ct = default )
    {
        var root = CslXml.Read( xml, Elements.Style, CslLimits.MaximumStyleCharacters, StyleTooLarge, ReferenceUiText.CslStyleMalformed, ct );
        if ( root[ "version" ] is not { } version || !version.StartsWith( SupportedVersionPrefix, StringComparison.Ordinal ) )
        {
            throw new InvalidDataException( ReferenceUiText.Format( ReferenceUiText.CslStyleVersion, root[ "version" ] ?? "" ) );
        }
        if ( root.Child( Elements.Citation ) is not { } citation || citation.Child( Elements.Layout ) is null )
        {
            var parent = root.Child( Elements.Info )?.ChildrenNamed( Elements.Link ).FirstOrDefault( link => link[ "rel" ] == IndependentParentRelation );
            throw new InvalidDataException( parent is null ? ReferenceUiText.CslStyleMalformed : ReferenceUiText.Format( ReferenceUiText.CslStyleDependent, parent[ "href" ] ?? "" ) );
        }
        var bibliography = root.Child( Elements.Bibliography );
        if ( bibliography is not null && bibliography.Child( Elements.Layout ) is null )
        {
            throw new InvalidDataException( ReferenceUiText.CslStyleMalformed );
        }
        var macros = new Dictionary<string, CslElement>( StringComparer.Ordinal );
        foreach ( var macro in root.ChildrenNamed( Elements.Macro ) )
        {
            if ( macro[ "name" ] is not { Length: > 0 } name || !macros.TryAdd( name, macro ) )
            {
                throw new InvalidDataException( ReferenceUiText.CslStyleMalformed );
            }
        }
        CheckMacroCalls( root, macros, ct );

        var findings = new CslFindingLog();
        Validate( root, findings, ct );
        return new( root, citation, bibliography, macros.ToFrozenDictionary( StringComparer.Ordinal ), findings.ToImmutable() );
    }

    internal static string StyleTooLarge => ReferenceUiText.Format( ReferenceUiText.CslStyleTooLarge, CslLimits.MaximumStyleCharacters );

    /// <summary>Refuses a call of an undefined macro and a chain of macro calls that is cyclic or deeper than the limit.</summary>
    private static void CheckMacroCalls( CslElement root, Dictionary<string, CslElement> macros, CancellationToken ct )
    {
        foreach ( var call in root.DescendantsAndSelf().Where( element => element.Name is Elements.Text or Elements.Key && element[ "macro" ] is not null ) )
        {
            if ( !macros.ContainsKey( call[ "macro" ]! ) )
            {
                throw new InvalidDataException( ReferenceUiText.Format( ReferenceUiText.CslStyleUnknownMacro, call[ "macro" ]! ) );
            }
        }

        var depths = new Dictionary<string, int>( StringComparer.Ordinal );
        var active = new HashSet<string>( StringComparer.Ordinal );
        if ( macros.Keys.Order( StringComparer.Ordinal ).Any( name => Depth( name ) > CslLimits.MaximumMacroDepth ) )
        {
            throw new InvalidDataException( ReferenceUiText.Format( ReferenceUiText.CslStyleMacroDepth, CslLimits.MaximumMacroDepth ) );
        }

        return;

        int Depth( string name )
        {
            ct.ThrowIfCancellationRequested();
            if ( depths.TryGetValue( name, out var known ) )
                return known;
            if ( active.Count >= CslLimits.MaximumMacroDepth || !active.Add( name ) )
            {
                throw new InvalidDataException( ReferenceUiText.Format( ReferenceUiText.CslStyleMacroDepth, CslLimits.MaximumMacroDepth ) );
            }
            var deepest = 0;
            foreach ( var call in macros[ name ].DescendantsAndSelf().Where( element => element.Name == Elements.Text && element[ "macro" ] is not null ) )
            {
                deepest = Math.Max( deepest, Depth( call[ "macro" ]! ) );
                if ( deepest > CslLimits.MaximumMacroDepth )
                    break;
            }
            active.Remove( name );
            depths[ name ] = deepest + 1;
            return deepest + 1;
        }
    }

    /// <summary>Reports, in document order, each element, attribute and value outside the rendered vocabulary.</summary>
    private static void Validate( CslElement element, CslFindingLog findings, CancellationToken ct )
    {
        ct.ThrowIfCancellationRequested();
        if ( IsMetadata( element.Name ) )
            return;
        if ( !SupportedAttributes.TryGetValue( element.Name, out var attributes ) )
        {
            findings.Add( CslFindingKind.UnsupportedElement, element.Name, element.Line );
            return;
        }

        foreach ( var ( attribute, value ) in element.Attributes.OrderBy( entry => entry.Key, StringComparer.Ordinal ) )
        {
            var subject = element.Name + "/@" + attribute;
            if ( !attributes.Contains( attribute ) )
            {
                findings.Add( CslFindingKind.UnsupportedAttribute, subject, element.Line );
            }
            else if ( attribute == "form" && SupportedForms.TryGetValue( element.Name, out var forms ) && !forms.Contains( value ) ||
                attribute != "form" && SupportedValues.TryGetValue( attribute, out var values ) && !Supported( attribute, value, values ) )
            {
                findings.Add( CslFindingKind.UnsupportedValue, subject + "=" + value, element.Line );
            }
        }

        foreach ( var child in element.Children )
        {
            Validate( child, findings, ct );
        }
    }

    /// <summary>Whether the processor renders the value; a list-valued attribute such as position="ibid ibid-with-locator" checks each value.</summary>
    private static bool Supported( string attribute, string value, FrozenSet<string> values ) =>
        ListValuedAttributes.Contains( attribute )
            ? value.Split( ' ', StringSplitOptions.RemoveEmptyEntries ).All( values.Contains )
            : values.Contains( value );
}
