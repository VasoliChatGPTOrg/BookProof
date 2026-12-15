namespace Vipl.BookProof.Preparation;

/// <summary>
/// Removes empty running-text paragraphs, such as the blank lines OCR and word processors leave between paragraphs, and keeps
/// every meaningful empty marker: a paragraph or descendant with an ID, an <c>epub:type</c>, a role or another attribute that
/// carries meaning, a page marker, an anchor, an image, and any comment.
/// </summary>
/// <remarks>
/// A blank at the start or end of its container, next to another blank, or in a document where blanks separate most paragraphs
/// is removed with full confidence. A single blank between two text paragraphs in a document that rarely uses them may mark a
/// soft scene break, and a blank with its own class or style may be a deliberate spacer; each lowers the confidence.
/// </remarks>
internal static class BlankParagraphHeuristic
{
    /// <summary>Blanks between at least this share of neighbouring text paragraphs are separators, not meaningful breaks.</summary>
    private const double SeparatorShare = 0.5;

    internal static IEnumerable<HeuristicProposal> Propose( HeuristicDocumentModel document, CancellationToken ct )
    {
        var share = Separators( document );
        foreach ( var block in document.Blocks )
        {
            ct.ThrowIfCancellationRequested();
            if ( !IsRemovable( block ) )
                continue;

            var previous = document.PreviousSibling( block.Index );
            var next = document.NextSibling( block.Index );
            List<HeuristicEvidence> evidence = [ new( HeuristicEvidenceKind.EmptyParagraph, true ) ];
            if ( previous < 0 || next < 0 )
            {
                evidence.Add( new( HeuristicEvidenceKind.ContainerEdge, true ) );
            }

            if ( IsRemovable( document.BlockAt( previous ) ) || IsRemovable( document.BlockAt( next ) ) )
            {
                evidence.Add( new( HeuristicEvidenceKind.RepeatedBlank, true ) );
            }

            if ( share >= SeparatorShare )
            {
                evidence.Add( new( HeuristicEvidenceKind.BlankSeparators, true, "", share, SeparatorShare ) );
            }

            if ( evidence.Count == 1 )
            {
                evidence.Add( new( HeuristicEvidenceKind.SoftSceneBreak, false ) );
            }

            if ( Styling( block.Element ) is { } styling )
            {
                evidence.Add( new( HeuristicEvidenceKind.StyledSpacer, false, styling ) );
            }

            var start = HeuristicMarkup.SpaceBefore( document.Source, block.Element.Start );
            yield return new( HeuristicRule.BlankParagraphs,
                HeuristicAction.RemoveBlankParagraph,
                document.Path,
                start,
                block.Element.End - start,
                document.Source[ start .. block.Element.End ],
                "",
                HeuristicEvidence.Grade( evidence ),
                [ .. evidence ],
                "" );
        }
    }

    /// <summary>
    /// An empty running-text paragraph whose only content is white space, line breaks or empty inline formatting, and which
    /// carries nothing a link, a note, a page list or a reader could depend on.
    /// </summary>
    private static bool IsRemovable( HeuristicTextBlock? block ) =>
        block is { RunningText: true, IsParagraph: true, IsBlank: true, HasEmbeddedContent: false, HasMarkedDescendant: false, HasOpaqueMarkup: false } &&
        block.Element.Attributes.All( IsPresentational );

    private static bool IsPresentational( SourceAttribute attribute ) => attribute.Namespace.Length == 0 && attribute.Local is MarkupAttributes.Class or
        MarkupAttributes.Style or MarkupAttributes.Lang or MarkupAttributes.Direction || attribute is { Namespace: XmlNamespaces.Xml, Local: MarkupAttributes.Lang };

    private static string? Styling( SourceElement element ) => element.Attribute( MarkupAttributes.Class, "" ) ?? element.Attribute( MarkupAttributes.Style, "" );

    /// <summary>The share of neighbouring text paragraphs in the document that an empty paragraph separates.</summary>
    private static double Separators( HeuristicDocumentModel document )
    {
        var paragraphs = document.Blocks.Where( block => block is { RunningText: true, IsParagraph: true } ).ToArray();
        var text = paragraphs.Count( block => !block.IsBlank );
        if ( text < 2 )
            return 0;

        var separating = paragraphs.Count( block => block.IsBlank && IsText( document.BlockAt( document.PreviousSibling( block.Index ) ) ) &&
            IsText( document.BlockAt( document.NextSibling( block.Index ) ) ) );
        return ( double ) separating / ( text - 1 );

        static bool IsText( HeuristicTextBlock? block ) => block is { RunningText: true, IsParagraph: true, IsBlank: false };
    }
}
