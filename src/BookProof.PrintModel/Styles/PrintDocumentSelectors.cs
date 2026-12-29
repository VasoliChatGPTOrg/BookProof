using System.Text;
using System.Text.RegularExpressions;

namespace Vipl.BookProof.PrintModel;

/// <summary>The documents of a book in the flow a print joins them in, as selectors can name them there (#450).</summary>
/// <param name="Element">The type of the element each document becomes.</param>
/// <param name="Marker">The attribute that tells a document of the book from the pages the print adds.</param>
/// <param name="Styles">The attribute that lists the stylesheets used by some documents only that this one uses, by their names.</param>
/// <param name="Ids">The attribute that lists the author's IDs of an element whose own ID in the flow is another one.</param>
public sealed record PrintDocumentNames( string Element, string Marker, string Styles, string Ids );

/// <summary>
/// Issue #450 (the book's CSS in a print): the selectors of the book's stylesheets for the flow a print joins its documents
/// in. That flow has one root and one body for the whole book and one element for each document in them, which carries the
/// classes, the language and the style of the document's own root and body, while a stylesheet is written for the documents
/// that use it, each with a root, a body and IDs of its own.
/// <list type="bullet">
/// <item>A selector that asks something of the root or the body (<c>html.vrtl</c>, <c>:root[lang=ja]</c>, <c>body#cover p</c>)
/// or names the children of the body (<c>body &gt; p</c>) names the document's element. The conditions of both come together
/// there: <c>html.a body.b</c> asks for both classes.</item>
/// <item>A stylesheet that only some documents use styles only them: its rules for the root and the body name the elements of
/// those documents, and every other selector asks that its element stand in one of them. Its rule for the bare root stays
/// with the root of the flow where most documents use the stylesheet, because lengths in <c>rem</c> are measured from there,
/// and its <c>@page</c> rules, which name no document, take part only then.</item>
/// <item>An ID that another element has in the flow, or that the document's root or body states, is also matched where the
/// flow lists it on the element.</item>
/// <item>Every other selector stays as written: <c>html, body</c> or <c>body p</c> in a stylesheet all documents use matches in
/// the flow what it matches in a document. What is added weighs nothing, so the cascade among the book's rules stays. The
/// selectors inside a pseudo-class and those of rules nested in a style rule are not read for the root and the body.</item>
/// </list>
/// </summary>
/// <param name="names">How the flow names the documents.</param>
/// <param name="listedIds">The IDs the flow lists on an element that has another one.</param>
public sealed partial class PrintDocumentSelectors( PrintDocumentNames names, IEnumerable<string> listedIds )
{
    private const string PageRule = "page";

    private readonly ImmutableHashSet<string> _listedIds = [ .. listedIds ];

    /// <summary>A stylesheet as the flow of a print uses it.</summary>
    /// <param name="css">The text of the stylesheet.</param>
    /// <param name="use">The name the documents that use the stylesheet list, or null where every document uses it.</param>
    /// <param name="usedByMost">Whether most documents use the stylesheet.</param>
    public string Rewrite( string css, string? use, bool usedByMost )
    {
        ArgumentNullException.ThrowIfNull( css );
        var text = use is null || usedByMost ? css : CssSource.WithoutRules( css, PageRule );
        var rewritten = new StringBuilder( text );

        // The last selectors first, so that the offsets of the earlier ones stay true.
        foreach ( var ( start, end ) in CssSource.Stylesheet( text ).Selectors.Reverse() )
        {
            var written = text[ start .. end ];
            var list = _listedIds.IsEmpty ? written : CssSelector.ReplaceIds( written, Listed );
            if ( use is not null || MayNameRootOrBody( list ) )
            {
                var selectors = CssSelector.List( list );
                string[] named = [ .. selectors.Select( selector => Selector( selector, use, usedByMost ) ) ];
                list = selectors.Select( selector => selector.Text ).SequenceEqual( named ) ? list : string.Join( ", ", named );
            }

            if ( list != written )
            {
                rewritten.Remove( start, end - start ).Insert( start, list );
            }
        }

        return rewritten.ToString();
    }

    /// <summary>
    /// The rules a profile states for the body, for the element of every document as well: what a document's own root or body declares
    /// stands there, between the body of the flow and the text, and a setting of the profile overrides it too.
    /// </summary>
    public string WithDocumentsAsBody( string css )
    {
        ArgumentNullException.ThrowIfNull( css );
        return CssSource.Stylesheet( css ).Selectors
            .Reverse()
            .Where( place => CssSelector.List( css[ place.Start .. place.End ] ).Any( selector => selector.Text == HtmlTags.Body ) )
            .Aggregate( css, ( text, place ) => text.Insert( place.End, $", {names.Element}[{names.Marker}]" ) );
    }

