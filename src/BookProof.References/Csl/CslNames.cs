using System.Globalization;
using System.Text;
using static Vipl.BookProof.References.CslVocabulary;

namespace Vipl.BookProof.References;

/// <summary>The name options in effect for one names element: its own, then those its citation or bibliography and the style set.</summary>
internal sealed record CslNameOptions( string? And,
    string Delimiter,
    string DelimiterPrecedesEtAl,
    string DelimiterPrecedesLast,
    int EtAlMin,
    int EtAlUseFirst,
    bool EtAlUseLast,
    bool Initialize,
    string? InitializeWith,
    bool InitializeWithHyphen,
    string? NameAsSortOrder,
    string SortSeparator,
    string Form,
    string DemoteNonDroppingParticle );

/// <summary>
/// Renders CSL names: name lists with their delimiters, "and", et al. and labels, name order and particles, initials, and the
/// substitution of an empty names element.
/// </summary>
internal static class CslNames
{
    /// <summary>The names of one name variable of the item, which identifies a name's position for given-name disambiguation.</summary>
    private readonly record struct CslNameList( string Variable, ImmutableArray<CslName> Names );

    private const string DefaultDelimiter = ", ";
    private const string DefaultDemotion = "display-and-sort";
    private const string Ellipsis = "… ";
    private const string Symbol = "&";

    /// <summary>The first characters of scripts that CSL treats as romanesque: Latin, Greek, Cyrillic, Hebrew, Arabic and Thai.</summary>
    private static bool IsRomanesque( char character ) => character < '܀' || character is >= '฀' and <= '๿' or >= 'Ḁ' and <= '⁯' ||
        !char.IsLetter( character );

    internal static CslResult Render( CslEvaluator evaluator, CslElement names, CslScope scope ) => Render( evaluator, names, scope, null );

    private static CslResult Render( CslEvaluator evaluator, CslElement names, CslScope scope, CslElement? inheritedFrom )
    {
        var nameElement = names.Child( Elements.Name ) ?? inheritedFrom?.Child( Elements.Name );
        var etAl = names.Child( Elements.EtAl ) ?? inheritedFrom?.Child( Elements.EtAl );
        var label = names.Child( Elements.Label ) ?? inheritedFrom?.Child( Elements.Label );
        var owner = names.Child( Elements.Label ) is not null ? names : inheritedFrom ?? names;
        var labelFirst = label is not null && nameElement is not null && owner.Children.IndexOf( label ) < owner.Children.IndexOf( nameElement );
        var options = Options( evaluator, nameElement, scope );

        var lists = new List<( CslNameList Names, ( int Shown, bool Truncated ) Rule )>();
        foreach ( var variable in names.List( "variable" ) )
        {
            if ( scope.Suppressed.Contains( variable ) || !scope.Item.Names.TryGetValue( variable, out var list ) || list.IsEmpty )
                continue;
            scope.Rendered( variable );
            lists.Add( ( new( variable, list ), Shown( evaluator, list.Length, options, scope ) ) );
        }

        var delimiter = names[ "delimiter" ] ?? scope.Context[ "names-delimiter" ] ?? evaluator.Style.Root[ "names-delimiter" ] ?? "";
        var segments = options.Form == "count" ? Count( lists.Sum( list => list.Rule.Shown ) ) : NameLists( evaluator, lists, options, nameElement, etAl, label, labelFirst, delimiter, scope );
        var substituted = inheritedFrom is not null;
        if ( !CslOutput.IsEmpty( segments ) )
            return Finish( evaluator, names, CslResult.Of( segments, called: true, hasContent: true ), scope, substituted );
        if ( names.Child( Elements.Substitute ) is not { } substitute )
            return CslResult.Empty( called: true );

        foreach ( var child in substitute.Children )
        {
            var outer = scope.Captured;
            var captured = new HashSet<string>( StringComparer.Ordinal );
            scope.Captured = captured;
            var result = child.Name == Elements.Names ? Render( evaluator, child, scope, names ) : evaluator.Render( child, scope );
            scope.Captured = outer;
            if ( result.IsEmpty )
                continue;
            scope.Suppressed.UnionWith( captured );
            outer?.UnionWith( captured );
            return Finish( evaluator, names, CslResult.Of( result.Segments, called: true, hasContent: true ), scope, substituted );
        }
        return CslResult.Empty( called: true );
    }

    /// <summary>
    /// The names element decorates its output, and the scope records the first names a cite renders, which cite grouping compares.
    /// A cite that suppresses its author then renders nothing for them. A names element inside a substitute only decorates: the
    /// names element it substitutes for records and suppresses the result.
    /// </summary>
    private static CslResult Finish( CslEvaluator evaluator, CslElement names, CslResult result, CslScope scope, bool substituted )
    {
        var decorated = evaluator.Decorate( names, result, scope );
        if ( substituted )
            return decorated;
        scope.FirstNames ??= CslOutput.PlainText( decorated.Segments );
        if ( !scope.SuppressAuthorPending )
            return decorated;
        scope.SuppressAuthorPending = false;
        return CslResult.Empty( called: true );
    }

