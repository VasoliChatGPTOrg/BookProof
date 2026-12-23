using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using static Vipl.BookProof.References.CslVocabulary;

namespace Vipl.BookProof.References;

/// <summary>The CSL position of a cite relative to the earlier cites of the same item in reading order.</summary>
internal enum CslPosition
{
    First, Subsequent, Ibid, IbidWithLocator
}

/// <summary>What one cite adds to its item's rendering: its locator, position and note numbers.</summary>
internal sealed record CslCiteState( CslCite Cite, CslPosition Position, bool NearNote, int FirstNoteNumber );

/// <summary>
/// The mutable state of rendering one cite, bibliography entry or sort key: the item, the cite, the context element that supplies
/// inherited name options, the variables already substituted, and the step budget. One scope belongs to one thread.
/// </summary>
internal sealed class CslScope( CslItemData item, CslCiteState? cite, CslElement context, CancellationToken ct )
{
    internal CslItemData Item { get; } = item;
    internal CslCiteState? Cite { get; } = cite;

    /// <summary>The citation or bibliography element whose name options the names inherit.</summary>
    internal CslElement Context { get; } = context;

    private CancellationToken Ct { get; } = ct;
    internal HashSet<string> Suppressed { get; } = new( StringComparer.Ordinal );

    /// <summary>Variables rendered while a substitute is evaluated, which the rest of the rendering then suppresses.</summary>
    internal HashSet<string>? Captured { get; set; }

    /// <summary>Set for a sort key: names render in sort order, and the key's own et-al options apply.</summary>
    internal CslElement? SortKey { get; init; }

    /// <summary>Whether the first rendered names still has to be suppressed for a cite that suppresses its author.</summary>
    internal bool SuppressAuthorPending { get; set; } = cite?.Cite.SuppressAuthor ?? false;

    internal bool YearSuffixPlaced { get; set; }

    /// <summary>The plain text of the first names element the rendering decorated, with its substitute; cite grouping compares it.</summary>
    internal string? FirstNames { get; set; }

    internal int QuoteDepth { get; set; }
    internal int MacroDepth { get; set; }

    private int _steps;

    private const int CancellationInterval = 256;

    internal void Step()
    {
        _steps ++;
        if ( _steps > CslLimits.MaximumRenderSteps )
        {
            throw new InvalidDataException( ReferenceUiText.Format( ReferenceUiText.CslRenderBudgetExceeded, CslLimits.MaximumRenderSteps ) );
        }
        if ( _steps % CancellationInterval == 0 )
        {
            Ct.ThrowIfCancellationRequested();
        }
    }

    internal void Rendered( string variable ) => Captured?.Add( variable );
}

/// <summary>
/// Output of a rendering element, with whether it called a variable and whether a called variable had content, which together
/// decide whether an enclosing group is suppressed.
/// </summary>
internal sealed class CslResult
{
    internal List<CslSegment> Segments { get; private init; } = [];
    internal bool Called { get; set; }
    internal bool HasContent { get; set; }

    internal bool IsEmpty => CslOutput.IsEmpty( Segments );

    internal static CslResult Empty( bool called = false ) => new()
    {
        Called = called
    };

    internal static CslResult Of( List<CslSegment> segments, bool called = false, bool hasContent = false ) =>
        new()
        {
            Segments = segments,
            Called = called,
            HasContent = hasContent
        };
}

/// <summary>Renders the CSL rendering elements of one style and locale for an item, a cite or a sort key.</summary>
internal sealed partial class CslEvaluator( CslStyle style, CslLocaleChain locale )
{
    private const string DefaultLocatorLabel = Page;
    private const string EnDash = "–";
    private const int MaximumRomanNumeral = 3999;

    internal CslStyle Style { get; } = style;
    internal CslLocaleChain Locale { get; } = locale;

    /// <summary>Citation numbers by item ID, in bibliography order.</summary>
    internal IReadOnlyDictionary<string, int> Numbers { get; set; } = new Dictionary<string, int>();

    /// <summary>Year suffixes by item ID, assigned to items whose first citations would otherwise render alike.</summary>
    internal IReadOnlyDictionary<string, string> YearSuffixes { get; set; } = new Dictionary<string, string>();

    /// <summary>The names, given names and disambiguate conditions that disambiguation chose; null when the style asks for none.</summary>
    internal CslDisambiguation? Disambiguation { get; set; }

    /// <summary>The bibliography's subsequent-author-substitute while its entries render (#687); null otherwise.</summary>
    internal CslAuthorSubstitution? AuthorSubstitution { get; set; }

