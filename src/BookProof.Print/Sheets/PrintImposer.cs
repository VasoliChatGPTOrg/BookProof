using System.Numerics;
using PeachDrawing.Core;
using PeachDrawing.PDF;

namespace Vipl.BookProof.Print;

/// <summary>The sheets of a print: the plan that says which page stands where, and the PDF of the sheets, which is empty when the plan has a problem.</summary>
public sealed record ImposedPrint( PrintImpositionPlan Plan, ImmutableArray<byte> Pdf );

/// <summary>
/// Places the pages of a finished print on sheets (#462, #419). It reads the print's PDF and writes a second one, one
/// page for each side of each sheet, with every page of the book drawn where the plan puts it and at the plan's scale, its
/// own size unless the profile asks for pages that fit the sheet (#419); the print itself, its layout and the profile stay
/// as they are. A plan with a problem gives no PDF: nothing is cut, left out or scaled unasked to make the pages fit.
/// Issue #597: a page is drawn as far as its bleed reaches beyond its trim (only the fold of a folded sheet keeps its
/// trim), each side is moved by its printer offset as it is printed, and the crop marks include the cuts between the pages
/// of a grid and the fold of a folded sheet, whose marks are dashed.
/// </summary>
public static class PrintImposer
{
    private const string Creator = "BookProof";
    private const double MicrometersPerPoint = PaperUnits.MicrometersPerInch / 72.0;

    /// <summary>The width of a crop or fold mark line, in points.</summary>
    private const double MarkWidthPoints = 0.25;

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
        using var composer = new PdfComposer( context, SheetOptions( source, output.CreationDate ) );
        var ( sheetWidth, sheetHeight ) = ( Points( settings.SheetWidthMicrometers ), Points( settings.SheetHeightMicrometers ) );
        var marks = settings.CropMarks ? PrintSheetMarks.Of( plan, page.Width, page.Height ) : [];
        var pageScale = Matrix3x2.CreateScale( ( float ) plan.Scale.Factor );
        foreach ( var side in plan.Sides )
        {
            cancellationToken.ThrowIfCancellationRequested();
            var target = composer.AddPage( sheetWidth, sheetHeight );
            var canvas = target.Canvas;

            // The printer offset moves the side as it is printed, after it is turned.
            var ( offsetX, offsetY ) = settings.Offsets.Of( side.Back );
            canvas.PushTransform( Matrix3x2.CreateTranslation( ( float ) Points( offsetX ), ( float ) Points( offsetY ) ) );
            if ( side.Rotated )
            {
                canvas.PushTransform( Matrix3x2.CreateRotation( MathF.PI, new( ( float ) ( sheetWidth / 2 ), ( float ) ( sheetHeight / 2 ) ) ) );
            }

            for ( var position = 0; position < side.Pages.Length; position ++ )
            {
                if ( side.Pages[ position ] is not { } index )
                    continue;

                var trim = plan.Trim( side, position, page.Width, page.Height );
                var drawn = plan.Bleed( side, position, page.Width, page.Height );
                canvas.PushTransform( Matrix3x2.CreateTranslation( ( float ) Points( trim.Left ), ( float ) Points( trim.Top ) ) );
                canvas.PushClip( new Rect( Points( drawn.Left - trim.Left ), Points( drawn.Top - trim.Top ), Points( drawn.Width ), Points( drawn.Height ) ) );

                // The clip is a length of the sheet; only the page inside it is scaled.
                if ( !plan.Scale.IsActualSize )
                {
                    canvas.PushTransform( pageScale );
                }

                source.Paint( index, canvas );
                if ( !plan.Scale.IsActualSize )
                {
                    canvas.PopTransform();
                }

                canvas.PopClip();
                canvas.PopTransform();
            }

            DrawMarks( canvas, context, marks );
            if ( side.Rotated )
            {
                canvas.PopTransform();
            }

            canvas.PopTransform();
            target.Finish();
        }

        using var written = new MemoryStream();
        await composer.SaveAsync( written, cancellationToken );
        return new( plan, [ .. written.ToArray() ] );
    }

    /// <summary>
    /// Issue #688 (transferred #597/#596 acceptance "imposed sheet conformance where supported"): the sheets keep the document
    /// information and the PDF/A level the printed pages claim, so a PDF/A print stays PDF/A once imposed. They claim no
    /// PDF/UA: imposition orders the pages for the printer, not for reading, so the sheets have no reading order to tag.
    /// Issue #596 ("image DPI/quality"): the images of the pages already have the resolution and quality the profile states,
    /// so the sheets take them as they are; the engine would otherwise reduce them to the 96 pixels per inch of a screen.
    /// </summary>
    private static PdfComposerOptions SheetOptions( PdfPageSource source, DateTimeOffset? creationDate )
    {
        var metadata = source.GetMetadata();
        var conformance = source.GetConformance().PdfA;
        return new()
        {
            Title = metadata.Title,
            Author = metadata.Author,
            Subject = metadata.Subject,
            Keywords = metadata.Keywords,
            Language = metadata.Language,
            Creator = Creator,
            Conformance = conformance,
            CreationDate = creationDate ?? ( conformance == PdfAConformance.None ? null : PrintPdfMetadata.UndatedCreation ),
            DownscaleImages = false,
            // The same print and profile give the same sheets: no random document ID, no clock time.
            Deterministic = true
        };
    }

    /// <summary>The crop marks as solid lines and the fold marks as dashed ones.</summary>
    private static void DrawMarks( Canvas canvas, PdfRenderContext context, ImmutableArray<PrintSheetMark> marks )
    {
        var pen = context.GetPen( PaintColor.Black );
        pen.Width = MarkWidthPoints;
        foreach ( var mark in marks )
        {
            pen.DashStyle = mark.Fold ? DashStyle.Dash : DashStyle.Solid;
            canvas.DrawLine( pen, Points( mark.X1 ), Points( mark.Y1 ), Points( mark.X2 ), Points( mark.Y2 ) );
        }

        pen.DashStyle = DashStyle.Solid;
    }

    private static long Micrometers( double points ) => ( long ) Math.Round( points * MicrometersPerPoint );

    private static double Points( long micrometers ) => micrometers / MicrometersPerPoint;
}
