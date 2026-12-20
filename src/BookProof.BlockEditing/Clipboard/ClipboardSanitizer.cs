using System.Xml;
using System.Xml.Linq;
using AngleSharp.Dom;
using AngleSharp.Html.Parser;
using Vipl.BookProof.BlockEditing.Localization;

namespace Vipl.BookProof.BlockEditing;

/// <summary>Parses clipboard HTML without a browsing context and emits only inert, supported inline content.</summary>
public static class ClipboardSanitizer
{
    public const int MaximumCharacters = 1_048_576;
    private const int MaximumDepth = 128;
    private const string FragmentStart = "<!--StartFragment-->";
    private const string FragmentEnd = "<!--EndFragment-->";

    public static SanitizedClipboard Prepare( ClipboardContent content, PasteMode mode, ValidationProfile profile, CancellationToken ct = default )
    {
        ct.ThrowIfCancellationRequested();
        profile.ValidateConfiguration();
        if ( !Enum.IsDefined( mode ) )
        {
            throw new InvalidDataException( BlockEditingErrors.ChoosePasteMode );
        }
        if ( content.Text?.Length > MaximumCharacters || content.Html?.Length > MaximumCharacters )
        {
            throw new InvalidDataException( BlockEditingErrors.ClipboardContentTooLarge );
        }
        var root = new XElement( XName.Get( HtmlTags.Span, XmlNamespaces.Xhtml ) );
        if ( content.Text is not null && ( mode != PasteMode.SupportedFormatting || content.Html is null ) )
        {
            Plain( root, content.Text! );
        }
        else if ( content.Html is { Length: > 0 } html )
        {
            using var document = new HtmlParser().ParseDocument( Fragment( html ) );
            foreach ( var child in document.Body!.ChildNodes )
            {
                Visit( child, root, profile, 0, ct );
            }
            TrimBlockBreaks( root );
        }
        else if ( content.Text is { } text )
        {
            Plain( root, text );
        }
        var value = Text( root );
        if ( value.Length == 0 && content.Text is { Length: > 0 } fallback )
        {
            root.RemoveNodes();
            Plain( root, fallback );
            value = Text( root );
        }
        if ( value.Length == 0 )
        {
            throw new InvalidDataException( BlockEditingErrors.ClipboardHasNoSupportedText );
        }
        if ( mode != PasteMode.SupportedFormatting && root.Descendants().Any( element => element.Name.LocalName != HtmlTags.LineBreak ) )
        {
            root.RemoveNodes();
            Plain( root, value );
        }
        var formatted = root.Descendants().Any( element => element.Name.LocalName != HtmlTags.LineBreak );
        return root.Descendants().Any( element => !profile.AllowedElements.Contains( element.Name.LocalName ) )
            ? throw new InvalidDataException( BlockEditingErrors.ProfileDisallowsPaste )
            : new( value, string.Concat( root.Nodes().Select( node => node.ToString( SaveOptions.DisableFormatting ) ) ), formatted );
    }

    private static void Plain( XElement parent, string text )
    {
        var lines = ValidText( text ).Replace( "\r\n", "\n", StringComparison.Ordinal ).Replace( '\r', '\n' ).Split( '\n' );
        for ( var index = 0; index < lines.Length; index ++ )
        {
            if ( index > 0 )
            {
                parent.Add( new XElement( parent.Name.Namespace + HtmlTags.LineBreak ) );
            }
            parent.Add( new XText( lines[ index ] ) );
        }
    }

    private static string ValidText( string text )
    {
        try
        {
            return XmlConvert.VerifyXmlChars( text );
        }
        catch ( XmlException error )
        {
            throw new InvalidDataException( BlockEditingErrors.ClipboardContainsInvalidCharacters, error );
        }
    }

