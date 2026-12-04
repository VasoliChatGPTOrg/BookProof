using System.Xml.Linq;

namespace Vipl.BookProof.Core;

public sealed record CaptionTarget( string Kind, string Text );

public static class SourceCaptions
{
    private static bool IsContainer( string tag ) => tag is HtmlTags.Figure or HtmlTags.Table;

    public static CaptionTarget? Describe( string source, int anchor, int active, CancellationToken ct = default )
    {
        var bounds = Find( source, anchor, active, ct );
        if ( bounds is null )
            return null;
        using var tree = new XhtmlSourceEdit( source, ct );
        var container = Container( tree, bounds );
        return new( container.Name.LocalName, Caption( container )?.Value ?? "" );
    }

    internal static SourceStructureResult Apply( string source, int anchor, int active, string text, ValidationProfile profile, CancellationToken ct )
    {
        var bounds = Find( source, anchor, active, ct ) ?? throw new InvalidDataException( ErrorText.SelectFigureOrTableForCaption );
        using var tree = new XhtmlSourceEdit( source, ct );
        var container = Container( tree, bounds );
        var caption = Update( tree, container, text, profile, ct );
        var pointer = new XhtmlSourceEdit.Pointer( caption ?? container, 0 );
        return tree.Complete( container, bounds.Start, bounds.End, new( pointer, pointer, false ), ct );
    }

    internal static XElement? Update( XhtmlSourceEdit tree, XElement container, string text, ValidationProfile profile, CancellationToken ct )
    {
        var name = CaptionName( container );
        if ( !profile.AllowedElements.Contains( name.LocalName ) )
        {
            throw new InvalidDataException( ErrorText.CaptionDisallowedByProfile );
        }
        var caption = Caption( container );
        if ( caption is null )
        {
            if ( text.Length == 0 )
                return null;
            caption = new( name, text );
            container.AddFirst( caption );
        }
        else if ( caption.Value != text )
        {
            if ( text.Length == 0 && !caption.DescendantsAndSelf().Any( element => element.HasAttributes ) )
            {
                caption.Remove();
                return null;
            }
            tree.ReplaceText( caption, text, ct );
        }
        return caption;
    }

    private static XElement? Caption( XElement container )
    {
        var captions = container.Elements( CaptionName( container ) ).Take( 2 ).ToArray();
        if ( captions.Length > 1 )
        {
            throw new InvalidDataException( ErrorText.CaptionIsAmbiguous );
        }
        return captions.FirstOrDefault();
    }

    private static XName CaptionName( XElement container ) => container.Name.Namespace +
        ( container.Name.LocalName == HtmlTags.Figure ? HtmlTags.FigureCaption : HtmlTags.Caption );

    private static XElement Container( XhtmlSourceEdit tree, SourceElement bounds ) =>
        tree.Document.Descendants().Single( element => XhtmlSourceEdit.Span( element ).Start == bounds.Start );

    private static SourceElement? Find( string source, int anchor, int active, CancellationToken ct ) =>
        SourceStructure.FindBodyElement( source, anchor, active, element => !element.Empty && IsContainer( element.Local ), ct );
}
