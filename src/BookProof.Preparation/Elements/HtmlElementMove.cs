using System.Text;
using System.Xml;
using Vipl.BookProof.BookModel.Localization;

namespace Vipl.BookProof.Preparation;

/// <summary>Where moved elements go relative to the destination element.</summary>
public enum HtmlMovePosition
{
    Before, After, FirstChild, LastChild
}

/// <summary>Why a document's move cannot be written; <see cref="None"/> when it can.</summary>
public enum HtmlMoveRefusal
{
    None,

    /// <summary>The destination selector chooses no element in the document of the moved elements; moves stay within one document.</summary>
    NoDestinationInDocument,

    /// <summary>The destination selector chooses more than one element, so the place is ambiguous.</summary>
    AmbiguousDestination,

    /// <summary>The destination is a moved element or lies inside one, so the move would put an element inside itself.</summary>
    DestinationInsideMovedElement,

    /// <summary>The moved elements may not stand at the destination: an empty element has no children, the body has no siblings, or the parent's content model refuses them.</summary>
    StructureNotAllowed
}

/// <summary>
/// One move of elements within each content document (#601): the elements its source selector chooses in the body go before,
/// after, or as the first or last children of the one element its destination selector chooses in the same document. Each
/// selector is a CSS selector or an XPath expression starting with a slash or a parenthesis. It is its own kind of operation,
/// not an element operation of an HTML transform rule.
/// </summary>
public sealed record HtmlMoveRule( string Name, string Source, string Destination, HtmlMovePosition Position );

/// <summary>
/// What one document's move would do: the moved elements and their ids, the destination, and why it cannot be written if it
/// cannot. Ids move with their elements within the document, so every link, NCX entry, citation and annotation that names them
/// still finds them.
/// </summary>
public sealed record HtmlMoveFinding( string Path,
    ImmutableArray<string> Moved,
    ImmutableArray<string> MovedIds,
    string Destination,
    HtmlMovePosition Position,
    HtmlMoveRefusal Refusal,
    string MovedMarkup );

/// <summary>
/// A dry run of a move over the Revision: one finding per document whose elements the source selector chooses, and the source
/// of each document as the move would leave it. It can be written only when no document refuses, as one undoable step.
/// </summary>
public sealed class HtmlMovePreview
{
    internal HtmlMovePreview( EditingSession? owner, HtmlMoveRule rule, ImmutableArray<HtmlMoveFinding> findings, ImmutableArray<SourceFileTransformation> changes ) =>
        ( Owner, Rule, Findings, Changes ) = ( owner, rule, findings, changes );

    internal EditingSession? Owner { get; }

    public HtmlMoveRule Rule { get; }

    public ImmutableArray<HtmlMoveFinding> Findings { get; }

    /// <summary>Each document the move changes, with its source before and after.</summary>
    public ImmutableArray<SourceFileTransformation> Changes { get; }

    /// <summary>Whether the move changes something and no document refuses it.</summary>
    public bool CanApply => Changes.Length > 0 && Findings.All( finding => finding.Refusal == HtmlMoveRefusal.None );
}

/// <summary>
/// Plans a move of elements as a dry run over copies of the given documents (#601). Elements nested in other moved elements move
/// with them. Every source text the move does not take or insert keeps its exact text, and the sources given are never changed.
/// </summary>
public static class HtmlMovePipeline
{
    /// <exception cref="BookOperationRefusedException">A selector cannot be read.</exception>
    /// <exception cref="InvalidDataException">A document is not well-formed XML.</exception>
    public static HtmlMovePreview Preview( HtmlMoveRule rule, IReadOnlyList<TransformSource> documents, CancellationToken ct = default ) => Run( rule, documents, null, ct );

    internal static HtmlMovePreview Run( HtmlMoveRule rule, IReadOnlyList<TransformSource> documents, EditingSession? owner, CancellationToken ct )
    {
        ArgumentNullException.ThrowIfNull( rule );
        ArgumentNullException.ThrowIfNull( documents );
        ArgumentOutOfRangeException.ThrowIfNotEqual( Enum.IsDefined( rule.Position ), true, nameof( rule ) );
        foreach ( var selector in new[] { rule.Source, rule.Destination } )
        {
            if ( SelectorProblem( selector ) is { } problem )
            {
                throw new BookOperationRefusedException( ErrorText.Format( PreparationText.CssRuleSelectorNotValid, rule.Name, problem ) );
            }
        }

        List<HtmlMoveFinding> findings = [];
        List<SourceFileTransformation> changes = [];
        foreach ( var document in documents )
        {
            ct.ThrowIfCancellationRequested();
            if ( Plan( rule, document, ct ) is not { } planned )
                continue;
            findings.Add( planned.Finding );
            if ( planned.After is { } after && after != document.Source )
            {
                changes.Add( new( document.Path, document.Source, after, [] ) );
            }
        }

        return new( owner, rule, [ .. findings ], [ .. changes ] );
    }