    /// <summary>A CSL "numeric" value: numbers with optional letter affixes, separated by hyphens, commas or ampersands.</summary>
    [ GeneratedRegex( @"^\s*[\p{L}]*\d+[\p{L}]*(?:\s*(?:[-–‐,&]|and)\s*[\p{L}]*\d+[\p{L}]*)*\s*$", RegexOptions.CultureInvariant ) ]
    private static partial Regex Numeric();

    [ GeneratedRegex( @"\d+", RegexOptions.CultureInvariant ) ]
    private static partial Regex Digits();

    /// <summary>A range of two numbers, which renders with the locale's page range delimiter.</summary>
    [ GeneratedRegex( @"(\d+)\s*[-‐–]\s*(\d+)", RegexOptions.CultureInvariant ) ]
    private static partial Regex NumberRange();

    [ GeneratedRegex( @"\d+\s*(?:[-–‐,&]|and)\s*\d+", RegexOptions.CultureInvariant ) ]
    private static partial Regex Several();

    private static bool IsNumeric( string? value ) => value is not null && Numeric().IsMatch( value );

    /// <summary>
    /// The children rendered in order and joined by the delimiter, as a group, layout, macro or condition branch renders them. As
    /// CSL 1.0.2 specifies, the delimiter also separates the outputs of the children of the branch a child choose selects.
    /// </summary>
    internal CslResult Children( IEnumerable<CslElement> elements, CslScope scope, string? delimiter = null )
    {
        var parts = new List<List<CslSegment>>();
        var result = new CslResult();
        CollectChildren( elements, scope, string.IsNullOrEmpty( delimiter ), parts, result );
        result.Segments.AddRange( CslOutput.Join( parts, delimiter ) );
        return result;
    }

    private void CollectChildren( IEnumerable<CslElement> elements, CslScope scope, bool undelimited, List<List<CslSegment>> parts, CslResult result )
    {
        foreach ( var element in elements )
        {
            if ( !undelimited && element.Name == Elements.Choose )
            {
                scope.Step();
                if ( ChosenBranch( element, scope ) is { } branch )
                {
                    CollectChildren( branch.Children, scope, undelimited, parts, result );
                }
                continue;
            }
            var child = Render( element, scope );
            result.Called |= child.Called;
            result.HasContent |= child.HasContent;
            parts.Add( child.Segments );
        }
    }

    internal CslResult Render( CslElement element, CslScope scope )
    {
        scope.Step();
        return element.Name switch
        {
            Elements.Text => TextElement( element, scope ),
            Elements.Number => NumberElement( element, scope ),
            Elements.Label => LabelElement( element, scope ),
            Elements.Date => CslDates.Render( this, element, scope ),
            Elements.Names => CslNames.Render( this, element, scope ),
            Elements.Group => GroupElement( element, scope ),
            Elements.Choose => ChooseElement( element, scope ),
            _ => CslResult.Empty()
        };
    }

    /// <summary>Applies text case, periods, quotes, formatting, affixes and display, in the order CSL specifies.</summary>
    internal CslResult Decorate( CslElement element, CslResult result, CslScope scope )
    {
        if ( result.IsEmpty )
            return result;
        var segments = result.Segments;
        CslOutput.TextCase( segments, element[ "text-case" ], scope.Item.Language );
        if ( element.IsTrue( "strip-periods" ) )
        {
            CslOutput.StripPeriods( segments );
        }
        if ( element.IsTrue( "quotes" ) )
        {
            var inner = scope.QuoteDepth % 2 == 1;
            segments.Insert( 0, new( Locale.Term( inner ? "open-inner-quote" : "open-quote" ) ?? "" ) );
            segments.Add( new( Locale.Term( inner ? "close-inner-quote" : "close-quote" ) ?? "" ) );
        }
        CslOutput.Format( segments, element );
        CslOutput.Affix( segments, element[ "prefix" ], element[ "suffix" ] );
        CslOutput.Display( segments, element[ "display" ] );
        return result;
    }

