using System.Collections.Immutable;
using System.Globalization;
using System.Text;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Vipl.BookProof.Core;
using Vipl.BookProof.Core.Localization;
using Vipl.BookProof.PrintModel;
using Vipl.BookProof.PrintModel.Localization;
using Vipl.BookProof.PrintSetup.Localization;
using Vipl.BookProof.UI.Localization;
using Xunit;

namespace Vipl.BookProof.PrintSetup.Tests;

/// <summary>
/// Issue #418 ("print ranges"; approved V17 Print › Output, "Output range": Pages and Custom page range): what the pages a profile
/// names mean in the preview, in the preflight, for an export and in the ribbon. What a range names is tested with the print model.
/// </summary>
public sealed class PrintOutputRangeTests
{
    private const int PageCount = 5;

    private const double PageWidth = 419.528, PageHeight = 595.276, SheetWidth = 841.89;

    private const string AllPages = "all-pages", CurrentPage = "current-page", Selection = "selection", File = "deo.pdf";

    private static readonly ImmutableArray<byte> PagesPdf = Pdf( PageCount, PageWidth ), SheetsPdf = Pdf( 4, SheetWidth ), PartPdf = Pdf( 1, PageWidth );

    // #418 ("print ranges", "shared layout artifact"): the range says what an output writes, so stating it lays nothing out again and
    // the shown print stays current. Pages that are not written say so where they are listed, to a screen reader too, and the status
    // line names the written ones. On sheets both sides of a sheet are written. A text that names no pages says what is wrong with
    // it and marks nothing, since it does not say which pages would be left out.
    [ AvaloniaFact( DisplayName = "A range of pages leaves the shown print as it is, names what is written and marks what is not" ) ]
    public async Task MarksWhatIsNotWritten()
    {
        using var opened = await Opened.CreateAsync();
        var ( panel, laidOut ) = ( opened.Workspace.PrintPreview, opened.LaidOut );
        var print = panel.Artifacts;
        await opened.StateAsync( ( PrintOutputRange.SelectionKey, "2-3, 5" ) );
        Assert.Equal( Pages( 1, 2, 3, 4, 5 ), opened.Listed );
        await opened.StateAsync( ( PrintOutputRange.PagesKey, Selection ) );
        Assert.Equal( Pages( - 1, 2, 3, - 4, 5 ), opened.Listed );
        Assert.Contains( ControlsText.Format( PrintSetupText.PrintPreviewWritesPages, "2\u20133, 5" ), panel.StatusText );

        opened.Workspace.RunPrintPreviewCommand( PrintPreviewCommand.Sheets );
        await opened.StateAsync( ( PrintOutputRange.SelectionKey, "5" ) );
        Assert.Equal( [ Side( 1, false, false ), Side( 1, true, false ), Side( 2, false, true ), Side( 2, true, true ) ],
            opened.Listed );
        Assert.Contains( ControlsText.Format( PrintSetupText.PrintPreviewWritesSheets, "2" ), panel.StatusText );
        opened.Workspace.RunPrintPreviewCommand( PrintPreviewCommand.Pages );

        await opened.StateAsync( ( PrintOutputRange.SelectionKey, "2, x" ) );
        Assert.Equal( Pages( 1, 2, 3, 4, 5 ), opened.Listed );
        Assert.Contains( ErrorText.Format( PrintModelText.PrintRangeNotReadable, "x" ), panel.ProblemText );
        await opened.StateAsync( ( PrintOutputRange.PagesKey, CurrentPage ) );
        Assert.Contains( PrintSetupText.PrintPreviewWritesShownPage, panel.StatusText );
        Assert.Empty( panel.ProblemText );

        Assert.Equal( ( laidOut, false ), ( opened.LaidOut, panel.Stale ) );
        Assert.Same( print, panel.Artifacts );
        return;

        // The pages from 1, the ones that are not written as negative numbers.
        static string[] Pages( params int[] pages ) =>
            [ .. pages.Select( page => Named( ControlsText.Format( PrintSetupText.PrintPreviewPageOf, Math.Abs( page ), PageCount ), page > 0 ) ) ];

        static string Side( int sheet, bool back, bool written ) =>
            Named( ControlsText.Format( PrintSetupText.PrintPreviewSideOf, sheet, 2, back ? PrintSetupText.PrintPreviewBack : PrintSetupText.PrintPreviewFront ), written );

        static string Named( string unit, bool written ) => written ? unit : ControlsText.Format( PrintSetupText.PrintPreviewUnitNotWritten, unit );
    }

