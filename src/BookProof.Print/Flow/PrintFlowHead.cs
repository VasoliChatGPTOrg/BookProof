using System.Globalization;
using AngleSharp.Dom;
using Vipl.BookProof.Print.Localization;

namespace Vipl.BookProof.Print;

/// <summary>
/// The head of the flow: each stylesheet the documents link, by its absolute address, and each style element, in an order
/// that keeps the order every document states them in, with the text of each for the book's print settings. A stylesheet that
/// only some documents use is written for those: it has a name, which each of them lists, and applies to them alone (#450).
/// So is a style element in the text, as drawings have: programs name their classes alike in every drawing they write.
/// A pair of stylesheets that two documents state in opposite order is written once more for the second.
/// </summary>
internal sealed class PrintFlowHead
{
    private readonly BookSnapshot _book;
    private readonly IReadOnlyList<PrintFlow.SourceDocument> _documents;
    private readonly List<Sheet> _sheets = [];

    /// <param name="book">The book whose stylesheets the documents link.</param>
    /// <param name="documents">The documents of the flow in their order.</param>
    /// <param name="repeated">The flow IDs of what a style element names in its own document.</param>
    /// <param name="findings">Where a stylesheet that cannot be read is reported.</param>
    internal PrintFlowHead( BookSnapshot book, IReadOnlyList<PrintFlow.SourceDocument> documents, PrintRepeatedIds repeated, ImmutableArray<PrintFinding>.Builder findings )
    {
        _book = book;
        _documents = documents;
        foreach ( var document in documents )
        {
            var last = - 1;
            foreach ( var element in document.Dom.Head?.Children ?? Enumerable.Empty<IElement>() )
            {
                if ( SheetOf( document, element, repeated, findings ) is { } sheet )
                {
                    last = Add( sheet, document.Path, last );
                }
            }

            foreach ( var element in document.Dom.Body?.Descendants<IElement>().Where( element => element.LocalName == HtmlTags.Style ).ToArray() ?? [] )
            {
                last = Add( StyleOf( document, element, repeated ), document.Path, last );

                // The element stays where selectors count it among its siblings.
                element.TextContent = "";
            }
        }
    }

    /// <summary>The names of the stylesheets most documents use, among those that not every document uses.</summary>
    internal ImmutableHashSet<string> UsedByMost =>
        [ .. _sheets.Where( sheet => sheet.Users.Count * 2 > _documents.Count ).Select( Use ).OfType<string>() ];

    /// <summary>The names of the stylesheets a document uses that not every document does, as its element lists them.</summary>
    internal string Uses( string documentPath ) => string.Join( " ", _sheets.Where( sheet => sheet.Users.Contains( documentPath ) ).Select( Use ).OfType<string>() );

    /// <summary>The list of names most documents share: what a page the print adds takes its style from.</summary>
    internal string UsualUses() => _documents.GroupBy( document => Uses( document.Path ), StringComparer.Ordinal ).MaxBy( group => group.Count() )?.Key ?? "";

    /// <summary>
    /// Writes the stylesheets into the head of the flow, then the profile's print-only CSS, which wins where the cascade compares
    /// order, and returns the text of each stylesheet of the book once, as written for a document, and of the print-only CSS.
    /// </summary>
    internal ImmutableArray<string> Write( IDocument flow, PrintStyles styles, PrintStyleUses uses, ImmutableArray<PrintFinding>.Builder findings )
    {
        var texts = ImmutableArray.CreateBuilder<string>();
        var read = new HashSet<string>( StringComparer.Ordinal );
        foreach ( var sheet in _sheets )
        {
            var element = sheet.Css is null ? ( IElement ) flow.Import( sheet.Element ) : Style( flow, sheet.Element );
            flow.Head!.AppendChild( element );
            var text = sheet.Css is null || PrintAuthorStyle.IsInDrawing( sheet.Element ) ? sheet.Css : styles.Stylesheet( sheet.Css, sheet.Origin );
            if ( text is not null )
            {
                element.TextContent = uses.Stylesheet( text, Use( sheet ) );
            }
            else if ( !sheet.IsRemote )
            {
                element.SetAttribute( MarkupAttributes.Href, PrintStyleUses.Address( sheet.Path!, Use( sheet ) ) );
            }

            if ( read.Add( sheet.Key ) && ( text ?? LinkedText( sheet, styles, findings ) ) is { } known )
            {
                texts.Add( known );
            }
        }

        if ( styles.PrintOnlyCss.Trim().Length == 0 )
            return texts.ToImmutable();
        var printOnly = flow.CreateElement( HtmlTags.Style );
        printOnly.TextContent = uses.Stylesheet( styles.PrintOnlyCss, null );
        flow.Head!.AppendChild( printOnly );
        texts.Add( styles.PrintOnlyCss );
        return texts.ToImmutable();
    }

