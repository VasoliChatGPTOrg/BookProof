using System.Text;

namespace Vipl.BookProof.Preparation;

/// <summary>The value the cascade gives a property and where it comes from: the element's style attribute or a stylesheet selector.</summary>
public sealed record CssEffectiveValue( string Value, bool Important, string Source )
{
    /// <summary>The source name of an element's own style attribute.</summary>
    public const string StyleAttribute = MarkupAttributes.Style;

    public bool FromStyleAttribute => Source == StyleAttribute;
}

/// <summary>One change a preview proposes: one operation of one rule on the style attribute of one element.</summary>
/// <param name="Number">The change's number in its preview, from 1: in rule order, then resource order, then document order.</param>
/// <param name="Element">The element's tag with its ID and classes.</param>
/// <param name="Offset">The offset of the element's start tag in the resource's source before any rule ran.</param>
/// <param name="Property">The property the operation reads.</param>
/// <param name="ResultProperty">The property the change declares: the new name for a rename, otherwise <paramref name="Property"/>.</param>
/// <param name="Before">The element's own declared value before the change, or null when it declared none.</param>
/// <param name="After">The element's own declared value after the change, or null when the change removes it.</param>
/// <param name="EffectiveBefore">What the cascade gave <paramref name="Property"/> before the change.</param>
/// <param name="EffectiveAfter">What the cascade gives <paramref name="ResultProperty"/> after the change.</param>
/// <param name="DependsOn">The earlier changes of the same element whose result this change reads; it can be accepted only with them.</param>
public sealed record CssTransformFinding( int Number,
    string RuleId,
    string Path,
    string Element,
    int Offset,
    CssStyleOperationKind Operation,
    string Property,
    string ResultProperty,
    string? Before,
    string? After,
    CssEffectiveValue? EffectiveBefore,
    CssEffectiveValue? EffectiveAfter,
    ImmutableArray<int> DependsOn ) : IElementTransformFinding<CssTransformFinding>
{
    /// <summary>Whether a stylesheet declaration still decides the property after the change, so the declared value has no effect.</summary>
    public bool Overridden => After is not null && EffectiveAfter is { FromStyleAttribute: false };

    public CssTransformFinding Numbered( int number, ImmutableArray<int> dependsOn ) => this with
    {
        Number = number,
        DependsOn = dependsOn
    };
}

/// <summary>
/// The immutable result of a dry run of CSS transform rules. Any subset of its changes can be accepted, provided each
/// accepted change comes with the earlier changes it reads; accepting writes exactly those changes into copies of the
/// previewed sources, touching only the style attributes of the changed elements.
/// </summary>
public sealed class CssTransformPreview : ElementTransformPreview<CssTransformRuleSet, CssTransformFinding>
{
    /// <summary>An element whose style attribute a change edits: its resource, its start tag and the declarations it had.</summary>
    internal sealed record StyledElement( int Resource, int Offset, ImmutableArray<InlineDeclaration> Original );

    /// <summary>What a change does to its element's declarations: the properties it takes out, then the one it declares.</summary>
    internal sealed record Step( int Element, ImmutableArray<string> Removes, InlineDeclaration? Sets );

    private readonly ImmutableArray<StyledElement> _elements;
    private readonly ImmutableArray<Step> _steps;

    internal CssTransformPreview( EditingSession? owner, CssTransformRuleSet rules, ElementTransformResult<CssTransformFinding, Step> result, ImmutableArray<StyledElement> elements )
        : base( owner, rules, result.Resources, result.Findings, result.Summaries )
    {
        _elements = elements;
        _steps = result.Steps;
    }

    /// <summary>The resources as every change leaves them; all changes together never lack a change one of them reads.</summary>
    public override ImmutableArray<SourceFileTransformation> AcceptAll( CancellationToken ct = default ) => Write( [ .. Enumerable.Repeat( true, Findings.Length ) ], ct );

    /// <summary>
    /// The resources as the accepted changes leave them, each with its source before and after and the rewritten style
    /// attributes between them; a resource the accepted changes leave as it was is not listed.
    /// </summary>
    /// <exception cref="BookOperationRefusedException">An accepted change reads the result of a change left out.</exception>
    public override ImmutableArray<SourceFileTransformation> Accept( IEnumerable<int> numbers, CancellationToken ct = default ) =>
        Write( TransformPipeline.Accepted( numbers, Findings, PreparationText.CssRuleChangeNeedsEarlierChange ), ct );

