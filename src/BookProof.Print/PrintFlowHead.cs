using AngleSharp.Dom;
using Vipl.BookProof.Print.Localization;

namespace Vipl.BookProof.Print;

/// <summary>
/// The head of the flow: each stylesheet the documents link, by its absolute address, and each style element, once and in
/// the order the documents first state them, with the text of each in that order for the book's print settings. In one
/// flow every stylesheet applies to every document, so a document whose stylesheets differ from the first document's is
/// a finding.
/// </summary>
internal sealed class PrintFlowHead( IDocument flow, BookSnapshot book, PrintStyles styles )
{
    private readonly HashSet<string> _linked = new( StringComparer.Ordinal );
    private readonly HashSet<string> _styles = new( StringComparer.Ordinal );
    private readonly ImmutableArray<string>.Builder _stylesheets = ImmutableArray.CreateBuilder<string>();
    private ImmutableHashSet<string>? _firstDocumentLinks;

    internal ImmutableArray<string> Stylesheets => _stylesheets.ToImmutable();

    internal void Add( PrintFlow.SourceDocument document, ImmutableArray<PrintFinding>.Builder findings )
    {
        var links = ImmutableHashSet.CreateBuilder<string>( StringComparer.Ordinal );
        foreach ( var element in document.Dom.Head?.Children ?? Enumerable.Empty<IElement>() )
        {
            if ( element.Matches( HtmlGrammar.StylesheetLinks ) )
            {
                AddLink( document.Path, element, links, findings );
            }
            else if ( element.LocalName == HtmlTags.Style && _styles.Add( element.TextContent ) )
            {
                var style = flow.Import( element );
                style.TextContent = styles.Stylesheet( element.TextContent, document.Path );
                _stylesheets.Add( style.TextContent );
                flow.Head!.AppendChild( style );
            }
        }

        _firstDocumentLinks ??= links.ToImmutable();
        if ( !_firstDocumentLinks.SetEquals( links ) )
        {
            findings.Add( new( PrintFindingKind.StylesheetsApplyToWholeFlow, ErrorText.Format( PrintText.ThePrintLayoutAppliesEveryStylesheetToTheWholeBook, document.Path ),
                document.Path ) );
        }
    }

    /// <summary>Adds the profile's print-only CSS after every stylesheet of the book, so that it wins where the cascade compares order.</summary>
    internal void AddPrintOnly( string css )
    {
        if ( css.Trim().Length == 0 )
            return;
        var style = flow.CreateElement( HtmlTags.Style );
        style.TextContent = css;
        flow.Head!.AppendChild( style );
        _stylesheets.Add( css );
    }

    /// <summary>
    /// Adds a linked stylesheet. A remote one keeps its address, which the render context reports as unavailable when the
    /// engine asks for it; one that leaves the book is reported here.
    /// </summary>
    private void AddLink( string documentPath, IElement element, ImmutableHashSet<string>.Builder links, ImmutableArray<PrintFinding>.Builder findings )
    {
        var href = element.GetAttribute( MarkupAttributes.Href )!;
        if ( Book.IsRemote( href ) )
        {
            links.Add( href );
            if ( _linked.Add( href ) )
            {
                flow.Head!.AppendChild( flow.Import( element ) );
            }
            return;
        }

        if ( PrintFlow.ResolvePath( documentPath, href ) is not { } path )
        {
            findings.Add( new( PrintFindingKind.UnavailableResource, ErrorText.Format( PrintText.ThePrintLayoutCannotLoadAResource, href ), documentPath ) );
            return;
        }

        links.Add( path );
        if ( !_linked.Add( path ) )
            return;

        var link = ( IElement ) flow.Import( element );
        link.SetAttribute( MarkupAttributes.Href, BookRenderContext.ResourceUri( path ).AbsoluteUri );
        flow.Head!.AppendChild( link );
        if ( !book.TryGetResource( path, out var bytes ) )
            return;
        try
        {
            _stylesheets.Add( styles.Stylesheet( Book.Decode( bytes ), path ) );
        }
        catch ( DecoderFallbackException )
        {
            findings.Add( new( PrintFindingKind.UnavailableResource, ErrorText.Format( PrintText.ThePrintLayoutCannotLoadAResource, path ), documentPath ) );
        }
    }
}
