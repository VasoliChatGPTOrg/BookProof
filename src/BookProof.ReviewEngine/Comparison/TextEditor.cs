using AngleSharp.Dom;
using Vipl.BookProof.ReviewEngine.Localization;

namespace Vipl.BookProof.ReviewEngine;

/// <summary>Writes the text of one difference into the revision.</summary>
public static class TextEditor
{
    /// <summary>
    /// Gives the difference the text <paramref name="replacement"/>. Text that the revision has lost returns to the paragraph and
    /// the spacing that it has in the original, a lost paragraph as a paragraph, and text that is taken out leaves no doubled
    /// space and no empty paragraph (#34).
    /// </summary>
    public static void Replace( Comparison comparison, TextChange change, string replacement )
    {
        var lost = string.IsNullOrWhiteSpace( change.AfterText );
        if ( lost == string.IsNullOrWhiteSpace( replacement ) )
        {
            // White space beside the end of a paragraph shows nowhere, and the end itself is no text that can be written.
            if ( lost && TextGap.At( comparison.After, change.AfterStart ).Break == GapBreak.Block )
            {
                throw new BookOperationRefusedException( ReviewEngineErrors.ThisChangeOnlyAffectsGeneratedBlockSeparatorsEditThe );
            }

            Rewrite( comparison, change, replacement );
        }
        else if ( lost )
        {
            LostText.Restore( comparison, change, replacement );
        }
        else
        {
            Remove( comparison, change );
        }
    }

    /// <summary>Replaces a range that has text, or white space at a position without text.</summary>
    public static void Replace( TextProjection projection, int start, int length, string replacement )
    {
        if ( start < 0 || length < 0 || start + length > projection.Text.Length )
        {
            throw new ArgumentOutOfRangeException( nameof( start ) );
        }

        if ( length == 0 )
        {
            var anchor = projection.Segments.FirstOrDefault( segment => segment.Start <= start && start <= segment.Start + segment.Length )
                ?? throw new BookOperationRefusedException( ReviewEngineErrors.ThisChangeOnlyAffectsGeneratedBlockSeparatorsEditThe );
            anchor.Document.Edit( _ => anchor.Node.Data = anchor.Node.Data.Insert( start - anchor.Start, replacement ) );
            return;
        }

        var affected = projection.PartsIn( start, start + length ).ToArray();
        if ( affected.Length == 0 )
        {
            throw new BookOperationRefusedException( ReviewEngineErrors.ThisChangeOnlyAffectsGeneratedBlockSeparatorsEditThe );
        }

        var document = affected[ 0 ].Segment.Document;
        if ( affected.Any( part => !ReferenceEquals( part.Segment.Document, document ) ) )
        {
            throw new BookOperationRefusedException( ReviewEngineErrors.ThisChangeCrossesXHTMLDocumentBoundariesEditTheAffected );
        }

        document.Edit( _ =>
        {
            foreach ( var part in affected )
            {
                Splice( part, replacement );
                replacement = "";
            }

            foreach ( var part in affected )
            {
                RemoveEmptied( part.Segment.Node );
            }
        } );
    }

    /// <summary>Takes the white space of the book in a gap, or any other range, out of the revision.</summary>
    internal static void Delete( TextProjection projection, int start, int end )
    {
        foreach ( var part in projection.PartsIn( start, end ) )
        {
            part.Segment.Document.Edit( _ => Splice( part, "" ) );
        }
    }

    private static void Splice( ( TextSegment Segment, int Start, int Length ) part, string replacement )
    {
        var from = part.Start - part.Segment.Start;
        part.Segment.Node.Data = part.Segment.Node.Data.Remove( from, part.Length ).Insert( from, replacement );
    }

    /// <summary>
    /// Writes text over text. The original text of a difference that begins, ends or divides paragraphs differently in the two books
    /// takes the paragraphs of the original with it.
    /// </summary>
    private static void Rewrite( Comparison comparison, TextChange change, string replacement )
    {
        var revised = TextLine.Of( comparison.After, change.AfterStart, change.AfterLength );
        var restored = TextLine.Of( comparison.Before, change.BeforeStart, change.BeforeLength );
        if ( replacement != change.BeforeText || revised.Length < 2 && restored.Length < 2 && SameEnds() )
        {
            Replace( comparison.After, change.AfterStart, change.AfterLength, replacement );
        }
        else if ( SameEnds() && revised.Select( line => line.Before ).SequenceEqual( restored.Select( line => line.Before ) ) )
        {
            foreach ( var ( line, text ) in revised.Zip( restored, ( line, source ) => ( line, source.Text ) ).Reverse() )
            {
                Replace( comparison.After, line.Start, line.Text.Length, text );
            }
        }
        else
        {
            var place = comparison.After.Tokens.Count( token => token.End <= change.AfterStart );
            Remove( comparison, change );
            LostText.Restore( comparison with
            {
                After = TextProjection.Build( comparison.After.Book, comparison.Options )
            }, change, place );
        }

        return;

        bool SameEnds() => EndsOf( comparison.Before, restored ) == EndsOf( comparison.After, revised );

        // Which ends are those of a paragraph, and the kind of a paragraph that differs as a whole.
        static ( bool Begins, bool Ends, string? Kind ) EndsOf( TextProjection text, ImmutableArray<TextLine> lines )
        {
            if ( lines is not [ var first, .. ] )
                return default;
            var last = lines[ ^ 1 ];
            var begins = TextGap.At( text, first.Start ).Break == GapBreak.Block;
            var ends = TextGap.At( text, last.Start + last.Text.Length ).Break == GapBreak.Block;
            return ( begins, ends, begins && ends ? text.BlockAt( first.Start )?.Kind : null );
        }
    }

