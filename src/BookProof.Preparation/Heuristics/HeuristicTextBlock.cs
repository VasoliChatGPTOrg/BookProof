using System.Collections.Frozen;
using System.Globalization;
using System.Text;

namespace Vipl.BookProof.Preparation;

/// <summary>
/// The visible text of one phrasing-only block with the source range behind every UTF-16 character. A line break reads as a
/// line feed; note references, page markers and ruby annotations read as nothing and leave a break position instead.
/// </summary>
internal sealed class HeuristicTextBlock
{
    /// <summary>Elements whose phrasing content the heuristics read as one block of text.</summary>
    internal static FrozenSet<string> Tags { get; } = HtmlGrammar.ContextTextBlocks
        .Where( tag => tag != HtmlTags.Preformatted )
        .Append( HtmlTags.Div )
        .ToFrozenSet( StringComparer.Ordinal );

    private static readonly FrozenSet<string> SilentElements = new[] { HtmlTags.RubyText, HtmlTags.RubyParenthesis }.ToFrozenSet( StringComparer.Ordinal );

    private HeuristicTextBlock( SourceElement element, int index, bool runningText )
    {
        Element = element;
        Index = index;
        RunningText = runningText;
    }

    internal SourceElement Element { get; }

    /// <summary>The element's position in the document's ordered element list.</summary>
    internal int Index { get; }

    /// <summary>Whether the block is running body text, where rules may join, remove or rewrite whole blocks.</summary>
    internal bool RunningText { get; }

    internal string Text { get; private set; } = "";
    internal ImmutableArray<SourceTextRange> Origins { get; private set; } = [];

    /// <summary>The text as a reader sees it: every run of white space as one space, format characters dropped, no outer spaces.</summary>
    internal string VisibleText { get; private set; } = "";

    /// <summary>Text positions where a skipped note reference, page marker or annotation stands.</summary>
    internal ImmutableArray<int> Breaks { get; private set; } = [];

    /// <summary>The block holds an image, which shows content without text.</summary>
    internal bool HasEmbeddedContent { get; private set; }

    /// <summary>A descendant carries an ID, semantics or a link, or is a note reference or page marker that must survive.</summary>
    internal bool HasMarkedDescendant { get; private set; }

    /// <summary>The block holds a comment, CDATA section or processing instruction the text does not show.</summary>
    internal bool HasOpaqueMarkup { get; private set; }

    internal bool IsParagraph => Element.Local == HtmlTags.Paragraph;

    /// <summary>A paragraph or a phrasing-only division: the blocks OCR output splits, joins and leaves empty.</summary>
    internal bool IsLine => Element.Local is HtmlTags.Paragraph or HtmlTags.Div;

    internal bool IsBlank => VisibleText.Length == 0;

    /// <summary>The position of the last character that is not white space, or -1; a trailing soft hyphen counts.</summary>
    internal int LastNonSpace
    {
        get
        {
            var index = Text.Length - 1;
            while ( index >= 0 && char.IsWhiteSpace( Text[ index ] ) )
            {
                index --;
            }

            return index;
        }
    }

    /// <summary>The position of the first character that is not white space, or -1.</summary>
    internal int FirstNonSpace
    {
        get
        {
            var index = 0;
            while ( index < Text.Length && char.IsWhiteSpace( Text[ index ] ) )
            {
                index ++;
            }

            return index < Text.Length ? index : - 1;
        }
    }

    /// <summary>Whether the characters from <paramref name="first"/> to <paramref name="last"/> come from one stretch of source text, with no markup between them.</summary>
    internal bool Contiguous( int first, int last )
    {
        for ( var index = first + 1; index <= last; index ++ )
        {
            if ( Origins[ index ].Offset != Origins[ index - 1 ].Offset + Origins[ index - 1 ].Length )
                return false;
        }

        return true;
    }

    internal static HeuristicTextBlock Read( HeuristicDocumentModel document, int index, bool runningText, CancellationToken ct )
    {
        var block = new HeuristicTextBlock( document.Elements[ index ], index, runningText );
        if ( !block.Element.Empty )
        {
            block.ReadContent( document, ct );
        }

        return block;
    }