    private static List<CslSegment> Count( int count ) => count > 0 ? [ new( count.ToString( CultureInfo.InvariantCulture ) ) ] : [];

    /// <summary>
    /// The name lists of the variables with their labels, joined by the names delimiter. In the first names element of a
    /// bibliography entry, subsequent-author-substitute (#687) replaces the names that repeat the entry before: the whole output
    /// once for complete-all, each replaced name otherwise.
    /// </summary>
    private static List<CslSegment> NameLists( CslEvaluator evaluator,
        List<( CslNameList Names, ( int Shown, bool Truncated ) Rule )> lists,
        CslNameOptions options,
        CslElement? nameElement,
        CslElement? etAl,
        CslElement? label,
        bool labelFirst,
        string delimiter,
        CslScope scope )
    {
        var replaced = Replaced( evaluator, lists, options, nameElement, scope );
        if ( replaced > 0 && evaluator.AuthorSubstitution is { ReplacesWholeList: true } whole )
            return CslOutput.RichText( whole.Substitute );

        var parts = new List<List<CslSegment>>();
        foreach ( var ( list, shown ) in lists )
        {
            var rendered = NameList( evaluator, list, shown, options, nameElement, etAl, scope, Math.Clamp( replaced, 0, shown.Shown ) );
            replaced -= shown.Shown;
            if ( label is not null && LabelFor( evaluator, label, list.Variable, list.Names.Length, scope ) is { IsEmpty: false } text )
            {
                rendered = labelFirst ? [ .. text.Segments, .. rendered ] : [ .. rendered, .. text.Segments ];
            }
            parts.Add( rendered );
        }
        return CslOutput.Join( parts, delimiter );
    }

    /// <summary>
    /// How many rendered names, from the first, subsequent-author-substitute replaces: only in the first names element of a
    /// bibliography entry with names, compared by their rendered text.
    /// </summary>
    private static int Replaced( CslEvaluator evaluator, List<( CslNameList Names, ( int Shown, bool Truncated ) Rule )> lists, CslNameOptions options,
        CslElement? nameElement, CslScope scope )
    {
        if ( evaluator.AuthorSubstitution is not { } substitution || scope.Cite is not null || scope.SortKey is not null || lists.Count == 0 )
            return 0;
        ImmutableArray<string> rendered =
        [
            .. lists.SelectMany( list => Enumerable.Range( 0, list.Rule.Shown )
                .Select( index => CslOutput.PlainText( Name( evaluator, list.Names, index, options, nameElement, false, scope ) ) ) )
        ];
        return substitution.Replaced( rendered );
    }

    private static CslNameOptions Options( CslEvaluator evaluator, CslElement? name, CslScope scope )
    {
        var context = scope.Context;
        var root = evaluator.Style.Root;

        return new(
            Inherited( "and" ),
            Inherited( "delimiter", "name-delimiter" ) ?? DefaultDelimiter,
            Inherited( "delimiter-precedes-et-al" ) ?? "contextual",
            Inherited( "delimiter-precedes-last" ) ?? "contextual",
            int.TryParse( Subsequent( "et-al-subsequent-min" ) ?? Inherited( "et-al-min" ), NumberStyles.None, CultureInfo.InvariantCulture, out var minimum ) ? minimum : 0,
            int.TryParse( Subsequent( "et-al-subsequent-use-first" ) ?? Inherited( "et-al-use-first" ), NumberStyles.None, CultureInfo.InvariantCulture, out var first ) ? first : 1,
            Inherited( "et-al-use-last" ) == "true",
            Inherited( "initialize" ) != "false",
            Inherited( "initialize-with" ),
            root[ "initialize-with-hyphen" ] != "false",
            Inherited( "name-as-sort-order" ),
            Inherited( "sort-separator" ) ?? DefaultDelimiter,
            Inherited( "form", "name-form" ) ?? "long",
            root[ "demote-non-dropping-particle" ] ?? DefaultDemotion );

        string? Inherited( string attribute, string? contextAttribute = null ) =>
            name?[ attribute ] ?? context[ contextAttribute ?? attribute ] ?? root[ contextAttribute ?? attribute ];

        // Issue #687 (transferred #391 open point): in a cite of an item cited before, the citation's or the style's et-al-subsequent
        // options replace et-al-min and et-al-use-first, as CSL 1.0.2 states for subsequent cites.
        string? Subsequent( string attribute ) => IsCitation( scope ) && scope.Cite!.Position != CslPosition.First ? context[ attribute ] ?? root[ attribute ] : null;
    }