    private static void Visit( INode node, XElement parent, ValidationProfile profile, int depth, CancellationToken ct )
    {
        ct.ThrowIfCancellationRequested();
        if ( depth > MaximumDepth )
        {
            throw new InvalidDataException( BlockEditingErrors.ClipboardMarkupTooDeep );
        }
        if ( node is IText text )
        {
            parent.Add( new XText( ValidText( text.Data ) ) );
            return;
        }
        if ( node is not IElement element || HtmlGrammar.IsExecutableElement( element.LocalName ) ||
            HtmlGrammar.DesignExcludedContainers.Contains( element.LocalName ) || element.LocalName is HtmlTags.Head or HtmlTags.Meta or HtmlTags.Link or HtmlTags.Base or HtmlTags.Noscript )
            return;
        switch ( element.LocalName )
        {
            case HtmlTags.Image:
                parent.Add( new XText( ValidText( element.GetAttribute( MarkupAttributes.Alt ) ?? "" ) ) );
                return;
            case HtmlTags.LineBreak:
                parent.Add( new XElement( parent.Name.Namespace + HtmlTags.LineBreak ) );
                return;
        }
        var block = HtmlGrammar.ProjectionBlocks.Contains( element.LocalName ) || element.LocalName == HtmlTags.HorizontalRule;
        if ( block )
        {
            Break( parent );
        }
        var format = InlineFormats.ForTag( element.LocalName );
        var tag = element.LocalName is HtmlTags.Strong or HtmlTags.Emphasis ? element.LocalName :
            format != InlineFormat.None ? InlineFormats.TagFor( format ) :
            HtmlGrammar.EditableInline.Contains( element.LocalName ) && element.LocalName != HtmlTags.Span ? element.LocalName : null;
        var href = element.LocalName == HtmlTags.Anchor ? element.GetAttribute( MarkupAttributes.Href ) : null;
        var link = href is not null && LinkUris.IsAllowedExternal( href ) && !LinkUris.IsExecutable( href ) && Uri.IsWellFormedUriString( href, UriKind.Absolute ) &&
            profile.AllowedElements.Contains( HtmlTags.Anchor ) && profile.AllowedAttributes.Contains( MarkupAttributes.Href );
        if ( link )
        {
            tag = HtmlTags.Anchor;
        }
        var target = tag is not null && profile.AllowedElements.Contains( tag ) ? new XElement( parent.Name.Namespace + tag ) : parent;
        if ( link )
        {
            target.SetAttributeValue( MarkupAttributes.Href, href );
        }
        if ( target != parent )
        {
            parent.Add( target );
        }
        foreach ( var child in element.ChildNodes )
        {
            Visit( child, target, profile, depth + 1, ct );
        }
        if ( block )
        {
            Break( parent );
        }
    }

    private static void Break( XElement parent )
    {
        if ( parent.Nodes().Any() && parent.LastNode is not XElement { Name.LocalName: HtmlTags.LineBreak } )
        {
            parent.Add( new XElement( parent.Name.Namespace + HtmlTags.LineBreak ) );
        }
    }

    private static void TrimBlockBreaks( XElement root )
    {
        while ( root.FirstNode is XElement { Name.LocalName: HtmlTags.LineBreak } first )
        {
            first.Remove();
        }
        while ( root.LastNode is XElement { Name.LocalName: HtmlTags.LineBreak } last )
        {
            last.Remove();
        }
    }

    private static string Text( XElement root ) => string.Concat( root.DescendantNodes().Select( node => node switch
    {
        XText text => text.Value,
        XElement { Name.LocalName: HtmlTags.LineBreak } => "\n",
        _ => ""
    } ) );

    private static string Fragment( string html )
    {
        var start = html.IndexOf( FragmentStart, StringComparison.OrdinalIgnoreCase );
        var end = html.IndexOf( FragmentEnd, StringComparison.OrdinalIgnoreCase );
        if ( start >= 0 && end >= start + FragmentStart.Length )
            return html[ ( start + FragmentStart.Length ) .. end ];
        var document = html.IndexOf( "<html", StringComparison.OrdinalIgnoreCase );
        return document > 0 ? html[ document .. ] : html;
    }
}