    private void ReadContent( HeuristicDocumentModel document, CancellationToken ct )
    {
        var source = document.Source;
        var text = new StringBuilder();
        var origins = ImmutableArray.CreateBuilder<SourceTextRange>();
        var breaks = ImmutableArray.CreateBuilder<int>();
        for ( var offset = Element.OpenEnd; offset < Element.CloseStart; )
        {
            if ( source[ offset ] != '<' )
            {
                var textEnd = source.IndexOf( '<', offset, Element.CloseStart - offset ) is var next and >= 0 ? next : Element.CloseStart;
                TypographyText.Decode( source, offset, textEnd, text, origins, ct );
                offset = textEnd;
                continue;
            }

            var closing = source.AsSpan( offset ).StartsWith( "</" );
            if ( closing || !document.TryElementAt( offset, out var element ) )
            {
                HasOpaqueMarkup |= !closing;
                offset = SourceFormatting.TagEnd( source, offset );
                continue;
            }

            HasMarkedDescendant |= IsMarked( element );
            if ( element.Local == HtmlTags.LineBreak )
            {
                text.Append( '\n' );
                origins.Add( new( element.Start, element.End - element.Start ) );
                offset = element.End;
            }
            else if ( element.IsSemanticReference || SilentElements.Contains( element.Local ) )
            {
                breaks.Add( text.Length );
                offset = element.End;
            }
            else
            {
                HasEmbeddedContent |= element.Local == HtmlTags.Image;
                offset = element.OpenEnd;
            }
        }

        Text = text.ToString();
        Origins = origins.ToImmutable();
        Breaks = breaks.ToImmutable();
        VisibleText = Collapse( Text );
    }

    private static bool IsMarked( SourceElement element ) => element.IsSemanticReference || element.Id is not null || element.Types is not null ||
        element.Role is not null || element.Local == HtmlTags.Anchor && ( element.Attribute( MarkupAttributes.Href, "" ) is not null ||
            element.Attribute( MarkupAttributes.Name, "" ) is not null );

    /// <summary>Reads every run of white space as one space and drops invisible format characters such as a soft hyphen.</summary>
    private static string Collapse( string text )
    {
        var collapsed = new StringBuilder( text.Length );
        foreach ( var character in text )
        {
            if ( char.IsWhiteSpace( character ) )
            {
                if ( collapsed.Length > 0 && collapsed[ ^ 1 ] != ' ' )
                {
                    collapsed.Append( ' ' );
                }
            }
            else if ( char.GetUnicodeCategory( character ) != UnicodeCategory.Format )
            {
                collapsed.Append( character );
            }
        }

        return collapsed.ToString().TrimEnd( ' ' );
    }
}

/// <summary>Words as the dehyphenation evidence counts them: letters and combining marks, joined by a hyphen or apostrophe between letters.</summary>
internal static class HeuristicWords
{
    internal const char SoftHyphen = '­';

    /// <summary>The hyphen-minus, the hyphen and the non-breaking hyphen.</summary>
    private const string Hyphens = "-‐‑";

    internal static bool IsHyphen( char character ) => Hyphens.Contains( character );

    internal static bool IsApostrophe( char character ) => character is '\'' or '’';

    internal static bool IsWordCharacter( char character ) => char.IsLetter( character ) ||
        char.GetUnicodeCategory( character ) is UnicodeCategory.NonSpacingMark or UnicodeCategory.SpacingCombiningMark or UnicodeCategory.EnclosingMark;

    /// <summary>
    /// The words of a block in reading order. A hyphen joins two words unless a break position follows it, so a split that a
    /// page marker interrupts never counts as a hyphenated form; a soft hyphen inside a word belongs to the word.
    /// </summary>
    internal static IEnumerable<string> Read( HeuristicTextBlock block )
    {
        var text = block.Text;
        var start = - 1;
        for ( var index = 0; index <= text.Length; index ++ )
        {
            var character = index < text.Length ? text[ index ] : ' ';
            if ( IsWordCharacter( character ) || character == SoftHyphen && start >= 0 )
            {
                start = start < 0 ? index : start;
                continue;
            }

            switch ( start )
            {
                case >= 0 when index < text.Length && JoinsWord( block, index ):
                    continue;

                case >= 0:
                    yield return text[ start .. index ];
                    break;
            }

            start = - 1;
        }
    }

    private static bool JoinsWord( HeuristicTextBlock block, int index ) => ( IsHyphen( block.Text[ index ] ) || IsApostrophe( block.Text[ index ] ) ) &&
        index + 1 < block.Text.Length && IsWordCharacter( block.Text[ index + 1 ] ) && !block.Breaks.Contains( index + 1 );
}