    /// <summary>An ID selector that also matches where the flow lists the ID, with the weight of an ID.</summary>
    private string Listed( string id, string written ) =>
        _listedIds.Contains( id ) ? $":is({written}, [{names.Ids}~=\"{EscapedCharacter().Replace( id, @"\$0" )}\"])" : written;

    /// <summary>What a quoted attribute value states with a backslash before it.</summary>
    [ GeneratedRegex( @"[\\""]" ) ]
    private static partial Regex EscapedCharacter();

    /// <summary>Whether a selector list can name the root or the body; most cannot and need no closer reading.</summary>
    private static bool MayNameRootOrBody( string list ) =>
        list.Contains( HtmlTags.Html, StringComparison.OrdinalIgnoreCase )
        || list.Contains( HtmlTags.Body, StringComparison.OrdinalIgnoreCase )
        || list.Contains( CssRules.RootPseudoClass, StringComparison.OrdinalIgnoreCase );

    private string Selector( CssSelector selector, string? use, bool usedByMost )
    {
        if ( selector.Compounds.IsEmpty )
            return selector.Text;
        var ( root, body ) = RootAndBody( selector.Compounds );
        if ( root is null && body is null )
            return use is null ? selector.Text : InDocumentsThatUse( selector, use );

        CssCompound[] rest = [ .. selector.Compounds.Skip( root is null || body is null ? 1 : 2 ) ];
        var isRoot = CssSelector.IndexOfPseudoClass( root?.Conditions ?? "", CssRules.RootPseudoClass );
        var conditions = ( isRoot < 0 ? root?.Conditions : root?.Conditions.Remove( isRoot, CssRules.RootPseudoClass.Length ) ) + body?.Conditions;
        var asksForOneDocument = conditions.Length > 0 || ( body is not null && rest is [ { Combinator: CssSelector.Child }, .. ] );
        if ( !asksForOneDocument && ( use is null || ( usedByMost && body is null && rest is [] ) ) )
            return selector.Text;

        // Each type and :root of the selector is met by something of its weight that holds for the element of every such document.
        var types = ( root?.Names( HtmlTags.Html ) is true ? 1 : 0 ) + ( body is null ? 0 : 1 );
        var document = ( types > 1 ? HtmlTags.Body + CssSelector.Descendant : "" ) + ( types > 0 ? names.Element : "" ) + ( isRoot < 0 ? "" : use is null ? $"[{names.Marker}]" : Uses( use ) );
        var one = ( asksForOneDocument ? $"[{names.Marker}]" : names.Element ) + ( use is null ? "" : Uses( use ) );
        return $"{document}:where({one}){conditions}{( rest is [ var next, .. ] ? $"{( next.Combinator == CssSelector.Descendant ? " " : $" {next.Combinator} " )}{selector.Text[ next.Start .. ]}" : "" )}";
    }

    /// <summary>
    /// The compounds of a selector that stand for the root and the body of a document. Only the root is above the body, so a
    /// compound before the body that names no other type is the root.
    /// </summary>
    private static ( CssCompound? Root, CssCompound? Body ) RootAndBody( ImmutableArray<CssCompound> compounds ) => compounds switch
    {
        [ var body, .. ] when body.Names( HtmlTags.Body ) => ( null, body ),
        [ var root, { Combinator: CssSelector.Descendant or CssSelector.Child } body, .. ] when root.CanBe( HtmlTags.Html ) && body.Names( HtmlTags.Body ) => ( root, body ),
        [ var root, .. ] when root.Names( HtmlTags.Html ) || ( root.CanBe( HtmlTags.Html ) && CssSelector.IndexOfPseudoClass( root.Conditions, CssRules.RootPseudoClass ) >= 0 ) => ( root, null ),
        _ => ( null, null )
    };

    /// <summary>A selector whose element stands in a document that uses the stylesheet, or is the element of that document.</summary>
    private string InDocumentsThatUse( CssSelector selector, string use ) =>
        selector.Text.Insert( selector.Compounds[ ^ 1 ].ConditionsStart, $":where({Uses( use )}, {Uses( use )} *)" );

    private string Uses( string use ) => $"[{names.Styles}~=\"{use}\"]";
}