    /// <summary>Takes out text that the original does not have, with the space that would be left twice.</summary>
    private static void Remove( Comparison comparison, TextChange change )
    {
        var revision = comparison.After;
        var ( start, end ) = TextLine.Trim( revision.Text, change.AfterStart, change.AfterLength );
        var before = TextGap.At( revision, start );
        var after = TextGap.At( revision, end );
        var separated = !string.IsNullOrWhiteSpace( change.BeforeText ) || TextGap.At( comparison.Before, change.BeforeStart ).Separates;
        var inside = before.Break == GapBreak.None && after.Break == GapBreak.None;
        var from = before.Break == GapBreak.None && ( after.Break != GapBreak.None || !separated ) ? before.Start : start;
        var to = after.Break == GapBreak.None && ( before.Separates || !separated ) ? after.End : end;
        var nodes = revision.PartsIn( start, end ).Select( part => part.Segment ).ToArray();
        Delete( revision, from, to );
        if ( !inside )
        {
            RemoveLineBreak( nodes, before.Break, after.Break );
        }

        foreach ( var segment in nodes )
        {
            segment.Document.Edit( _ => RemoveEmptied( segment.Node ) );
        }
    }

    /// <summary>A removed line takes one of its line breaks with it.</summary>
    private static void RemoveLineBreak( TextSegment[] line, GapBreak before, GapBreak after )
    {
        if ( before == GapBreak.None || after == GapBreak.None || before == GapBreak.Block && after == GapBreak.Block )
            return;
        var follows = after == GapBreak.Line;
        var segment = follows ? line[ ^ 1 ] : line[ 0 ];
        var wanted = follows ? DocumentPositions.Following : DocumentPositions.Preceding;
        var breaks = segment.Document.Dom.QuerySelectorAll( HtmlTags.LineBreak ).Where( element => segment.Node.CompareDocumentPosition( element ).HasFlag( wanted ) );
        var beside = follows ? breaks.FirstOrDefault() : breaks.LastOrDefault();
        segment.Document.Edit( _ => beside?.Remove() );
    }

    /// <summary>Removes the elements that lost their last text: the formatting around it and at most the paragraph that held it.</summary>
    internal static void RemoveEmptied( INode node )
    {
        var element = node.ParentElement;
        while ( element is { } emptied && IsEmptied( emptied ) )
        {
            var paragraph = HtmlGrammar.ProjectionBlocks.Contains( emptied.LocalName );
            element = paragraph ? null : emptied.ParentElement;
            if ( paragraph && emptied.PreviousSibling is IText { Data: var space } indentation && string.IsNullOrWhiteSpace( space ) )
            {
                indentation.Remove();
            }

            emptied.Remove();
        }
    }

    private static bool IsEmptied( IElement element ) => string.IsNullOrWhiteSpace( element.TextContent ) && element.ParentElement is { } parent &&
        ( !HtmlGrammar.ProjectionBlocks.Contains( element.LocalName ) || parent.ChildElementCount > 1 ) &&
        element.QuerySelectorAll( "*" ).Prepend( element ).All( IsPlain );

    /// <summary>Whether an element without text says nothing: it is no target, no picture, no mark and no cell of a table.</summary>
    private static bool IsPlain( IElement element ) =>
        ( HtmlGrammar.EditableInline.Contains( element.LocalName ) || HtmlGrammar.Paragraphs.Contains( element.LocalName ) ||
            element.LocalName is HtmlTags.LineBreak or HtmlTags.ListItem or HtmlTags.Blockquote or HtmlTags.Div ) &&
        element.Attributes.All( attribute => attribute.Name is MarkupAttributes.Class or MarkupAttributes.Style or MarkupAttributes.Lang or MarkupAttributes.XmlLang or MarkupAttributes.Direction );
}