    /// <summary>
    /// How many names an et-al rule shows, and whether it truncates. A sort key's names-min and names-use-first replace the rule,
    /// and a cite that disambiguation gave more names shows at least that many.
    /// </summary>
    private static ( int Shown, bool Truncated ) Shown( CslEvaluator evaluator, int total, CslNameOptions options, CslScope scope )
    {
        var minimum = scope.SortKey?.Integer( "names-min" ) ?? options.EtAlMin;
        var useFirst = Math.Max( 1, scope.SortKey?.Integer( "names-use-first" ) ?? options.EtAlUseFirst );
        if ( IsCitation( scope ) && evaluator.Disambiguation?.AddedNames( scope.Item.Id ) is > 0 and var added )
        {
            useFirst = Math.Max( useFirst, added );
        }
        var truncated = minimum > 0 && total >= minimum && useFirst < total;
        return ( truncated ? useFirst : total, truncated );
    }

    /// <summary>Whether the scope renders a cite, as opposed to a bibliography entry or a sort key, which disambiguation leaves as styled.</summary>
    private static bool IsCitation( CslScope scope ) => scope.Cite is not null && scope.SortKey is null;

    private static List<CslSegment> NameList( CslEvaluator evaluator, CslNameList names, ( int Shown, bool Truncated ) rule, CslNameOptions options,
        CslElement? nameElement, CslElement? etAl, CslScope scope, int substituted )
    {
        var ( shown, truncated ) = rule;

        var output = new List<CslSegment>();
        for ( var index = 0; index < shown; index ++ )
        {
            if ( index > 0 )
            {
                var last = index == shown - 1 && !truncated;
                if ( last && options.And is { } and )
                {
                    var conjunction = and == "symbol" ? Symbol : evaluator.Locale.Term( "and" ) ?? "";
                    var delimited = Precedes( options.DelimiterPrecedesLast, shown, 3, Inverted( index - 1 ) );
                    output.Add( new( ( delimited ? options.Delimiter : " " ) + conjunction + " " ) );
                }
                else
                {
                    output.Add( new( options.Delimiter ) );
                }
            }
            output.AddRange( index < substituted ? CslOutput.RichText( evaluator.AuthorSubstitution!.Substitute ) : Name( evaluator, names, index, options, nameElement, Inverted( index ), scope ) );
        }

        if ( truncated )
        {
            if ( options.EtAlUseLast && names.Names.Length >= shown + 2 )
            {
                output.Add( new( options.Delimiter + Ellipsis ) );
                output.AddRange( Name( evaluator, names, names.Names.Length - 1, options, nameElement, Inverted( names.Names.Length - 1 ), scope ) );
            }
            else if ( evaluator.Locale.Term( etAl?[ "term" ] ?? Elements.EtAl ) is { Length: > 0 } term )
            {
                var delimited = Precedes( options.DelimiterPrecedesEtAl, shown, 2, Inverted( shown - 1 ) );
                output.Add( new( delimited ? options.Delimiter : " " ) );
                var etAlSegments = new List<CslSegment> { new( term ) };
                if ( etAl is not null )
                {
                    CslOutput.Format( etAlSegments, etAl );
                }
                output.AddRange( etAlSegments );
            }
        }

        if ( nameElement is null )
            return output;
        CslOutput.Format( output, nameElement );
        CslOutput.Affix( output, nameElement[ "prefix" ], nameElement[ "suffix" ] );
        return output;

        bool Inverted( int index ) => scope.SortKey is not null || options.NameAsSortOrder == "all" || options.NameAsSortOrder == "first" && index == 0;
    }

    private static bool Precedes( string rule, int shown, int contextualMinimum, bool afterInverted ) => rule switch
    {
        "always" => true,
        "never" => false,
        "after-inverted-name" => afterInverted,
        _ => shown >= contextualMinimum
    };

