using System.Runtime.InteropServices;
using System.Text;
using AngleSharp;
using AngleSharp.Dom;
using AngleSharp.Xhtml;

namespace Vipl.BookProof.BookModel;

public sealed class ContentDocument
{
    // Explicit closing tags keep empty page-marker spans from swallowing following text on HTML reload.
    private static readonly XhtmlFormatter Formatter = new();

    /// <summary>Writes XML: a script or style sheet is text there, so its markup characters are escaped like any others.</summary>
    private sealed class XhtmlFormatter() : XhtmlMarkupFormatter( false )
    {
        public override string LiteralText( ICharacterData text ) => Text( text );
    }

    public required string Path { get; init; }
    public required string OriginalHtml { get; init; }

    private long? _observedMutation;
    private long _revision;
    private string? _serialized;
    private ImmutableArray<byte> _encoded;

    public required IDocument Dom
    {
        get;
        init
        {
            field = value;
            _observedMutation = NativeMutation;
        }
    }

    public long Revision
    {
        get
        {
            ObserveDom();
            return _revision;
        }
    }

    public bool Dirty
    {
        get
        {
            ObserveDom();
            return field;
        }
        private set
        {
            field = value;
            _observedMutation = NativeMutation;
            _revision ++;
            _serialized = null;
            _encoded = default;
        }
    }

    private long? NativeMutation => ( Dom as Document )?.MutationVersion;

    private void ObserveDom()
    {
        if ( NativeMutation != _observedMutation )
        {
            Dirty = true;
        }
    }

    // Injected styles participate in viewing and analysis but are omitted from saved markup.
    internal void AddStylesheetDecoration( string path, string css )
    {
        ObserveDom();
        var style = Dom.CreateElement( HtmlTags.Style );
        style.SetAttribute( MarkupAttributes.DataBookproofInjected, path );
        style.TextContent = css;
        Dom.Head?.AppendChild( style );
        _observedMutation = NativeMutation;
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

    public string Serialize() => Dirty ? _serialized ??= SerializeXhtml( Dom, normalizeEncoding: true ) : OriginalHtml;

    internal ImmutableArray<byte> SerializeUtf8()
    {
        var source = Serialize();
        if ( _encoded.IsDefault )
        {
            _encoded = ImmutableCollectionsMarshal.AsImmutableArray( Encoding.UTF8.GetBytes( source ) );
        }
        return _encoded;
    }

    /// <summary>Serializes a clean copy without editor decorations. Export also normalizes charset metadata.</summary>
    public static string SerializeXhtml( IDocument document, bool normalizeEncoding )
    {
        using var clone = ( IDocument ) document.Clone();
        foreach ( var item in clone.QuerySelectorAll( HtmlGrammar.InjectedDecoration ) )
        {
            item.Remove();
        }

        if ( normalizeEncoding )
        {
            NormalizeCharsetMetadata( clone );
        }

        return XmlSyntax.Utf8Declaration + clone.DocumentElement.ToHtml( Formatter );
    }

    private static void NormalizeCharsetMetadata( IDocument document )
    {
        foreach ( var meta in document.QuerySelectorAll( HtmlGrammar.CharsetMetadata ) )
        {
            meta.SetAttribute( MarkupAttributes.Charset, "utf-8" );
        }

        foreach ( var meta in document.QuerySelectorAll( HtmlGrammar.HttpEquivMetadata ) )
        {
            if ( string.Equals( meta.GetAttribute( MarkupAttributes.HttpEquiv ), "content-type", StringComparison.OrdinalIgnoreCase ) )
            {
                // HTML names this one value for the declaration, in its XML syntax as well.
                meta.SetAttribute( MarkupAttributes.Content, EpubFormat.Html + EpubFormat.Utf8Parameter );
            }
        }
    }
}
