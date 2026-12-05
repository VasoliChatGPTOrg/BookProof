using System.Text;
namespace Vipl.BookProof.Core;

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
    ImmutableArray<int> DependsOn )
{
    /// <summary>Whether a stylesheet declaration still decides the property after the change, so the declared value has no effect.</summary>
    public bool Overridden => After is not null && EffectiveAfter is { FromStyleAttribute: false };
}

/// <summary>What one enabled rule did: the elements its selector chose and the changes its operations made among them.</summary>
public sealed record CssTransformRuleSummary( string RuleId, string Name, int Elements, int Changes );

/// <summary>One resource the enabled rules change: its source before the first rule and its change count.</summary>
public sealed record CssTransformResource( string Path, string Before, int Changes );

/// <summary>
/// The immutable result of a dry run of CSS transform rules. Any subset of its changes can be accepted, provided each
/// accepted change comes with the earlier changes it reads; accepting writes exactly those changes into copies of the
/// previewed sources, touching only the style attributes of the changed elements.
/// </summary>
public sealed class CssTransformPreview : ITransformPreview
{
    /// <summary>An element whose style attribute a change edits: its resource, its start tag and the declarations it had.</summary>
    internal sealed record StyledElement( int Resource, int Offset, ImmutableArray<InlineDeclaration> Original );

    /// <summary>What a change does to its element's declarations: the properties it takes out, then the one it declares.</summary>
    internal sealed record Step( int Element, ImmutableArray<string> Removes, InlineDeclaration? Sets );

    private readonly ImmutableArray<StyledElement> _elements;
    private readonly ImmutableArray<Step> _steps;

    internal EditingSession? Owner { get; }

    EditingSession? ITransformPreview.Owner => Owner;

    public CssTransformRuleSet Rules { get; }
    public ImmutableArray<CssTransformResource> Resources { get; }
    public ImmutableArray<CssTransformFinding> Findings { get; }
    public ImmutableArray<CssTransformRuleSummary> RuleSummaries { get; }

    internal CssTransformPreview( EditingSession? owner, CssTransformRuleSet rules, ImmutableArray<CssTransformResource> resources, ImmutableArray<CssTransformFinding> findings,
        ImmutableArray<StyledElement> elements, ImmutableArray<Step> steps, ImmutableArray<CssTransformRuleSummary> summaries )
    {
        Owner = owner;
        Rules = rules;
        Resources = resources;
        Findings = findings;
        _elements = elements;
        _steps = steps;
        RuleSummaries = summaries;
    }

    /// <summary>The resources as every change leaves them; all changes together never lack a change one of them reads.</summary>
    public ImmutableArray<SourceFileTransformation> AcceptAll( CancellationToken ct = default ) => Write( [ .. Enumerable.Repeat( true, Findings.Length ) ], ct );

    /// <summary>
    /// The resources as the accepted changes leave them, each with its source before and after and the rewritten style
    /// attributes between them; a resource the accepted changes leave as it was is not listed.
    /// </summary>
    /// <exception cref="BookOperationRefusedException">An accepted change reads the result of a change left out.</exception>
    public ImmutableArray<SourceFileTransformation> Accept( IEnumerable<int> numbers, CancellationToken ct = default ) =>
        Write( TransformPipeline.Accepted( numbers, Findings.Length, number => Findings[ number - 1 ].DependsOn, ErrorText.CssRuleChangeNeedsEarlierChange ), ct );

    private ImmutableArray<SourceFileTransformation> Write( bool[] accepted, CancellationToken ct )
    {
        var files = ImmutableArray.CreateBuilder<SourceFileTransformation>();
        var changed = Enumerable.Range( 0, _steps.Length ).Where( change => accepted[ change ] ).ToLookup( change => _elements[ _steps[ change ].Element ].Resource );
        for ( var resource = 0; resource < Resources.Length; resource ++ )
        {
            ct.ThrowIfCancellationRequested();
            if ( Rewrite( Resources[ resource ], changed[ resource ] ) is { } file )
            {
                files.Add( file );
            }
        }

        return files.ToImmutable();
    }

    /// <summary>Writes the style attributes the accepted changes of one resource leave, last element first so earlier offsets stay true.</summary>
    private SourceFileTransformation? Rewrite( CssTransformResource resource, IEnumerable<int> changes )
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
        var end = SourceFormatting.TagEnd( source, opening );
        var index = NameEnd( source, opening + 1, end );
        var insertion = index;
        while ( index < end )
        {
            var gap = index;
            index = SourceNavigation.SkipWhiteSpace( source, index, end );
            if ( index >= end || source[ index ] is '>' or '/' )
                break;
            var nameStart = index;
            index = NameEnd( source, index, end );
            var name = source[ nameStart .. index ];
            index = SourceNavigation.SkipWhiteSpace( source, index, end );
            if ( index >= end || source[ index ] != '=' )
                continue;
            index = SourceNavigation.SkipWhiteSpace( source, index + 1, end );
            if ( index >= end || source[ index ] is not ( '"' or '\'' ) )
                return null;
            var quote = source[ index ];
            var close = source.IndexOf( quote, index + 1 );
            if ( close < 0 || close >= end )
                return null;
            if ( name == MarkupAttributes.Style )
            {
                return style.Length == 0 ? ( gap, close + 1 - gap, "" ) : ( index + 1, close - index - 1, Escaped( style, quote ) );
            }

            index = close + 1;
            insertion = index;
        }

        return style.Length == 0 ? null : ( insertion, 0, " " + MarkupAttributes.Style + "=\"" + Escaped( style, '"' ) + "\"" );
    }

    private static int NameEnd( string source, int index, int end )
    {
        while ( index < end && !char.IsWhiteSpace( source[ index ] ) && source[ index ] is not ( '=' or '>' or '/' ) )
        {
            index ++;
        }

        return index;
    }

    private static string Escaped( string value, char quote ) => value
        .Replace( "&", "&amp;", StringComparison.Ordinal )
        .Replace( "<", "&lt;", StringComparison.Ordinal )
        .Replace( quote.ToString(), quote == '"' ? "&quot;" : "&apos;", StringComparison.Ordinal );
}