    private CslResult TextElement( CslElement element, CslScope scope )
    {
        if ( element[ "variable" ] is { } variable )
        {
            var value = element[ "form" ] == "short" ? Variable( variable + "-short", scope ) ?? Variable( variable, scope ) : Variable( variable, scope );
            if ( value is null )
                return CslResult.Empty( called: true );
            scope.Rendered( variable );
            var segments = variable switch
            {
                "URL" => [ new( value, WebLink: BibliographyWebLink( value, scope ) ) ],
                "DOI" => [ new( value ) ],
                _ => CslOutput.RichText( value )
            };
            return Decorate( element, CslResult.Of( segments, called: true, hasContent: true ), scope );
        }
        if ( element[ "macro" ] is { } name )
        {
            scope.MacroDepth ++;
            if ( scope.MacroDepth > CslLimits.MaximumMacroDepth )
            {
                throw new InvalidDataException( ReferenceUiText.Format( ReferenceUiText.CslStyleMacroDepth, CslLimits.MaximumMacroDepth ) );
            }
            var quoted = element.IsTrue( "quotes" );
            scope.QuoteDepth += quoted ? 1 : 0;
            var macro = Children( Style.Macros[ name ].Children, scope );
            scope.QuoteDepth -= quoted ? 1 : 0;
            scope.MacroDepth --;
            return Decorate( element, macro, scope );
        }
        var text = element[ "term" ] is { } term ? Locale.Term( term, element[ "form" ] ?? "long", element.IsTrue( "plural" ) ) : element[ "value" ];
        return Decorate( element, CslResult.Of( string.IsNullOrEmpty( text ) ? [] : [ new( text ) ] ), scope );
    }

    /// <summary>Only an explicit web URL rendered in a bibliography can become a clickable link.</summary>
    private static string? BibliographyWebLink( string value, CslScope scope ) =>
        scope.Context.Name == Elements.Bibliography && Uri.TryCreate( value, UriKind.Absolute, out var uri ) &&
        uri.Scheme is "http" or "https" && uri.IsWellFormedOriginalString() ? uri.AbsoluteUri : null;

    /// <summary>
    /// A variable's text for this scope: the cite's locator, citation number, year suffix and first note number come from the
    /// cite, page ranges use the locale's range delimiter, and a substituted variable is empty.
    /// </summary>
    internal string? Variable( string name, CslScope scope )
    {
        if ( scope.Suppressed.Contains( name ) )
            return null;
        var value = name switch
        {
            Locator => scope.Cite?.Cite.Locator,
            CitationNumber => Numbers.TryGetValue( scope.Item.Id, out var number ) ? number.ToString( CultureInfo.InvariantCulture ) : null,
            YearSuffix => YearSuffixes.GetValueOrDefault( scope.Item.Id ),
            FirstReferenceNoteNumber => scope.Cite?.FirstNoteNumber is > 0 and var note ? note.ToString( CultureInfo.InvariantCulture ) : null,
            _ => scope.Item.Variable( name )
        };
        if ( string.IsNullOrWhiteSpace( value ) )
            return null;
        return name == Page || name == Locator && LocatorLabel( scope ) == Page ? PageRange( value ) : value;
    }

    private static string LocatorLabel( CslScope scope ) =>
        scope.Cite?.Cite.LocatorLabel is { Length: > 0 } label ? LocatorTerm( label ) : DefaultLocatorLabel;

    /// <summary>The term of a locator type; CSL JSON writes "sub-verbo" for the term "sub verbo".</summary>
    private static string LocatorTerm( string label ) => label == "sub-verbo" ? "sub verbo" : label;

    private string PageRange( string value )
    {
        var delimiter = Locale.Term( "page-range-delimiter" ) is { Length: > 0 } term ? term : EnDash;
        var format = Style.Root[ "page-range-format" ];
        return NumberRange().Replace( value, match => match.Groups[ 1 ].Value + delimiter + CslPageRange.Last( match.Groups[ 1 ].Value, match.Groups[ 2 ].Value, format ) );
    }

    private bool HasVariable( string name, CslScope scope ) => Variable( name, scope ) is not null ||
        !scope.Suppressed.Contains( name ) && ( scope.Item.Names.TryGetValue( name, out var names ) && !names.IsEmpty ||
            scope.Item.Dates.TryGetValue( name, out var date ) && !date.IsEmpty );

    private CslResult NumberElement( CslElement element, CslScope scope )
    {
        if ( element[ "variable" ] is not { } variable || Variable( variable, scope ) is not { } value )
            return CslResult.Empty( called: true );
        scope.Rendered( variable );
        var text = IsNumeric( value ) ? FormatNumbers( value, element[ "form" ] ?? "numeric" ) : value;
        return Decorate( element, CslResult.Of( [ new( text ) ], called: true, hasContent: true ), scope );
    }

    private string FormatNumbers( string value, string form ) =>
        Digits().Replace( NumberRange().Replace( value, "$1" + EnDash + "$2" ), match => FormatNumber( match.Value, form ) );

    private string FormatNumber( string digits, string form )
    {
        if ( !int.TryParse( digits, NumberStyles.None, CultureInfo.InvariantCulture, out var number ) )
            return digits;
        return form switch
        {
            "ordinal" => digits + Locale.Ordinal( number ),
            "long-ordinal" => Locale.LongOrdinal( number ),
            "roman" when number is > 0 and <= MaximumRomanNumeral => Roman( number ),
            _ => digits
        };
    }