    /// <summary>The move in one document, or null when the source selector chooses nothing there.</summary>
    private static ( HtmlMoveFinding Finding, string? After )? Plan( HtmlMoveRule rule, TransformSource document, CancellationToken ct )
    {
        SourceElement[] elements;
        try
        {
            elements = [ .. SourceXml.Read( document.Source, ct ) ];
        }
        catch ( XmlException error )
        {
            throw new InvalidDataException( ErrorText.Format( BookModelErrors.Message, document.Path, FailureReason.Of( error ) ), error );
        }

        var byStart = elements.ToDictionary( element => element.Start );
        var selectors = new DocumentSelectors( document );
        var chosen = Elements( selectors.Select( rule.Source ), byStart ).Where( element => element.InBody && !IsFrame( element ) ).ToList();
        // An element inside another moved element moves with it.
        var moved = chosen.Where( element => !chosen.Any( outer => outer != element && outer.Start <= element.Start && element.End <= outer.End ) ).ToArray();
        if ( moved.Length == 0 )
            return null;

        var destinations = Elements( selectors.Select( rule.Destination ), byStart ).Where( element => element.InBody || element.Local == HtmlTags.Body ).ToArray();
        var refusal = destinations switch
        {
            [] => HtmlMoveRefusal.NoDestinationInDocument,
            [ _, _, .. ] => HtmlMoveRefusal.AmbiguousDestination,
            [ var target ] when moved.Any( element => element.Start <= target.Start && target.End <= element.End ) => HtmlMoveRefusal.DestinationInsideMovedElement,
            [ var target ] when !Allowed( target, rule.Position, moved, elements ) => HtmlMoveRefusal.StructureNotAllowed,
            _ => HtmlMoveRefusal.None
        };
        var markup = string.Concat( moved.Select( element => document.Source[ element.Start .. element.End ] ) );
        var finding = new HtmlMoveFinding( document.Path,
            [ .. moved.Select( DocumentSelectors.Label ) ],
            [ .. elements.Where( inner => moved.Any( element => element.Start <= inner.Start && inner.End <= element.End ) ).Select( inner => inner.Id ).OfType<string>() ],
            destinations is [ var only ] ? DocumentSelectors.Label( only ) : string.Join( ", ", destinations.Select( DocumentSelectors.Label ) ),
            rule.Position,
            refusal,
            markup );
        return ( finding, refusal == HtmlMoveRefusal.None ? Moved( document.Source, moved, Insertion( destinations[ 0 ], rule.Position ), markup ) : null );
    }

    private static IEnumerable<SourceElement> Elements( IEnumerable<int> starts, Dictionary<int, SourceElement> byStart ) =>
        starts.Select( byStart.GetValueOrDefault ).OfType<SourceElement>();

    /// <summary>The document's frame never moves: html, head and body stay where they are.</summary>
    private static bool IsFrame( SourceElement element ) => element.Local is HtmlTags.Html or HtmlTags.Head or HtmlTags.Body;

    /// <summary>Whether the moved elements may stand at the place: the new parent's content model must admit each of them.</summary>
    private static bool Allowed( SourceElement target, HtmlMovePosition position, IEnumerable<SourceElement> moved, IReadOnlyList<SourceElement> elements )
    {
        string? parent;
        if ( position is HtmlMovePosition.FirstChild or HtmlMovePosition.LastChild )
        {
            if ( target.Empty )
                return false;
            parent = target.Local;
        }
        else
        {
            if ( target.Local == HtmlTags.Body )
                return false;
            parent = elements.LastOrDefault( element => element.Start < target.Start && target.End <= element.End && element.Depth == target.Depth - 1 )?.Local;
        }

        return moved.All( element => HtmlGrammar.CanCompleteChild( parent, element.Local ) );
    }

    private static int Insertion( SourceElement target, HtmlMovePosition position ) => position switch
    {
        HtmlMovePosition.Before => target.Start,
        HtmlMovePosition.After => target.End,
        HtmlMovePosition.FirstChild => target.OpenEnd,
        _ => target.CloseStart
    };

    /// <summary>The source with the moved elements taken from their places and inserted together at the insertion offset.</summary>
    private static string Moved( string source, IReadOnlyList<SourceElement> moved, int insertion, string markup )
    {
        var text = new StringBuilder( source );
        List<( int Start, int Length, string Text )> edits = [ .. moved.Select( element => ( element.Start, element.End - element.Start, "" ) ), ( insertion, 0, markup ) ];
        // A removal ending where the insertion stands is applied first, so the insertion keeps its place.
        foreach ( var edit in edits.OrderByDescending( edit => edit.Start ).ThenByDescending( edit => edit.Length ) )
        {
            text.Remove( edit.Start, edit.Length ).Insert( edit.Start, edit.Text );
        }

        return text.ToString();
    }

    /// <summary>What the local parser says against a selector, or null when it reads it.</summary>
    private static string? SelectorProblem( string selector )
    {
        if ( string.IsNullOrWhiteSpace( selector ) || selector.Length > StructureXPath.MaximumLength )
            return selector;
        if ( !DocumentSelectors.UsesXPath( selector ) )
            return CssTransformRuleSet.SelectorFault( selector );
        try
        {
            return StructureXPath.Parse( selector ).IsOff ? ErrorText.Format( PreparationText.XPathExpressionNotNodeSet, selector ) : null;
        }
        catch ( InvalidDataException error )
        {
            return error.Message;
        }
    }
}
