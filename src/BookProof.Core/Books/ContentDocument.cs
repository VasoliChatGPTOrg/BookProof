using AngleSharp;
using AngleSharp.Dom;
using AngleSharp.Xhtml;

namespace BookProof.Core;

public sealed class ContentDocument
{
    // Explicit closing tags keep empty page-marker spans from swallowing following text on HTML reload.
    internal static readonly XhtmlMarkupFormatter Formatter = new( false );

    public required string Path { get; init; }
    public required string OriginalHtml { get; init; }
    public required IDocument Dom { get; init; }
    public long Revision { get; private set; }

    public bool Dirty
    {
        get;
        set
        {
            field = value;
            Revision ++;
        }
    }

    public void Edit( Action<IDocument> update )
    {
        ArgumentNullException.ThrowIfNull( update );
        try
        {
            update( Dom );
        }
        finally
        {
            Dirty = true;
        }
    }

    public string Title => Dom.QuerySelector( HtmlGrammar.TitleSelector )?.TextContent.Trim() ?? Path;

    public string Serialize()
    {
        if ( !Dirty )
            return OriginalHtml;
        using var clone = ( IDocument ) Dom.Clone( true );
        foreach ( var item in clone.QuerySelectorAll( HtmlGrammar.InjectedDecoration ) )
        {
            item.Remove();
        }

        foreach ( var meta in clone.QuerySelectorAll( HtmlGrammar.CharsetMetadata ) )
        {
            meta.SetAttribute( MarkupAttributes.Charset, "utf-8" );
        }

        foreach ( var meta in clone.QuerySelectorAll( HtmlGrammar.HttpEquivMetadata ) )
        {
            if ( string.Equals( meta.GetAttribute( MarkupAttributes.HttpEquiv ), "content-type", StringComparison.OrdinalIgnoreCase ) )
            {
                meta.SetAttribute( MarkupAttributes.Content, "application/xhtml+xml; charset=utf-8" );
            }
        }

        return "<?xml version=\"1.0\" encoding=\"utf-8\"?>\n" + clone.DocumentElement!.ToHtml( Formatter );
    }
}