    // #418 ("print ranges", "output same page count/positions as preview") and V17 "Export PDF": the export writes the whole print as
    // it is, or the part of it that the profile names, and the status line says which pages went where. A range that names nothing
    // refuses the export with its reason: before a file is chosen when it names no pages at all, and before anything is written
    // when the print has none of them.
    [ AvaloniaTheory( DisplayName = "Export PDF writes the pages or the sheets the profile names and says which" ) ]
    [ InlineData( PrintPreviewCommand.Pages, AllPages, "2-3", "", "5" ) ]
    [ InlineData( PrintPreviewCommand.Pages, Selection, "2-3, 5", "1 2 4", "2\u20133, 5" ) ]
    [ InlineData( PrintPreviewCommand.Pages, Selection, "1-5", "", "5" ) ]
    [ InlineData( PrintPreviewCommand.Pages, Selection, "4-9", "3 4", "4\u20135" ) ]
    [ InlineData( PrintPreviewCommand.Pages, Selection, "", null, null ) ]
    [ InlineData( PrintPreviewCommand.Pages, Selection, "9", null, null ) ]
    [ InlineData( PrintPreviewCommand.Sheets, AllPages, "", "", "4" ) ]
    [ InlineData( PrintPreviewCommand.Sheets, Selection, "5", "2 3", "2" ) ]
    public async Task ExportsPart( PrintPreviewCommand surface, string pages, string selection, string? units, string? written )
    {
        using var opened = await Opened.CreateAsync();
        opened.Workspace.RunPrintPreviewCommand( surface );
        await opened.StateAsync( ( PrintOutputRange.PagesKey, pages ), ( PrintOutputRange.SelectionKey, selection ) );
        await opened.ExportAsync();
        if ( units is null )
        {
            var problem = selection.Length == 0 ? PrintModelText.PrintRangeEmpty : ErrorText.Format( PrintModelText.PrintRangeOutsidePrint, selection, PageCount );
            Assert.StartsWith( ControlsText.Format( PrintSetupText.PrintPdfNotExported, problem ), opened.Host.Status );
            Assert.Equal( selection.Length > 0, opened.Asked );
            Assert.Empty( opened.Host.Written );
            Assert.Empty( opened.Taken );
            return;
        }

        var ( whole, sheets ) = ( units.Length == 0, surface == PrintPreviewCommand.Sheets );
        Assert.Equal( whole ? [] : [ units ], opened.Taken );
        Assert.Equal( whole ? sheets ? SheetsPdf : PagesPdf : PartPdf, Assert.Single( opened.Host.Written ) );
        var message = ( whole, sheets ) switch
        {
            ( true, true ) => PrintSetupText.PrintPdfExportedSheets,
            ( true, false ) => PrintSetupText.PrintPdfExportedPages,
            ( false, true ) => PrintSetupText.PrintPdfExportedSheetRange,
            _ => PrintSetupText.PrintPdfExportedPageRange
        };
        Assert.StartsWith( ControlsText.Format( message, written!, File ), opened.Host.Status );
    }

    // #418 and V17 "Current page": the page the preview shows, and in another workspace, where there is no preview, the page of the
    // print with the reader's place in the Revision. The print that is there is used; nothing is laid out for it.
    [ AvaloniaFact( DisplayName = "The current page is the one the preview shows, or in another workspace the one with the reader's place" ) ]
    public async Task WritesCurrentPage()
    {
        using var opened = await Opened.CreateAsync();
        await opened.StateAsync( ( PrintOutputRange.PagesKey, CurrentPage ) );
        opened.Workspace.PrintPreview.Change( ( view, plan ) => plan.Go( view, 3 ) );
        await opened.ExportAsync();
        Assert.StartsWith( ControlsText.Format( PrintSetupText.PrintPdfExportedPageRange, "4", File ), opened.Host.Status );

        var laidOut = opened.LaidOut;
        opened.Host.PreviewOffered = false;
        opened.Host.Session.Workspace.ActivePath = "b.xhtml";
        opened.Host.Session.Workspace.ViewFor( BookSide.Revision, "b.xhtml" ).Position = new( BookSide.Revision, "b.xhtml", "cilj" );
        await opened.ExportAsync();
        Assert.Equal( [ "3", "2" ], opened.Taken );
        Assert.Equal( laidOut, opened.LaidOut );
    }

    // #418 ("cancel/progress", "atomic safe save") with #446 (an output writes what was asked for): a range that changed while the
    // reader chose a file, or while the part was being taken out of the print, belongs to another output, so nothing is written.
    [ AvaloniaTheory( DisplayName = "An export whose range changed before it was written writes nothing" ) ]
    [ InlineData( true ) ]
    [ InlineData( false ) ]
    public async Task RefusesChangedRange( bool whileChoosing )
    {
        using var opened = await Opened.CreateAsync();
        await opened.StateAsync( ( PrintOutputRange.PagesKey, Selection ), ( PrintOutputRange.SelectionKey, "2" ) );
        opened.Interrupt = choosing => choosing == whileChoosing ? opened.StateAsync( ( PrintOutputRange.SelectionKey, "3" ) ) : Task.CompletedTask;
        await opened.ExportAsync();
        Assert.Empty( opened.Host.Written );
        Assert.Equal( PrintSetupText.PrintOutputSourceChanged, opened.Host.Status );
    }