    /// <summary>
    /// The start tag a change belongs to, as the source holds it and as the accepted changes of its element leave it,
    /// each with the range of its style attribute.
    /// </summary>
    internal ( string Before, SourceTextRange BeforeStyle, string After, SourceTextRange AfterStyle ) Tag( int number, Func<int, bool> accepted )
    {
        var styled = _elements[ _steps[ number - 1 ].Element ];
        var source = Resources[ styled.Resource ].Before;
        var tag = source[ styled.Offset .. SourceXml.TagEnd( source, styled.Offset ) ];
        var declarations = styled.Original.ToList();
        for ( var change = 0; change < _steps.Length; change ++ )
        {
            if ( _steps[ change ].Element == _steps[ number - 1 ].Element && accepted( change + 1 ) )
            {
                InlineStyle.Apply( declarations, _steps[ change ].Removes, _steps[ change ].Sets );
            }
        }

        if ( !declarations.SequenceEqual( styled.Original ) && XhtmlStyleAttribute.Edit( tag, 0, InlineStyle.Serialize( declarations ) ) is { } edit )
        {
            return ( tag, new( edit.Start, edit.Length ), tag.Remove( edit.Start, edit.Length ).Insert( edit.Start, edit.Replacement ), new( edit.Start, edit.Replacement.Length ) );
        }

        var style = XhtmlStyleAttribute.Edit( tag, 0, "" ) is { } own ? new SourceTextRange( own.Start, own.Length ) : new( tag.Length - 1, 0 );
        return ( tag, style, tag, style );
    }

    private ImmutableArray<SourceFileTransformation> Write( bool[] accepted, CancellationToken ct )
    {
        var changed = Enumerable.Range( 0, _steps.Length ).Where( change => accepted[ change ] ).ToLookup( change => _elements[ _steps[ change ].Element ].Resource );
        return TransformPipeline.Files( Resources.Length, resource => Rewrite( Resources[ resource ], changed[ resource ] ), ct );
    }

    /// <summary>Writes the style attributes the accepted changes of one resource leave, last element first so earlier offsets stay true.</summary>
    private SourceFileTransformation? Rewrite( ElementTransformResource resource, IEnumerable<int> changes )
    {
        var edits = new List<SourceCleanupChange>();
        foreach ( var element in changes.GroupBy( change => _steps[ change ].Element ) )
        {
            var styled = _elements[ element.Key ];
            var declarations = styled.Original.ToList();
            foreach ( var change in element )
            {
                InlineStyle.Apply( declarations, _steps[ change ].Removes, _steps[ change ].Sets );
            }

            if ( declarations.SequenceEqual( styled.Original ) || XhtmlStyleAttribute.Edit( resource.Before, styled.Offset, InlineStyle.Serialize( declarations ) ) is not { } edit )
                continue;
            var rules = string.Join( ", ", element.Select( change => RuleSummaries.First( summary => summary.RuleId == Findings[ change ].RuleId ).Name ).Distinct( StringComparer.Ordinal ) );
            edits.Add( new( edit.Start, edit.Length, resource.Before.Substring( edit.Start, edit.Length ), edit.Replacement, rules ) );
        }

        if ( edits.Count == 0 )
            return null;
        edits.Sort( ( first, second ) => first.Start.CompareTo( second.Start ) );
        var after = new StringBuilder( resource.Before );
        foreach ( var edit in Enumerable.Reverse( edits ) )
        {
            after.Remove( edit.Start, edit.Length ).Insert( edit.Start, edit.After );
        }

        return new( resource.Path, resource.Before, after.ToString(), [ new SourceCleanupPreview( resource.Before, after.ToString(), edits ) ] );
    }
}

