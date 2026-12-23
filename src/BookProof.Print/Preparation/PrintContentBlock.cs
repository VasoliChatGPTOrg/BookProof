using System.Text.RegularExpressions;
using AngleSharp.Dom;

namespace Vipl.BookProof.Print;

/// <summary>
/// A block element of a content document with the content of its own (#427): what stands in it, but in no block inside it.
/// </summary>
/// <param name="StartTag">The ordinal of its start tag among the start tags of the document.</param>
/// <param name="Position">The block as the layout of the pages names it.</param>
/// <param name="SourceOffset">The offset of its start tag in the text of the document.</param>
/// <param name="Tags">Its start tag and those of the markup inside it, as the document states them.</param>
/// <param name="Content">Its own markup and text; two blocks with the same content are the same to a reader.</param>
/// <param name="Text">Its own text with white space collapsed, except in preformatted text.</param>
/// <param name="Images">How many images stand in it.</param>
internal sealed partial record PrintContentBlock( string Name, int StartTag, PrintPosition Position, int SourceOffset, ImmutableArray<string> Tags, string Content, string Text, int Images )
{
    /// <summary>The letters and digits of the text without case and marks, which stay when preparing the copy joins, splits or marks up blocks.</summary>
    internal string Letters { get; init; } = LettersOf( Text );

    /// <summary>Whether the block prints something of its own, unlike a container of other blocks or a blank paragraph.</summary>
    internal bool Shows => HasText || Images > 0 || Name == HtmlTags.HorizontalRule;

    internal bool HasText => !string.IsNullOrWhiteSpace( Text );

    private static string LettersOf( string text ) => string.Concat( text.Normalize( NormalizationForm.FormKD )
        .Where( character => char.IsLetterOrDigit( character ) || char.IsSurrogate( character ) )
        .Select( char.ToLowerInvariant ) );

    /// <summary>White space that a line of text shows as one space; a no-break space is a character of the text.</summary>
    [ GeneratedRegex( @"[ \t\r\n\f]+" ) ]
    private static partial Regex WhiteSpace();

    /// <summary>The own content of a block while its document is read.</summary>
    internal sealed class Builder( string name, int startTag, StructureAnchor anchor, int sourceOffset )
    {
        private readonly ImmutableArray<string>.Builder _tags = ImmutableArray.CreateBuilder<string>();
        private readonly StringBuilder _content = new();
        private readonly StringBuilder _text = new();
        private int _images;

        internal void Open( IElement element )
        {
            var tag = $"<{element.LocalName}{string.Concat( element.Attributes
                .Where( attribute => !attribute.Name.StartsWith( MarkupAttributes.Xmlns, StringComparison.Ordinal ) )
                .Select( attribute => $" {attribute.Name}=\"{attribute.Value}\"" ) )}>";
            _tags.Add( tag );
            _content.Append( tag );
            if ( element.LocalName == HtmlTags.LineBreak )
            {
                _text.Append( '\n' );
            }

            _images += element.LocalName is HtmlTags.Image or HtmlTags.Svg ? 1 : 0;
        }

        internal void Close( IElement element ) => _content.Append( "</" ).Append( element.LocalName ).Append( '>' );

        internal void Append( string text )
        {
            _content.Append( text );
            _text.Append( text );
        }

        /// <summary>Content that no page shows, such as a stylesheet inside the body.</summary>
        internal void AppendHidden( string content ) => _content.Append( content );

        /// <summary>A block inside this one stands between what comes before and after it.</summary>
        internal void Interrupt() => Append( " " );

        internal PrintContentBlock Build() => new( name, startTag, new( anchor.Path, anchor.Fragment ), sourceOffset, _tags.ToImmutable(), Shown( _content ), Shown( _text ), _images );

        private string Shown( StringBuilder value ) => name == HtmlTags.Preformatted ? value.ToString() : WhiteSpace().Replace( value.ToString(), " " ).Trim( ' ' );
    }
}
