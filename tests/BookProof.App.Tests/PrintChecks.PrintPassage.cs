using System.Text.RegularExpressions;

namespace Vipl.BookProof.App.Tests;

public sealed partial class PrintChecks
{
    // Issue #757 ("Switch between Print and Publishing. Change margins, font, ruler units and page spread. Preserve the current passage,
    // show updated pagination and verify the source EPUB remains unchanged"): the paragraph at the top of the shown page is on the shown
    // page after every step, although it stands on another page then, and returning to Print does not lead back to the editor's place.
    // Issue #418 ("Print workspace page canvas, [...] rulers"): the rulers beside the page measure it in the unit of the profile.
    [ AvaloniaFact( DisplayName = "The print preview stays on its passage through margins, font, spreads, sheets and the Publishing workspace" ) ]
    [ Trait( "Category", "WindowsAcceptance" ) ]
    public void PreviewKeepsThePassage()
    {
        var studio = OpenPrintBook( 60 );
        var revision = Snapshot( studio.Session.Project.After! );
        Execute( studio, "workspace-print" );
        Pump( studio.WhenIdleAsync() );
        var preview = studio.PrintPreview;
        var pages = preview.Artifacts!.PageCount;
        Execute( studio, "print-view-facing" );
        preview.Change( ( view, plan ) => plan.Go( view, pages * 2 / 3 ) );
        var page = preview.View.Page;
        var passage = Passage();

        Relaid( ( "size", PrintSettingValue.Of( 15m ) ) );
        Assert.True( preview.Artifacts!.PageCount > pages && preview.View.Page > page, $"A larger font did not take more pages: {pages} and {preview.Artifacts.PageCount}, page {preview.View.Page}" );
        studio.UpdateLayout();
        Pump( preview.ImagesTask );
        SaveCapture( studio, "win19-757-preview-passage.png" );

        // The units are those the measures are shown in. They print nothing, so the laid out pages stay as they are.
        var laidOut = preview.Artifacts;
        Assert.Null( preview.Rulers.Across.Span );
        Execute( studio, "ruler" );
        Pump( studio.WhenIdleAsync() );
        Holds( "the ruler" );
        Measures( PaperUnit.Millimeter );
        Relaid( ( "unit", PrintSettingValue.Of( "in" ) ) );
        Assert.Same( laidOut, preview.Artifacts );
        Measures( PaperUnit.Inch );
        SaveCapture( studio, "win19-757-print-rulers.png" );

        // The ruler follows the page through the scale and the scrolling, and the command is there in the code view too.
        Execute( studio, "view-code" );
        Pump( studio.WhenIdleAsync() );
        Assert.True( CommandControlsEnabled( studio, "ruler" ) );
        Execute( studio, "print-actual-size" );
        Measures( PaperUnit.Inch );
        var viewport = preview.GetVisualDescendants().OfType<ScrollViewer>().Single( scroll => scroll.Classes.Contains( StudioClasses.PrintPreviewViewport ) );
        viewport.Offset = new( 0, viewport.Extent.Height - viewport.Viewport.Height );
        Measures( PaperUnit.Inch );
        Assert.True( viewport.Offset.Y > 0 && preview.Rulers.Down.Span!.Value.Start < 0, $"The pages did not scroll: {viewport.Extent} in {viewport.Viewport}" );
        Execute( studio, "ruler" );
        Pump( studio.WhenIdleAsync() );
        Assert.False( preview.Rulers.Across.IsVisible || preview.Rulers.Down.IsVisible );

        // Another workspace, and a change of the margins that is laid out only after the return.
        Execute( studio, "workspace-publishing" );
        Pump( studio.WhenIdleAsync() );
        StatePrint( studio, ( "margin", PrintSettingValue.Of( "wide" ) ) );
        Execute( studio, "workspace-print" );
        Pump( studio.WhenIdleAsync() );
        Holds( "the Publishing workspace" );

        // The same passage after a visit to a workspace that arranges the editor views anew.
        Execute( studio, "workspace-compare" );
        Pump( studio.WhenIdleAsync() );
        Execute( studio, "workspace-print" );
        Pump( studio.WhenIdleAsync() );
        Holds( "the Compare workspace" );

        Execute( studio, "print-view-sheet" );
        Relaid( ( "size", PrintSettingValue.Of( 9m ) ) );
        Execute( studio, "print-view-logical" );
        Execute( studio, "print-view-single" );
        Holds( "the sheets" );

        ClosePreviewed( studio, revision );
        return;

        // The name and number of the first paragraph that begins on the shown page.
        string Passage() => Regex.Match( preview.Artifacts!.PageTexts[ preview.View.Page ], @"(First|Second) \d+:" ).Value;

        void Relaid( params ( string Key, PrintSettingValue Value )[] settings )
        {
            StatePrint( studio, settings );
            Pump( studio.WhenIdleAsync() );
            Holds( settings[ 0 ].Key );
        }

        // Both rulers begin at the corner of the page the view stands on and are as long as the page is on paper.
        void Measures( PaperUnit unit )
        {
            studio.UpdateLayout();
            var shown = preview.ShownUnits.Single( candidate => candidate.Unit == preview.View.Page );
            var print = preview.Artifacts!;
            foreach ( var ( ruler, start, pixels, micrometers ) in new[]
            {
                ( preview.Rulers.Across, shown.TranslatePoint( default, preview.Rulers.Across )!.Value.X, shown.Bounds.Width, print.PageWidthMicrometers ),
                ( preview.Rulers.Down, shown.TranslatePoint( default, preview.Rulers.Down )!.Value.Y, shown.Bounds.Height, print.PageHeightMicrometers )
            } )
            {
                var span = ruler.Span!.Value;
                Assert.True( ruler.IsVisible && span.Unit == unit && Math.Abs( span.Start - start ) < 1 && Math.Abs( span.Micrometers - micrometers ) < 100
                    && Math.Abs( span.Micrometers * span.PixelsPerMicrometer - pixels ) < 1,
                    $"{span} for a page at {start}, {pixels} pixels and {micrometers} micrometres long" );
                Assert.True( ruler.ShownMarks.Count( mark => mark.Mark.Kind == PrintRulerMarkKind.Numbered ) > 2 );
            }
        }

        void Holds( string step ) =>
            Assert.True( passage.Length > 0 && !preview.Stale && preview.Artifacts!.PageTexts[ preview.View.Page ].Contains( passage, StringComparison.Ordinal ),
                $"The passage \"{passage}\" is not on page {preview.View.Page} after {step}: {preview.Artifacts!.PageTexts[ preview.View.Page ]}" );
    }
}
