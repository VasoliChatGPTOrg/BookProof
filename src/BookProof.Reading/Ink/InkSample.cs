using Avalonia;
using Vipl.BookProof.DocumentSurfaces;

namespace Vipl.BookProof.Reading;

/// <summary>A wave drawn with a brush. The pressure grows along it, so the sample also shows how a pencil follows the hand.</summary>
internal sealed class InkSample : Control
{
    private const int Samples = 32;
    private const double Inset = .08;
    private const double Swing = .3;

    private static readonly ImmutableArray<InkPoint> Wave = [ .. Enumerable.Range( 0, Samples ).Select( index => index / ( Samples - 1d ) )
        .Select( share => new InkPoint( Inset + share * ( 1 - 2 * Inset ), .5 - Swing * Math.Sin( share * Math.Tau ), share ) ) ];

    private InkMark? _mark;

    public void Show( InkTool tool, InkBrush brush )
    {
        _mark = InkMark.Of( tool, brush, Wave, 1 );
        InvalidateVisual();
    }

    public override void Render( DrawingContext context ) => _mark?.Draw( context, new( Bounds.Size ) );
}