    /// <summary>
    /// One name in display or sort order. Non-romanesque names, such as Chinese or Japanese ones, render family then given name
    /// without a space; a literal name renders as written. In a cite, given-name disambiguation may show more of the given name
    /// than the style's form and initials do.
    /// </summary>
    private static List<CslSegment> Name( CslEvaluator evaluator, CslNameList names, int index, CslNameOptions styled, CslElement? nameElement,
        bool inverted, CslScope scope )
    {
        var name = names.Names[ index ];
        if ( !string.IsNullOrWhiteSpace( name.Literal ) )
            return CslOutput.RichText( name.Literal );
        var options = IsCitation( scope ) && evaluator.Disambiguation is { } disambiguation
            ? disambiguation.Expand( styled, disambiguation.Detail( scope.Item.Id, new( names.Variable, index ), name ) )
            : styled;
        var family = name.Family ?? "";
        var given = name.Given ?? "";
        if ( options is { Initialize: true, InitializeWith: { } initializeWith } )
        {
            given = Initials( given, initializeWith, options.InitializeWithHyphen );
        }
        var demoted = inverted && ( options.DemoteNonDroppingParticle == DefaultDemotion ||
            options.DemoteNonDroppingParticle == "sort-only" && scope.SortKey is not null );
        var familyText = demoted ? family : WithParticle( name.NonDroppingParticle, family );
        var familySegments = Part( evaluator, nameElement, "family", familyText, scope );

        if ( options.Form == "short" )
            return Part( evaluator, nameElement, "family", WithParticle( name.NonDroppingParticle, family ), scope );
        if ( !( family + given ).All( IsRomanesque ) )
            return [ .. familySegments, .. Part( evaluator, nameElement, "given", given, scope ) ];

        // Only an inverted name demotes its non-dropping particle to follow the given name and dropping particle.
        var givenSegments = Part( evaluator, nameElement, "given", Words( given, name.DroppingParticle, demoted ? name.NonDroppingParticle : null ), scope );
        var output = new List<CslSegment>();
        if ( inverted )
        {
            output.AddRange( familySegments );
            if ( givenSegments.Count > 0 )
            {
                output.Add( new( options.SortSeparator ) );
                output.AddRange( givenSegments );
            }
            if ( !string.IsNullOrWhiteSpace( name.Suffix ) )
            {
                output.Add( new( options.SortSeparator + name.Suffix ) );
            }
            return output;
        }

        output.AddRange( givenSegments );
        if ( givenSegments.Count > 0 && familySegments.Count > 0 )
        {
            output.Add( new( " " ) );
        }
        output.AddRange( familySegments );
        if ( !string.IsNullOrWhiteSpace( name.Suffix ) )
        {
            output.Add( new( ( name.CommaSuffix ? ", " : " " ) + name.Suffix ) );
        }
        return output;
    }

    private static string Words( params ReadOnlySpan<string?> parts )
    {
        var words = new List<string>();
        foreach ( var part in parts )
        {
            if ( !string.IsNullOrWhiteSpace( part ) )
            {
                words.Add( part );
            }
        }
        return string.Join( ' ', words );
    }

    /// <summary>A particle joins its family name with a space, except after an apostrophe or hyphen (d'Alembert).</summary>
    private static string WithParticle( string? particle, string family )
    {
        if ( string.IsNullOrWhiteSpace( particle ) )
            return family;
        return particle[ ^ 1 ] is '\'' or '’' or '-' ? particle + family : particle + " " + family;
    }

    /// <summary>A family or given part, decorated by the name-part element for it.</summary>
    private static List<CslSegment> Part( CslEvaluator evaluator, CslElement? nameElement, string part, string text, CslScope scope )
    {
        if ( text.Length == 0 )
            return [];
        var segments = new List<CslSegment> { new( text ) };
        var namePart = nameElement?.ChildrenNamed( Elements.NamePart ).FirstOrDefault( element => element[ "name" ] == part );
        return namePart is null ? segments : evaluator.Decorate( namePart, CslResult.Of( segments ), scope ).Segments;
    }

    /// <summary>
    /// Initials of the given names: the first character (text element) of each name and of each hyphenated part, each followed by
    /// <paramref name="initializeWith"/>; hyphenated names keep the hyphen unless the style turns it off.
    /// </summary>
    private static string Initials( string given, string initializeWith, bool keepHyphen )
    {
        var initials = new StringBuilder();
        foreach ( var word in given.Split( ' ', StringSplitOptions.RemoveEmptyEntries ) )
        {
            var parts = word.Split( '-', StringSplitOptions.RemoveEmptyEntries );
            for ( var index = 0; index < parts.Length; index ++ )
            {
                initials.Append( StringInfo.GetNextTextElement( parts[ index ] ).ToUpperInvariant() );
                initials.Append( index < parts.Length - 1 ? initializeWith.TrimEnd() + ( keepHyphen ? "-" : "" ) : initializeWith );
            }
        }
        return initials.ToString().TrimEnd();
    }

    private static CslResult LabelFor( CslEvaluator evaluator, CslElement label, string variable, int count, CslScope scope )
    {
        var plural = label[ "plural" ] switch
        {
            "always" => true,
            "never" => false,
            _ => count > 1
        };
        var text = evaluator.Locale.Term( variable, label[ "form" ] ?? "long", plural );
        return evaluator.Decorate( label, CslResult.Of( string.IsNullOrEmpty( text ) ? [] : [ new( text ) ] ), scope );
    }
}
