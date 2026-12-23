using AngleSharp.Dom;

namespace Vipl.BookProof.Print;

/// <summary>The blocks of one content document in the order of their start tags, and how many start tags the document has (#427).</summary>
internal sealed record PrintContent( int StartTags, ImmutableArray<PrintContentBlock> Blocks )
{
    /// <summary>The elements that stand as blocks; every other element is markup inside one.</summary>
    private static readonly FrozenSet<string> BlockElements = HtmlGrammar.DesignSupportedElements.Except( HtmlGrammar.Phrasing ).ToFrozenSet( StringComparer.Ordinal );

    /// <summary>Reads the text of a document as the print does, well-formed or not.</summary>
    internal static PrintContent Read( string source, string path, CancellationToken ct )
    {
        using var document = PrintSourceElements.Parse( source );
        var anchors = PrintSourceElements.Anchors( document, path ).ToDictionary( stated => stated.Element, stated => stated.Anchor );
        int[] startTags = [ .. anchors.Keys.Select( DesignDocument.SourceStart ).OfType<int>().Distinct().Order() ];
        var blocks = new List<PrintContentBlock.Builder>();
        if ( document.Body is { } body )
        {
            // A document without a body tag has a body all the same; it stands where the document starts.
            ReadContent( body, BlockOf( body ) ?? Added( new( body.LocalName, - 1, new( path, null, "" ), 0 ) ) );
        }

        return new( startTags.Length, [ .. blocks.Select( block => block.Build() ) ] );

        void ReadContent( IElement parent, PrintContentBlock.Builder block )
        {
            ct.ThrowIfCancellationRequested();
            foreach ( var node in parent.ChildNodes )
            {
                switch ( node )
                {
                    case IText text:
                        block.Append( text.Data );
                        break;
                    case IElement element when HtmlGrammar.DesignExcludedContainers.Contains( element.LocalName ):
                        block.AppendHidden( element.TextContent );
                        break;
                    case IElement element when BlockOf( element ) is { } inner:
                        block.Interrupt();
                        ReadContent( element, inner );
                        break;
                    case IElement element when DesignDocument.SourceStart( element ) is null:
                        // The HTML parser implies this element, such as a table's tbody, so its content stands in the block itself.
                        ReadContent( element, block );
                        break;
                    case IElement element:
                        block.Open( element );
                        ReadContent( element, block );
                        block.Close( element );
                        break;
                }
            }
        }

        PrintContentBlock.Builder? BlockOf( IElement element )
        {
            if ( !BlockElements.Contains( element.LocalName ) || !anchors.TryGetValue( element, out var anchor ) || DesignDocument.SourceStart( element ) is not { } start )
                return null;
            var block = Added( new( element.LocalName, Array.BinarySearch( startTags, start ), anchor, start ) );
            block.Open( element );
            return block;
        }

        PrintContentBlock.Builder Added( PrintContentBlock.Builder block )
        {
            blocks.Add( block );
            return block;
        }
    }

    /// <summary>
    /// These blocks with the letters they have in a rewording of the document. A rewording changes words, element names and attributes
    /// but keeps every start tag in its place, so the same start tag is the same block; another number of start tags is no rewording.
    /// </summary>
    internal PrintContent WithLettersOf( PrintContent rewording )
    {
        if ( rewording.StartTags != StartTags )
            return this;
        var letters = rewording.Blocks.ToDictionary( block => block.StartTag, block => block.Letters );
        return this with
        {
            Blocks = [ .. Blocks.Select( block => letters.TryGetValue( block.StartTag, out var reworded ) ? block with
            {
                Letters = reworded
            } : block ) ]
        };
    }
}