    // #418 ("output preflight", "print ranges") with #461 (the preflight names what the output holds): the report describes the part.
    // It says that the range goes past the end, names the written pages, reads the PDF of the part, and leaves out what the layout
    // found on the other pages. A finding without a page concerns the book, so it stays.
    [ Fact( DisplayName = "The preflight of a part names its pages and leaves out what was found on the others" ) ]
    public void PreflightDescribesPart()
    {
        CultureInfo.CurrentCulture = CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo( "en" );
        const string early = "On the second page", late = "On the last page", everywhere = "In the book";
        var print = Print() with
        {
            Findings = [ early, late, everywhere ],
            FindingRecords = [ new( "Layout", early, null, 1 ), new( "Layout", late, null, 4 ), new( "Layout", everywhere, null, null ) ]
        };
        var profile = Stated( PrintProfiles.Create( "deo", "Deo" ), ( PrintOutputRange.PagesKey, Selection ), ( PrintOutputRange.SelectionKey, "4-7" ) );
        var report = PrintPreflightReport.Create( print, profile, PrintOutputRange.Read( profile ).Of( print, PrintPreviewView.Default ), PartPdf );
        Assert.Equal( ( true, 2, 1 ), ( report.CanWrite, report.OutputPages, report.Inspection!.Pages.Length ) );
        Assert.Equal( [ new( PrintPreflightSeverity.Warning, ErrorText.Format( PrintModelText.PrintRangePastEnd, "4-7", PageCount ) ),
            new( PrintPreflightSeverity.Note, ControlsText.Format( PrintSetupText.PrintPreflightPageRange, "4\u20135", 2, PageCount ) ),
            new( PrintPreflightSeverity.Warning, late ),
            new( PrintPreflightSeverity.Warning, everywhere ) ],
            report.Items.Take( 4 ) );
        Assert.Equal( print.Findings, PrintPreflightReport.Create( print, profile, PrintPreviewSurface.Pages ).Items.Select( item => item.Message ).Intersect( print.Findings ) );
    }

    // #418 with V17 "Output range", whose ribbon has the field Pages and not the numbers: choosing Selection leads to the field of
    // the inspector where they are stated, as long as none are. The other choices, and a selection whose pages are known, stay put.
    [ AvaloniaFact( DisplayName = "Choosing a selection in the ribbon leads to the field for its pages until they are stated" ) ]
    public void RibbonLeadsToPages()
    {
        RibbonMenu.LoadStyles();
        PrintSettingsPanel panel = new( new NameScope(), new Favorites() );
        PrintProfileEditor editor = new( panel, _ =>
        {
        }, Nothing, Nothing );
        List<( PrintSettingCategory Category, string? Key )> revealed = [];
        ComboBox? pages = null;
        PrintRibbonFields ribbon = new( () => editor, ( _, control ) => pages = Assert.IsType<ComboBox>( control ), ( category, key ) => revealed.Add( ( category, key ) ) );
        var command = PrintRibbonCommands.Create().Single( command => command.Binding.Setting?.Key == PrintOutputRange.PagesKey );
        ribbon.Create( command );

        Choose( CurrentPage );
        Assert.Empty( revealed );
        Choose( Selection );
        Assert.Equal( [ ( PrintSettingCategory.SheetAndBinding, PrintOutputRange.SelectionKey ) ], revealed );
        Choose( AllPages );
        panel.Change( Stated( panel.Profile, ( PrintOutputRange.SelectionKey, "2-3" ) ), "Pages" );
        Choose( Selection );
        Assert.Single( revealed );
        Assert.Equal( Selection, PrintProfiles.Value( panel.Profile, PrintOutputRange.PagesKey ).Text );
        return;

        void Choose( string value ) => pages!.SelectedIndex = command.Binding.Setting!.Choices.IndexOf( value );

        static void Nothing()
        {
        }
    }

    private static PrintProfile Stated( PrintProfile profile, params ( string Key, string Value )[] settings ) =>
        settings.Aggregate( profile, ( stated, setting ) => PrintProfiles.Edit( stated, setting.Key, PrintSettingValue.Of( setting.Value ) ) );