    private static string Roman( int number )
    {
        ReadOnlySpan<( int Value, string Numeral )> numerals =
        [
            ( 1000, "m" ),
            ( 900, "cm" ),
            ( 500, "d" ),
            ( 400, "cd" ),
            ( 100, "c" ),
            ( 90, "xc" ),
            ( 50, "l" ),
            ( 40, "xl" ),
            ( 10, "x" ),
            ( 9, "ix" ),
            ( 5, "v" ),
            ( 4, "iv" ),
            ( 1, "i" )
        ];
        var roman = new StringBuilder();
        foreach ( var ( value, numeral ) in numerals )
        {
            while ( number >= value )
            {
                roman.Append( numeral );
                number -= value;
            }
        }
        return roman.ToString();
    }

    private CslResult LabelElement( CslElement element, CslScope scope )
    {
        if ( element[ "variable" ] is not { } variable || Variable( variable, scope ) is not { } value )
            return CslResult.Empty();
        var term = variable == Locator ? LocatorLabel( scope ) : variable;
        return Label( element,
            term,
            ( Variable: variable, Value: value ),
            static input => input.Variable is "number-of-pages" or "number-of-volumes"
            ? int.TryParse( input.Value, NumberStyles.None, CultureInfo.InvariantCulture, out var count ) && count > 1
            : Several().IsMatch( input.Value ),
            scope );
    }

    /// <summary>Renders either type of label with its own contextual plural rule and the same explicit overrides.</summary>
    internal CslResult Label<T>( CslElement element, string term, T context, Func<T, bool> contextualPlural, CslScope scope )
    {
        var plural = element[ "plural" ] switch
        {
            "always" => true,
            "never" => false,
            _ => contextualPlural( context )
        };
        var text = Locale.Term( term, element[ "form" ] ?? "long", plural );
        return Decorate( element, CslResult.Of( string.IsNullOrEmpty( text ) ? [] : [ new( text ) ] ), scope );
    }

    /// <summary>A group renders its children with its delimiter, unless it calls variables and none of them has content.</summary>
    private CslResult GroupElement( CslElement element, CslScope scope )
    {
        var children = Children( element.Children, scope, element[ "delimiter" ] );
        return children is { Called: true, HasContent: false } ? CslResult.Empty( called: true ) : Decorate( element, children, scope );
    }

    private CslResult ChooseElement( CslElement element, CslScope scope ) =>
        ChosenBranch( element, scope ) is { } branch ? Children( branch.Children, scope ) : CslResult.Empty();

    /// <summary>The first branch whose conditions hold, or the else branch; null when none applies.</summary>
    private CslElement? ChosenBranch( CslElement choose, CslScope scope ) =>
        choose.Children.FirstOrDefault( branch => branch.Name == Elements.Else || branch.Name is Elements.If or Elements.ElseIf && Test( branch, scope ) );

    /// <summary>Evaluates every condition of a branch and combines them by its match attribute (all, any or none).</summary>
    private bool Test( CslElement branch, CslScope scope )
    {
        List<bool> results =
        [
            .. branch.List( "type" ).Select( type => scope.Item.Type == type ),
            .. branch.List( "variable" ).Select( variable => HasVariable( variable, scope ) ),
            .. branch.List( "is-numeric" ).Select( variable => IsNumeric( Variable( variable, scope ) ) ),
            .. branch.List( "is-uncertain-date" ).Select( variable => scope.Item.Dates.GetValueOrDefault( variable )?.Circa ?? false ),
            .. branch.List( "locator" ).Select( label => scope.Cite?.Cite.Locator is not null && LocatorLabel( scope ) == LocatorTerm( label ) ),
            .. branch.List( "position" ).Select( position => IsAt( position, scope ) ),
            .. branch.List( "disambiguate" ).Select( value => value == "true" && ( Disambiguation?.Condition( scope.Item.Id ) ?? false ) )
        ];
        if ( results.Count == 0 )
            return false;
        return branch[ "match" ] switch
        {
            "any" => results.Contains( true ),
            "none" => !results.Contains( true ),
            _ => !results.Contains( false )
        };
    }

    private static bool IsAt( string position, CslScope scope )
    {
        if ( scope.Cite is not { } cite )
            return false;
        return position switch
        {
            "first" => cite.Position == CslPosition.First,
            "subsequent" => cite.Position != CslPosition.First,
            "ibid" => cite.Position is CslPosition.Ibid or CslPosition.IbidWithLocator,
            "ibid-with-locator" => cite.Position == CslPosition.IbidWithLocator,
            "near-note" => cite.NearNote,
            _ => false
        };
    }
}
