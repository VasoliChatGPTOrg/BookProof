using Vipl.BookProof.ReviewEngine.Localization;

namespace Vipl.BookProof.ReviewEngine;

public static class TextEditor
{
    public static void Replace( TextProjection projection, int start, int length, string replacement, DiffGranularity granularity = DiffGranularity.Word )
    {
        if ( start < 0 || length < 0 || start + length > projection.Text.Length )
        {
            throw new ArgumentOutOfRangeException( nameof( start ) );
        }

        var affected = projection.Segments.Where( x => x.Start < start + length && x.Start + x.Length > start ).ToList();
        if ( length == 0 )
        {
            var anchor = projection.Segments.FirstOrDefault( x => x.Start <= start && x.Start + x.Length >= start )
                         ?? projection.Segments.FirstOrDefault( x => x.Start >= start ) ?? ( projection.Segments is [ .., var last ] ? last : null );
            if ( anchor is null )
            {
                var doc = projection.Book.Documents[ 0 ];
                doc.Edit( dom =>
                {
                    var paragraph = dom.CreateElement( HtmlTags.Paragraph );
                    paragraph.TextContent = replacement;
                    dom.Body!.AppendChild( paragraph );
                } );
                return;
            }
            var offset = Math.Clamp( start - anchor.Start, 0, anchor.Node.Data.Length );
            // Word-level insertions must retain a word boundary at the insertion point; character-level ones edit inside a word.
            var padWords = granularity == DiffGranularity.Word && replacement.Length > 0;
            if ( padWords && offset < anchor.Node.Data.Length && char.IsLetterOrDigit( replacement[ ^ 1 ] ) && char.IsLetterOrDigit( anchor.Node.Data[ offset ] ) )
            {
                replacement += " ";
            }

            if ( padWords && offset > 0 && char.IsLetterOrDigit( replacement[ 0 ] ) && char.IsLetterOrDigit( anchor.Node.Data[ offset - 1 ] ) )
            {
                replacement = " " + replacement;
            }

            anchor.Document.Edit( _ => anchor.Node.Data = anchor.Node.Data.Insert( offset, replacement ) );
            return;
        }
        if ( affected.Count == 0 )
        {
            throw new BookOperationRefusedException( ReviewEngineErrors.ThisChangeOnlyAffectsGeneratedBlockSeparatorsEditThe );
        }

        var document = affected[ 0 ].Document;
        if ( affected.Any( segment => !ReferenceEquals( segment.Document, document ) ) )
        {
            throw new BookOperationRefusedException( ReviewEngineErrors.ThisChangeCrossesXHTMLDocumentBoundariesEditTheAffected );
        }

        document.Edit( _ =>
        {
            foreach ( var segment in affected )
            {
                var from = Math.Max( 0, start - segment.Start );
                var to = Math.Min( segment.Length, start + length - segment.Start );
                segment.Node.Data = segment.Node.Data[ .. from ] + replacement + segment.Node.Data[ to .. ];
                replacement = "";
            }
        } );
    }
}