    /// <summary>A print of five A5 pages, the third with the reader's place, and of the two sheets that carry them two by two.</summary>
    private static PrintArtifacts Print()
    {
        PrintImpositionSettings settings = new( PrintImpositionKind.TwoUp, 0, PrintSheetDuplex.LongEdge, 297_000, 210_000, 0, 0, 0, false );
        return new( PagesPdf, SheetsPdf, PageCount, PageWidth, PageHeight, PrintImpositionPlan.Create( PageCount, 148_000, 210_000, settings ), [], [ .. Enumerable.Repeat( "", PageCount ) ] )
        {
            PageSources = [ [ new( "a.xhtml", null ) ],
                [ new( "b.xhtml", null ) ],
                [ new( "b.xhtml", "cilj" ) ],
                [ new( "b.xhtml", null ) ],
                [ new( "b.xhtml", null ) ] ]
        };
    }

    /// <summary>A PDF of empty pages of one size.</summary>
    private static ImmutableArray<byte> Pdf( int pages, double width )
    {
        var kids = string.Join( " ", Enumerable.Range( 3, pages ).Select( page => $"{page} 0 R" ) );
        string[] objects =
        [
            "<< /Type /Catalog /Pages 2 0 R >>",
            string.Create( CultureInfo.InvariantCulture, $"<< /Type /Pages /Kids [ {kids} ] /Count {pages} /MediaBox [ 0 0 {width} {PageHeight} ] >>" ),
            .. Enumerable.Repeat( "<< /Type /Page /Parent 2 0 R >>", pages )
        ];
        var body = string.Concat( objects.Select( ( item, index ) => $"{index + 1} 0 obj\n{item}\nendobj\n" ) );
        return [ .. Encoding.ASCII.GetBytes( $"%PDF-1.7\n{body}trailer\n<< /Root 1 0 R /Size {objects.Length + 1} >>\n%%EOF\n" ) ];
    }

    /// <summary>The print workspace of a revision with that print, its preview in a window, and what it asks its host for.</summary>
    internal sealed class Opened : IDisposable
    {
        private readonly Window _window;

        private Opened()
        {
            RibbonMenu.LoadStyles( true );
            Host = new( new( new NameScope(), new Favorites() ) )
            {
                Render = _ =>
                {
                    LaidOut ++;
                    return Print();
                },
                Take = async part =>
                {
                    Taken.Add( string.Join( " ", part.Units ) );
                    await Interrupt( false );
                    return PartPdf;
                },
                PickOutput = async () =>
                {
                    Asked = true;
                    await Interrupt( true );
                    return File;
                },
                Options =
                {
                    RefreshMilliseconds = 0
                }
            };
            Workspace = new( Host );
            _window = new()
            {
                Width = 900,
                Height = 1200
            };
        }

        public PreviewHost Host { get; }

        public PrintWorkspace Workspace { get; }

        /// <summary>How many prints were laid out.</summary>
        public int LaidOut { get; private set; }

        /// <summary>Whether the reader was asked where to write.</summary>
        public bool Asked { get; private set; }

        /// <summary>The units of each part that was taken out of the print.</summary>
        public List<string> Taken { get; } = [];

        /// <summary>What happens while the reader chooses a file, or while a part is taken out of the print.</summary>
        public Func<bool, Task> Interrupt { get; set; } = _ => Task.CompletedTask;

        /// <summary>What the thumbnails say.</summary>
        public string[] Listed
        {
            get
            {
                Dispatcher.UIThread.RunJobs();
                var thumbnails = Workspace.PrintPreview.GetVisualDescendants().OfType<ListBox>().First();
                return [ .. Enumerable.Range( 0, thumbnails.ItemCount ).Select( unit => AutomationProperties.GetName( thumbnails.ContainerFromIndex( unit )! )! ) ];
            }
        }

        public static async Task<Opened> CreateAsync()
        {
            Opened opened = new();
            opened.Host.Session.SetBook( BookSide.Revision, await PrintSetupTests.LongBookAsync() );
            opened._window.Content = opened.Workspace.PreparePreviewPane();
            opened._window.Show();
            await opened.Workspace.PrintPreviewTask;
            Dispatcher.UIThread.RunJobs();
            return opened;
        }

        /// <summary>States settings as the inspector does: in its profile and in the workspace, which then looks at the preview.</summary>
        public Task StateAsync( params ( string Key, string Value )[] settings )
        {
            Host.Settings.Change( Stated( Host.Settings.Profile, settings ), "Pages" );
            Host.Session.Workspace.PrintProfile = PrintProfileFile.Serialize( Host.Settings.Profile );
            Workspace.QueuePrintPreview();
            return Workspace.PrintPreviewTask;
        }

        public Task ExportAsync() => Workspace.RunPrintOutputCommandAsync( PrintOutputCommand.ExportPdf );

        public void Dispose()
        {
            _window.Close();
            Workspace.Dispose();
        }
    }
}
