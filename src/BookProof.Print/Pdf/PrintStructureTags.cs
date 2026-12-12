using PeachBrackets.Tagging;
using PeachDrawing.Core;
using PeachDrawing.PDF;
using StructureNode = PeachBrackets.Tagging.StructureNode;

namespace Vipl.BookProof.Print.Pdf;

/// <summary>
/// Hands the logical structure the engine reports while it paints the book (#596) to the PDF writer's tag recorder, which
/// builds the structure tree of a tagged PDF: headings, paragraphs, lists, tables, links and figures with their
/// alternative text, language and table headers. It only translates; how the tree is stored is the recorder's. The
/// PeachPDF fork keeps its own translation internal to its HTML-to-PDF generator, which this print does not use, so the
/// print owns this one over the same public recorder.
/// </summary>
internal sealed class PrintStructureTags( PdfTagRecorder recorder ) : IStructureTagSink
{
    /// <summary>The structure owner whose attributes give a table cell its scope, spans and headers (ISO 32000-1 14.8.5.7).</summary>
    private const string TableOwner = "Table", ListOwner = "List";

    public bool IsInMarkedContent => recorder.IsInMarkedContent;

    public IDisposable OpenGroupingElement( StructureNode node, string structureType ) => recorder.OpenGroupingElement( node, structureType );

    public IDisposable OpenGroupingElement( StructureNode node, string structureType, StructureDetails? details ) => recorder.OpenGroupingElement( node, structureType, Pdf( details ) );

    public IDisposable OpenContentElement( Canvas g, StructureNode node, string structureType, string? altText = null ) => recorder.OpenContentElement( g, node, structureType, altText );

    public IDisposable OpenContentElement( Canvas g, StructureNode node, string structureType, string? altText, StructureDetails? details ) =>
        recorder.OpenContentElement( g, node, structureType, altText, Pdf( details ) );

    public IDisposable OpenPhantomAncestors( IReadOnlyList<PhantomAncestor> ancestors ) =>
        recorder.OpenPhantomAncestors( [ .. ancestors.Select( ancestor => ( ( object ) ancestor.Node, ancestor.StructureType ) ) ] );

    public IDisposable OpenListItemBodyElement( StructureNode node ) => recorder.OpenListItemBodyElement( node );

    public void AttachMathMlSource( StructureNode node, string mathMlSource ) => recorder.AttachMathMlSource( node, mathMlSource );

    public IDisposable OpenArtifact( Canvas g ) => recorder.OpenArtifact( g );

    public void LinkAdded( StructureNode node, object link )
    {
        if ( link is PdfLink added )
        {
            recorder.LinkAnnotation( node, added );
        }
    }

    public void LinkAdded( StructureNode node, object link, string? name, StructureNode? target )
    {
        if ( link is PdfLink added )
        {
            recorder.LinkAnnotation( node, added, name, target );
        }
    }

    /// <summary>The language an element sets, its alternative text and identity, and a list's numbering or a table cell's scope, spans and headers, as structure attributes.</summary>
    private static PdfStructureDetails? Pdf( StructureDetails? details )
    {
        if ( details is null )
            return null;

        if ( details.ListNumbering is { } numbering )
        {
            return new()
            {
                Language = details.Language,
                Alt = details.AlternativeText,
                Attributes = [ new( ListOwner, new Dictionary<string, PdfStructureAttributeValue>
                {
                    [ "ListNumbering" ] = PdfStructureAttributeValue.FromName( numbering )
                } ) ]
            };
        }

        Dictionary<string, PdfStructureAttributeValue> table = [];
        if ( details.TableScope is { } scope )
        {
            table[ "Scope" ] = PdfStructureAttributeValue.FromName( scope );
        }

        if ( details.ColumnSpan > 1 )
        {
            table[ "ColSpan" ] = PdfStructureAttributeValue.FromNumber( details.ColumnSpan );
        }

        if ( details.RowSpan > 1 )
        {
            table[ "RowSpan" ] = PdfStructureAttributeValue.FromNumber( details.RowSpan );
        }

        if ( details.HeaderIds.Count > 0 )
        {
            table[ "Headers" ] = PdfStructureAttributeValue.FromList( details.HeaderIds.Select( PdfStructureAttributeValue.FromText ) );
        }

        return new()
        {
            Language = details.Language,
            Alt = details.AlternativeText,
            Id = details.ElementId,
            Attributes = table.Count > 0 ? [ new( TableOwner, table ) ] : []
        };
    }
}