/// <summary>Finds and rewrites the style attribute of one start tag in XHTML source, leaving the rest of the tag as written.</summary>
internal static class XhtmlStyleAttribute
{
    /// <summary>
    /// The edit that makes the start tag at <paramref name="opening"/> carry <paramref name="style"/>: a replaced value,
    /// an inserted attribute, or a removed attribute for an empty style. Null when the tag already reads so or is not a start tag.
    /// </summary>
    internal static ( int Start, int Length, string Replacement )? Edit( string source, int opening, string style )
    {
        if ( opening < 0 || opening >= source.Length || source[ opening ] != '<' )
            return null;
        var end = SourceXml.TagEnd( source, opening );
        var index = NameEnd( source, opening + 1, end );
        var insertion = index;
        while ( index < end )
        {
            var gap = index;
            index = SkipWhiteSpace( source, index, end );
            if ( index >= end || source[ index ] is '>' or '/' )
                break;
            var nameStart = index;
            index = NameEnd( source, index, end );
            var name = source[ nameStart .. index ];
            index = SkipWhiteSpace( source, index, end );
            if ( index >= end || source[ index ] != '=' )
                continue;
            index = SkipWhiteSpace( source, index + 1, end );
            if ( index >= end || source[ index ] is not ( '"' or '\'' ) )
                return null;
            var quote = source[ index ];
            var close = source.IndexOf( quote, index + 1 );
            if ( close < 0 || close >= end )
                return null;
            if ( name == MarkupAttributes.Style )
            {
                return style.Length == 0 ? ( gap, close + 1 - gap, "" ) : ( index + 1, close - index - 1, XmlSyntax.EscapeQuoted( style, quote ) );
            }

            index = close + 1;
            insertion = index;
        }

        return style.Length == 0 ? null : ( insertion, 0, " " + MarkupAttributes.Style + "=\"" + XmlSyntax.EscapeQuoted( style, '"' ) + "\"" );
    }

    /// <summary>The offset of the first character at or after <paramref name="index"/> that is no white space, or <paramref name="end"/>.</summary>
    private static int SkipWhiteSpace( string source, int index, int end ) =>
        Enumerable.Range( index, Math.Max( end - index, 0 ) ).FirstOrDefault( offset => !char.IsWhiteSpace( source[ offset ] ), Math.Max( index, end ) );

    private static int NameEnd( string source, int index, int end )
    {
        while ( index < end && !char.IsWhiteSpace( source[ index ] ) && source[ index ] is not ( '=' or '>' or '/' ) )
        {
            index ++;
        }

        return index;
    }
}

/// <summary>
/// The changes of one CSS preview a reviewer accepts. A selection always holds every earlier change an accepted change
/// reads, so it can be applied as it stands; each edit returns a new selection.
/// </summary>
public sealed class CssTransformSelection : ITransformSelection<CssTransformSelection>
{
    public CssTransformPreview Preview { get; }

    /// <summary>The numbers of the accepted changes, in preview order.</summary>
    public ImmutableSortedSet<int> Accepted { get; }

    private CssTransformSelection( CssTransformPreview preview, ImmutableSortedSet<int> accepted )
    {
        Preview = preview;
        Accepted = accepted;
    }

    /// <summary>Every change of the preview accepted, as a dry run proposes them.</summary>
    public static CssTransformSelection All( CssTransformPreview preview ) => new( preview, [ .. preview.Findings.Select( finding => finding.Number ) ] );

    /// <summary>No change accepted.</summary>
    private static CssTransformSelection None( CssTransformPreview preview ) => new( preview, [] );

    public bool IsAccepted( int number ) => Accepted.Contains( number );

    public int ChangeCount => Preview.Findings.Length;

    public CssTransformSelection WithAll( bool accepted ) => accepted ? All( Preview ) : None( Preview );

    /// <summary>The changes a rule proposes and the elements it selected.</summary>
    public ( int Changes, int Matches )? Found( string ruleId ) => ElementTransformRuleSummary.Found( Preview.RuleSummaries, ruleId );

    /// <summary>Accepts a change together with every earlier change whose declaration it reads.</summary>
    public CssTransformSelection Accept( int number ) => new( Preview, TransformPipeline.Walk( Accepted, Preview.Findings.Length, number, true, change => Preview.Findings[ change - 1 ].DependsOn ) );

    /// <summary>Rejects a change together with every later change that reads its declaration.</summary>
    public CssTransformSelection Reject( int number ) => new( Preview, TransformPipeline.Walk( Accepted, Preview.Findings.Length, number, false, Preview.Readers ) );

    /// <summary>The start tag of a change before any rule ran and as the accepted changes leave it, with the style attribute marked in each.</summary>
    public TextTransformComparison Compare( int number )
    {
        ArgumentOutOfRangeException.ThrowIfLessThan( number, 1 );
        ArgumentOutOfRangeException.ThrowIfGreaterThan( number, Preview.Findings.Length );
        var tag = Preview.Tag( number, IsAccepted );
        return new( Preview.Findings[ number - 1 ].Path, IsAccepted( number ), tag.Before, tag.BeforeStyle, tag.After, tag.AfterStyle );
    }
}
