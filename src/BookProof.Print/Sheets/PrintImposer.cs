using System.Numerics;
using PeachDrawing.Core;
using PeachDrawing.PDF;

namespace Vipl.BookProof.Print;

/// <summary>The sheets of a print: the plan that says which page stands where, and the PDF of the sheets, which is empty when the plan has a problem.</summary>
public sealed record ImposedPrint( PrintImpositionPlan Plan, ImmutableArray<byte> Pdf );

/// <summary>
/// Places the pages of a finished print on sheets (#462, #419). It reads the print's PDF and writes a second one, one
/// page for each side of each sheet, with every page of the book drawn at its own size where the plan puts it; the print
/// itself, its layout and the profile stay as they are. A plan with a problem gives no PDF: nothing is scaled, cut or
/// left out to make the pages fit.
/// </summary>
public static class PrintImposer
{
    private const string Creator = "BookProof";
    private const double MicrometersPerPoint = PaperUnits.MicrometersPerInch / 72.0;

    /// <summary>The length of a crop mark and its distance from the corner it marks, in points: 5 mm and 2 mm.</summary>
    private const double CropMarkLengthPoints = 5 * 72 / 25.4, CropMarkGapPoints = 2 * 72 / 25.4;

    /// <summary>The width of a crop mark line, in points.</summary>
    private const double CropMarkWidthPoints = 0.25;

    /// <exception cref="OperationCanceledException">The token was canceled.</exception>
    public static Task<ImposedPrint> ImposeAsync( PrintOutput output, PrintProfile profile, CancellationToken cancellationToken = default )
    {
        ArgumentNullException.ThrowIfNull( output );
        ArgumentNullException.ThrowIfNull( profile );
        return Task.Run( () => ImposeOnWorkerAsync( output, PrintImpositionSettings.Read( profile ), cancellationToken ), cancellationToken );
    }

    private static async Task<ImposedPrint> ImposeOnWorkerAsync( PrintOutput output, PrintImpositionSettings settings, CancellationToken cancellationToken )
    {
        var pages = output.Layout.Pages;
        var page = pages.IsEmpty ? ( Width: 0L, Height: 0L ) : ( Width: Micrometers( pages[ 0 ].WidthPoints ), Height: Micrometers( pages[ 0 ].HeightPoints ) );
        var plan = PrintImpositionPlan.Create( pages.Length, page.Width, page.Height, settings );
        if ( !plan.Problems.IsEmpty || pages.IsEmpty )
            return new( plan, [] );

        var source = PdfPageSource.Open( [ .. output.Pdf ] );
        var context = new PdfRenderContext();
        using var composer = new PdfComposer( context, new PdfComposerOptions
        {
            Creator = Creator,
            // The same print and profile give the same sheets: no random document ID, no clock time.
            Deterministic = true
        } );
        var ( sheetWidth, sheetHeight ) = ( Points( settings.SheetWidthMicrometers ), Points( settings.SheetHeightMicrometers ) );
        var ( pageWidth, pageHeight ) = ( Points( page.Width ), Points( page.Height ) );
        foreach ( var side in plan.Sides )
        {
            cancellationToken.ThrowIfCancellationRequested();
            var target = composer.AddPage( sheetWidth, sheetHeight );
            var canvas = target.Canvas;
            if ( side.Rotated )
            {
                canvas.PushTransform( Matrix3x2.CreateRotation( MathF.PI, new( ( float ) ( sheetWidth / 2 ), ( float ) ( sheetHeight / 2 ) ) ) );
            }

            for ( var position = 0; position < side.Pages.Length; position ++ )
            {
                if ( side.Pages[ position ] is not { } index )
                    continue;

                var place = plan.Place( side, position, page.Width, page.Height );
                canvas.PushTransform( Matrix3x2.CreateTranslation( ( float ) Points( place.LeftMicrometers ), ( float ) Points( place.TopMicrometers ) ) );
                canvas.PushClip( new Rect( 0, 0, pageWidth, pageHeight ) );
                source.Paint( index, canvas );
                canvas.PopClip();
                canvas.PopTransform();
            }

            if ( settings.CropMarks )
            {
                var left = ( sheetWidth - side.Pages.Length * pageWidth ) / 2;
                DrawCropMarks( canvas, context, new( left, ( sheetHeight - pageHeight ) / 2, side.Pages.Length * pageWidth, pageHeight ) );
            }

            if ( side.Rotated )
            {
                canvas.PopTransform();
            }

            target.Finish();
        }

        using var written = new MemoryStream();
        await composer.SaveAsync( written, cancellationToken ).ConfigureAwait( false );
        return new( plan, [ .. written.ToArray() ] );
    }

    /// <summary>Two short lines at each corner of the block of pages, clear of the corner, which show where the sheet is cut.</summary>
    private static void DrawCropMarks( Canvas canvas, PdfRenderContext context, Rect block )
    {
        var pen = context.GetPen( PaintColor.Black );
        pen.Width = CropMarkWidthPoints;
        // Each corner's marks point away from the block: left and top edges outward by -1, right and bottom by +1.
        foreach ( var ( x, outwardX ) in ( ReadOnlySpan<( double, int )> ) [ ( block.X, - 1 ), ( block.X + block.Width, 1 ) ] )
        {
            foreach ( var ( y, outwardY ) in ( ReadOnlySpan<( double, int )> ) [ ( block.Y, - 1 ), ( block.Y + block.Height, 1 ) ] )
            {
                canvas.DrawLine( pen, x + outwardX * CropMarkGapPoints, y, x + outwardX * ( CropMarkGapPoints + CropMarkLengthPoints ), y );
                canvas.DrawLine( pen, x, y + outwardY * CropMarkGapPoints, x, y + outwardY * ( CropMarkGapPoints + CropMarkLengthPoints ) );
            }
        }
    }

    private static long Micrometers( double points ) => ( long ) Math.Round( points * MicrometersPerPoint );

    private static double Points( long micrometers ) => micrometers / MicrometersPerPoint;
}
