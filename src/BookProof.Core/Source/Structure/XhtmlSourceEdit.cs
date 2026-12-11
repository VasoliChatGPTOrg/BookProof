using System.Xml.Linq;
using AngleSharp.Dom;

namespace Vipl.BookProof.Core;

/// <summary>Edits a private XML tree, replaces only the affected source fragment and follows the selected text.</summary>
internal sealed class XhtmlSourceEdit : IDisposable
{
    internal sealed record Fragment( XElement Element, int Start, int End );

    internal sealed record Pointer( XElement Owner, int TextOffset );

    internal sealed record Selection( Pointer Anchor, Pointer Active, bool Backward );

    private readonly string _source;
    private readonly DesignDocument _model;

    internal XDocument Document { get; }

    internal XhtmlSourceEdit( string source, CancellationToken ct )
    {
        SourceBuffer.ValidateXhtml( source );
        _source = source;
        using var reader = SourceText.ReadXml( source );
        Document = XDocument.Load( reader, LoadOptions.PreserveWhitespace );
        foreach ( var ( element, span ) in Bind( source, ct ) )
        {
            element.AddAnnotation( span );
        }
        _model = new( source );
    }

    internal int TextOffset( XElement element, int sourceOffset ) => _model.TextOffsetInElement( Span( element ).Start, sourceOffset );

    internal void ReplaceText( XElement element, string value, CancellationToken ct ) => ReplaceText( element, value, null, ct );

    internal void ReplaceText( XElement element, string value, Func<IText, bool>? include, CancellationToken ct )
    {
        var opening = Span( element ).Start;
        var target = _model.Document.All.SingleOrDefault( node => node.SourceReference?.Position.Index == opening )
            ?? throw new InvalidDataException( ErrorText.DesignMarkupRequiresCodeEditing );
        _model.ReplaceBlockText( target, value, include );
        var currentOpening = _model.CurrentSourceOffset( target ) ?? opening;
        var source = _model.Source;
        using var reader = SourceText.ReadXml( source );
        var document = XDocument.Load( reader, LoadOptions.PreserveWhitespace );
        var spans = SourceXml.Read( source, ct ).OrderBy( span => span.Start );
        var updated = document.Descendants().Zip( spans ).Single( pair => pair.Second.Start == currentOpening ).First;
        XmlTextSync.Apply( element, updated, ct );
    }

    public void Dispose() => _model.Dispose();

    internal static SourceElement Span( XElement element ) => element.Annotation<SourceElement>()
        ?? throw new InvalidDataException( ErrorText.TheSourceSelectionIsOutOfDate );

    private Dictionary<XElement, SourceElement> Bind( string source, CancellationToken ct )
    {
        var elements = Document.Descendants().ToArray();
        var spans = SourceXml.Read( source, ct ).OrderBy( element => element.Start ).ToArray();
        if ( elements.Length != spans.Length || elements.Where( ( element, index ) =>
            element.Name.LocalName != spans[ index ].Local || element.Name.NamespaceName != spans[ index ].Namespace ).Any() )
        {
            throw new InvalidDataException( ErrorText.TheSourceSelectionIsOutOfDate );
        }
        return elements.Zip( spans ).ToDictionary( pair => pair.First, pair => pair.Second );
    }

    internal Selection Capture( IReadOnlyList<XElement> selected, int anchor, int active )
    {
        return new( CapturePointer( anchor ), CapturePointer( active ), anchor > active );

        Pointer CapturePointer( int offset )
        {
            var target = selected.FirstOrDefault( element => Span( element ).Start <= offset && Span( element ).End >= offset )
                ?? ( offset <= Span( selected[ 0 ] ).Start ? selected[ 0 ] : selected[ ^ 1 ] );
            var owner = target.DescendantsAndSelf()
                .Where( element => Span( element ).Start <= offset && Span( element ).End >= offset )
                .MinBy( element => Span( element ).End - Span( element ).Start ) ?? target;
            var span = Span( owner );
            var textOffset = _model.TextOffsetInElement( span.Start, offset );
            if ( offset <= span.OpenEnd )
            {
                textOffset = 0;
            }
            else if ( offset >= span.CloseStart )
            {
                textOffset = owner.Value.Length;
            }
            return new( owner, textOffset );
        }
    }

    internal SourceStructureResult Complete( XElement replacement, int start, int end, Selection selection, CancellationToken ct )
        => Complete( [ new( replacement, start, end ) ], selection, ct );

    internal SourceStructureResult Complete( IEnumerable<Fragment> fragments, Selection selection, CancellationToken ct )
    {
        var edits = fragments.OrderBy( fragment => fragment.Start ).Select( fragment =>
            ( fragment.Start, fragment.End - fragment.Start, fragment.Element.ToString( SaveOptions.DisableFormatting ) ) );
        var source = SourceText.ApplyEdits( _source, edits, ct );
        var positions = Bind( source, ct );
        using var model = new DesignDocument( source );
        return new( source, Locate( selection.Anchor, selection.Backward ), Locate( selection.Active, !selection.Backward ) );

        int Locate( Pointer pointer, bool preferPrevious )
        {
            if ( !positions.TryGetValue( pointer.Owner, out var span ) )
            {
                throw new InvalidDataException( ErrorText.TheSourceSelectionIsOutOfDate );
            }
            if ( pointer.Owner.Value.Length == 0 )
                return span.Empty ? span.Start : span.OpenEnd;
            return model.SourceOffsetInElement( span.Start, pointer.TextOffset, preferPrevious );
        }
    }
}