    /// <summary>
    /// Notes that a document uses a stylesheet behind the one at <paramref name="last"/>, and returns its place: the first that
    /// keeps the document's order, or a new one at the end.
    /// </summary>
    private int Add( Sheet sheet, string documentPath, int last )
    {
        // Within a document a stylesheet stated twice counts where it is stated last, but its first place already applies it.
        if ( _sheets.FindIndex( known => known.Key == sheet.Key && known.Users.Contains( documentPath ) ) >= 0 )
            return last;
        var place = _sheets.FindIndex( last + 1, known => known.Key == sheet.Key );
        if ( place < 0 )
        {
            place = _sheets.Count;
            _sheets.Add( sheet );
        }

        _sheets[ place ].Users.Add( documentPath );
        return place;
    }

    /// <summary>The name the documents that use a stylesheet list, or null for one that every document uses or that is never loaded.</summary>
    private string? Use( Sheet sheet ) =>
        sheet.IsRemote || sheet.Users.Count == _documents.Count ? null : string.Create( CultureInfo.InvariantCulture, $"{_sheets.IndexOf( sheet ) + 1}" );

    /// <summary>
    /// The stylesheet an element of a head states, or null where it states none. A remote one keeps its address, which the
    /// render context reports as unavailable when the engine asks for it; one that leaves the book is reported here.
    /// </summary>
    private static Sheet? SheetOf( PrintFlow.SourceDocument document, IElement element, PrintRepeatedIds repeated, ImmutableArray<PrintFinding>.Builder findings )
    {
        if ( element.LocalName == HtmlTags.Style )
            return StyleOf( document, element, repeated );
        var media = Media( element );
        if ( !element.Matches( HtmlGrammar.StylesheetLinks ) )
            return null;
        var href = element.GetAttribute( MarkupAttributes.Href )!;
        if ( Book.IsRemote( href ) )
            return new( href + media, element, null, href, href, true );
        if ( PrintFlow.ResolvePath( document.Path, href ) is { } path )
            return new( path + media, element, null, path, document.Path, false );
        findings.Add( new( PrintFindingKind.UnavailableResource, ErrorText.Format( PrintText.ThePrintLayoutCannotLoadAResource, href ), document.Path ) );
        return null;
    }

    private static Sheet StyleOf( PrintFlow.SourceDocument document, IElement element, PrintRepeatedIds repeated )
    {
        var css = repeated.InStyle( document.Path, element.TextContent );
        return new( css + Media( element ), element, css, null, document.Path, false );
    }

    private static string Media( IElement element ) => "\n" + element.GetAttribute( MarkupAttributes.Media );

    /// <summary>A style element of the flow for one of a document, which can be an element of a drawing.</summary>
    private static IElement Style( IDocument flow, IElement element )
    {
        var style = flow.CreateElement( HtmlTags.Style );
        foreach ( var attribute in element.Attributes.Where( attribute => attribute.NamespaceUri is null && attribute.Name != MarkupAttributes.Id ) )
        {
            style.SetAttribute( attribute.Name, attribute.Value );
        }

        return style;
    }

    /// <summary>The text of a linked stylesheet as the print uses it, or null where the book does not hold it or it does not decode.</summary>
    private string? LinkedText( Sheet sheet, PrintStyles styles, ImmutableArray<PrintFinding>.Builder findings )
    {
        if ( sheet.IsRemote || !_book.TryGetResource( sheet.Path!, out var bytes ) )
            return null;
        try
        {
            return styles.Stylesheet( Book.Decode( bytes ), sheet.Path! );
        }
        catch ( DecoderFallbackException )
        {
            findings.Add( new( PrintFindingKind.UnavailableResource, ErrorText.Format( PrintText.ThePrintLayoutCannotLoadAResource, sheet.Path ), sheet.Origin ) );
            return null;
        }
    }

    /// <summary>A stylesheet at one place of the flow's order, and the documents that use it there.</summary>
    /// <param name="Key">What makes two elements state the same stylesheet: its address or its text, and its media.</param>
    /// <param name="Element">The first element that states it.</param>
    /// <param name="Css">The text of a style element; null for a linked stylesheet.</param>
    /// <param name="Path">The book path or the remote address of a linked stylesheet; null for a style element.</param>
    /// <param name="Origin">The document that states it first.</param>
    /// <param name="IsRemote">Whether it lies outside the book and is never loaded.</param>
    private sealed record Sheet( string Key, IElement Element, string? Css, string? Path, string Origin, bool IsRemote )
    {
        public HashSet<string> Users { get; } = new( StringComparer.Ordinal );
    }
}
