using System.Globalization;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using Avalonia.Threading;
using Vipl.BookProof.PrintModel;
using Vipl.BookProof.PrintSetup.Localization;
using Xunit;

namespace Vipl.BookProof.PrintSetup.Tests;

/// <summary>Issue #415 (complete paper catalog with a compact size menu and custom formats): the size menus of the ribbon, the full catalog and the paper it states.</summary>
public sealed class PaperCatalogTests
{
    private const string OwnSize = "custom:170000x240000";

    // #415: "Distinguish standard, withdrawn/historical, trade convention and custom"; "localization". Every family has a
    // heading of its own in each interface language, and what is said about a size names what defines it and what it is for.
    [ Theory( DisplayName = "Every paper family has a heading of its own in each language, and a size says whether a current standard, a withdrawn one, a trade convention or the person defines it" ) ]
    [ InlineData( "en" ) ]
    [ InlineData( "sr-Latn" ) ]
    [ InlineData( "sr-Cyrl" ) ]
    public void DescribesOrigin( string language )
    {
        CultureInfo.CurrentCulture = CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo( language );
        string[] headings = [ .. PaperCatalog.Groups.Select( group => PaperText.Family( group.Family ) ), PaperText.Family( PaperFamily.Custom ) ];
        Assert.Equal( headings.Length, headings.Distinct( StringComparer.CurrentCulture ).Count() );
        if ( language != "en" )
            return;

        Assert.Equal( ( "A5 · 148 × 210 mm · ISO 216", "ISO 216, a current standard. Also called DIN A5, JIS A5." ), Told( "A5" ) );
        Assert.Equal( ( "C5 · 162 × 229 mm · ISO 269, historical", "ISO 269, a withdrawn standard. DIN 678 still specifies the size. An envelope, not a page of a book." ), Told( "C5" ) );
        Assert.Equal( ( "SRA3 · 320 × 450 mm · ISO 217, untrimmed", "ISO 217, a current standard. Untrimmed stock, cut to a smaller size after printing." ), Told( "SRA3" ) );
        Assert.Equal( ( "Legal · 215.9 × 355.6 mm · trade convention",
            "A trade convention, not a standard: printers can cut it to slightly different dimensions. Also called US Legal." ), Told( "Legal" ) );
        Assert.Equal( ( "Custom 170 × 240 mm", "Your own dimensions." ), Told( OwnSize ) );
        return;

        static ( string Listed, string About ) Told( string id )
        {
            var format = PaperCatalog.Resolve( id )!;
            return ( PaperText.Listed( format, PaperUnit.Millimeter, false ), string.Join( ' ', PaperText.About( format ) ) );
        }
    }

    // #415: "compact Page Layout Size dropdown with only favorites/recent/common (A4/A5/A3/B5/Letter etc), More paper sizes
    // opens searchable categorized picker". The trim and the sheet each have such a menu. It marks the current size, states a
    // picked one in one undoable step that leaves the orientation alone, and counts it among the sizes used last.
    [ AvaloniaTheory( DisplayName = "The ribbon's size menus list the favorites, the sizes used last and the common formats, state a picked one in one undoable step and lead to the catalog" ) ]
    [ InlineData( "print-paper", "paper", "orientation" ) ]
    [ InlineData( "print-sheet-size", "sheetPaper", "sheetOrientation" ) ]
    public void MenuOffersSizes( string command, string setting, string orientation )
    {
        Recents recents = new( OwnSize, "JIS-B5" );
        PrintSettingsPanel panel = new( new NameScope(), new Favorites( "DL" ), paperRecents: recents );
        panel.Show( PrintProfiles.Set( panel.Profile, orientation, PrintSettingValue.Of( "landscape" ) ) );
        List<( string Setting, PaperCatalogStart Start )> opened = [];
        using RibbonMenu menu = new( panel, command, ( key, start ) => opened.Add( ( key, start ) ) );
        Assert.Equal( menu.Ribbon.Commands[ command ].Title, AutomationProperties.GetName( menu.Opener ) );

        menu.Open();
        Assert.Equal( [ "DL", OwnSize, "JIS-B5", .. PaperCatalog.Common.Select( format => format.Id ) ], menu.Choices.Select( size => size.Tag ) );
        Assert.Equal( [ Stated( panel, setting ) ], menu.Marked );
        Assert.Equal( [ "★ DL · 110 × 220 mm · ISO 269, historical", "Custom 170 × 240 mm" ], menu.Choices.Take( 2 ).Select( AutomationProperties.GetName ) );

        var initial = panel.Profile;
        menu.Choose( "JIS-B5" );
        Assert.Equal( ( "JIS-B5", "landscape" ), ( Stated( panel, setting ), Stated( panel, orientation ) ) );
        Assert.Equal( "JIS-B5", recents.Ids[ 0 ] );
        Assert.True( panel.UndoChange() );
        Assert.Equal( initial, panel.Profile );
        Assert.False( panel.UndoChange() );

        menu.Open();
        menu.Follow( PrintSetupText.PaperMenuMore );
        menu.Open();
        menu.Follow( PrintSetupText.PaperMenuCustom );
        Assert.Equal( [ ( setting, PaperCatalogStart.Search ), ( setting, PaperCatalogStart.CustomSize ) ], opened );
    }

    // #415: "searchable categorized picker with exact dimensions, standard/region"; "All catalog entries reachable without
    // permanent ribbon clutter"; "alias behavior"; "localization"; "independent of installed printer". A search keeps the
    // shown size while it still finds it, prefers a size that has exactly the typed name, and otherwise shows the first one.
    [ AvaloniaFact( DisplayName = "The catalog lists every size under the heading of its family and finds one by its name, alias, standard, dimensions and the words of the interface language" ) ]
    public void FindsSizes()
    {
        using Catalog catalog = new( "A5" );
        Assert.Equal( "Paper size · catalog", catalog.Dialog.Title );
        Assert.Equal( PaperCatalog.All.Select( format => format.Id ), catalog.Dialog.Listed );
        Assert.Equal( PaperCatalog.Groups.Select( group => PaperText.Family( group.Family ) ), catalog.Dialog.Headings );
        Assert.Equal( ( "A5", "148 × 210 mm · 5.827 × 8.268 in", "ISO 216, a current standard. Also called DIN A5, JIS A5." ), catalog.Dialog.Shown );

        Assert.Equal( ( "A5", "A5" ), Find( "148×210" ) );
        Assert.Equal( ( "Tabloid", "Tabloid" ), Find( "ledger" ) );
        Assert.Equal( ( "B5 (JIS)", "JIS-B5" ), Find( "jis b5" ) );
        Assert.Equal( ( "A0", "4A0 2A0 A0 RA0 SRA0" ), Find( "a0" ) );
        Assert.Equal( ( "RA0", "RA0 RA1 RA2 RA3 RA4 SRA0 SRA1 SRA2 SRA3 SRA4" ), Find( "untrimmed" ) );
        Assert.Equal( [ "ISO untrimmed stock (RA, SRA)" ], catalog.Dialog.Headings );

        Assert.Equal( ( "RA0", "" ), Find( "foolscap" ) );
        Assert.False( catalog.Dialog.Use.IsEnabled );
        Assert.Equal( "No paper size matches “foolscap”. Its dimensions can be typed below.", catalog.Dialog.Refusal );
        Assert.Equal( ( "RA0", string.Join( ' ', PaperCatalog.All.Select( format => format.Id ) ) ), Find( "" ) );
        Assert.Null( catalog.Dialog.Refusal );
        catalog.Use();
        Assert.Equal( new( PaperCatalog.Find( "RA0" )!, false ), catalog.Chosen );
        return;

        ( string? Shown, string Listed ) Find( string query )
        {
            catalog.Dialog.Search.Text = query;
            Dispatcher.UIThread.RunJobs();
            return ( catalog.Dialog.Shown.Name, string.Join( ' ', catalog.Dialog.Listed ) );
        }
    }

    // #415: "accessible keyboard/touch". Down leaves the search for the shown size, the arrow keys pass over the headings,
    // Enter uses the size, Escape changes nothing and a double tap on a size uses it.
    [ AvaloniaFact( DisplayName = "The catalog is used from the keyboard and by touch, and its headings take neither the focus nor the selection" ) ]
    public void WorksWithoutPointer()
    {
        using ( Catalog catalog = new( "A10" ) )
        {
            Assert.True( catalog.Dialog.Search.IsFocused );
            catalog.Press( Key.Down, PhysicalKey.ArrowDown );
            Assert.Equal( "A10", catalog.Dialog.Shown.Name );
            Assert.True( catalog.Dialog.Formats.IsKeyboardFocusWithin );
            catalog.Press( Key.Down, PhysicalKey.ArrowDown );
            Assert.Equal( "B0 (ISO)", catalog.Dialog.Shown.Name );
            catalog.Press( Key.Up, PhysicalKey.ArrowUp );
            Assert.Equal( "A10", catalog.Dialog.Shown.Name );
            Assert.Null( catalog.Chosen );
            catalog.Press( Key.Enter, PhysicalKey.Enter );
            Assert.Equal( new( PaperCatalog.Find( "A10" )!, false ), catalog.Chosen );
        }

        using ( Catalog catalog = new( "A5" ) )
        {
            catalog.Press( Key.Escape, PhysicalKey.Escape );
            Assert.True( catalog.Closed );
            Assert.Null( catalog.Chosen );
        }

        using ( Catalog catalog = new( "4A0" ) )
        {
            var heading = catalog.Dialog.Formats.ContainerFromIndex( 0 )!;
            Assert.False( heading.IsEnabled );
            Assert.Equal( "ISO A series", AutomationProperties.GetName( heading ) );
            catalog.DoubleTap( heading );
            Assert.False( catalog.Closed );
            catalog.DoubleTap( catalog.Dialog.Formats.ContainerFromIndex( 2 )! );
            Assert.Equal( new( PaperCatalog.Find( "2A0" )!, false ), catalog.Chosen );
        }
    }

    // #415: "Support custom width/height, orientation"; "custom input bounds"; "Store dimensions precisely, avoid repeated
    // rounding". The fields hold the paper as printed: the longer edge across makes it landscape, turning it swaps them, and
    // the dimensions of a catalog format name that format. A size outside the limits is explained and cannot be used.
    [ AvaloniaFact( DisplayName = "The catalog takes typed dimensions as printed, names the format that has them, and explains a size outside the limits instead of changing it" ) ]
    public void TakesDimensions()
    {
        using Catalog catalog = new( "A5", start: PaperCatalogStart.CustomSize );
        var dialog = catalog.Dialog;
        Assert.True( dialog.CustomWidth.IsKeyboardFocusWithin );
        Assert.Equal( ( 148m, 210m, false ), Laid() );

        dialog.CustomWidth.Value = 170;
        dialog.CustomHeight.Value = 240;
        Assert.Equal( ( "Custom 170 × 240 mm", "170 × 240 mm · 6.693 × 9.449 in", "Your own dimensions." ), dialog.Shown );
        Assert.False( dialog.Favorite.IsEnabled );
        Assert.Null( dialog.Formats.SelectedItem );
        dialog.Landscape.IsChecked = true;
        Assert.Equal( ( 240m, 170m, true ), Laid() );
        dialog.CustomWidth.Value = 100;
        Assert.Equal( ( 100m, 170m, false ), Laid() );

        foreach ( var refused in new decimal?[] { 9.999m, null, 5000.001m } )
        {
            dialog.CustomWidth.Value = refused;
            Assert.False( dialog.Use.IsEnabled );
            Assert.Equal( "The edges of your own size can be 10 to 5000 mm long.", dialog.Refusal );
            Assert.Equal( refused, dialog.CustomWidth.Value );
        }

        dialog.CustomWidth.Value = 210;
        dialog.CustomHeight.Value = 148;
        Assert.Null( dialog.Refusal );
        Assert.Equal( "A5", dialog.Shown.Name );
        Assert.Equal( ( 210m, 148m, true ), Laid() );
        catalog.Use();
        Assert.Equal( new( PaperCatalog.Find( "A5" )!, true ), catalog.Chosen );
        return;

        ( decimal?, decimal?, bool? ) Laid() => ( dialog.CustomWidth.Value, dialog.CustomHeight.Value, dialog.Landscape.IsChecked );
    }

    // #415: "Store dimensions precisely, avoid repeated rounding". In inches the edges of A5 have no exact value; showing
    // them, passing through the fields and turning the paper leave the format as it is.
    [ AvaloniaFact( DisplayName = "A size shown in inches stays the same format while it is turned and its fields are only passed through" ) ]
    public void KeepsFormatInInches()
    {
        using Catalog catalog = new( "A5", unit: PaperUnit.Inch );
        catalog.Dialog.CustomWidth.Focus();
        catalog.Dialog.CustomHeight.Focus();
        catalog.Dialog.Landscape.IsChecked = true;
        catalog.Dialog.Search.Focus();
        Dispatcher.UIThread.RunJobs();
        Assert.Equal( ( "A5", "8.268 × 5.827 in · 210 × 148 mm" ), ( catalog.Dialog.Shown.Name, catalog.Dialog.Shown.Sizes ) );
        catalog.Use();
        Assert.Equal( new( PaperCatalog.Find( "A5" )!, true ), catalog.Chosen );
    }

    // #415: "preview"; "Persist exact dimensions and show width × height and orientation". The sketch has the proportions of
    // the paper as it lies and shows an A4 page in the same scale, so A3 across is as high as A4 and twice as wide.
    [ AvaloniaFact( DisplayName = "The catalog sketches the paper as it lies, in one scale with the outline of an A4 page" ) ]
    public void SketchesPaper()
    {
        using Catalog catalog = new( "A3" );
        catalog.Dialog.Landscape.IsChecked = true;
        var sketch = catalog.Dialog.GetLogicalDescendants().OfType<PaperSketch>().Single();
        var ( paper, reference ) = sketch.Boxes();
        Assert.Equal( sketch.Width, paper.Width, 0.001 );
        Assert.Equal( 420.0 / 297, paper.Width / paper.Height, 0.001 );
        Assert.Equal( paper.Height, reference.Height, 0.001 );
        Assert.Equal( paper.Width / 2, reference.Width, 0.001 );
        Assert.Equal( paper.BottomLeft, reference.BottomLeft );
    }

    // #415: "printer-supported filtering without restricting PDF output"; "filter unsupported hardware only when requested"; built for the
    // finding of #611 that nothing used the filter. The catalog lists every size until a printer is chosen. Then it lists that printer's papers,
    // also where the driver rounds them, and searches among them; the shown size, any typed size and a size the printer lacks can still be used.
    [ AvaloniaFact( DisplayName = "The catalog lists only the papers of a printer when one is chosen, and still takes a size that printer does not have" ) ]
    public void NarrowsToPrinter()
    {
        Printer office = new( "office", "Office laser", IsDefault: true ), labels = new( "labels", "Label printer" ), silent = new( "silent", "Old printer" );
        PrintingTests.Printers printers = new( office, labels, silent )
        {
            Offered =
            {
                [ office.Id ] = Offering( ( 209_903, 297_039 ), ( 184_100, 266_700 ) ),
                [ labels.Id ] = Offering( ( 62_000, 29_000 ) ),
                [ silent.Id ] = PrinterCapabilities.Unknown
            }
        };
        string[] all = [ .. PaperCatalog.All.Select( format => format.Id ) ];
        using Catalog catalog = new( "A5", printers: printers );
        var dialog = catalog.Dialog;
        Assert.True( dialog.Printers.IsVisible );
        Assert.Equal( [ "Every paper size", "Papers of Office laser", "Papers of Label printer", "Papers of Old printer" ], dialog.Printers.Items.Select( option => option!.ToString() ) );
        Assert.Equal( ( 0, null ), ( dialog.Printers.SelectedIndex, dialog.PrinterNote ) );
        Assert.Equal( all, dialog.Listed );

        TaskCompletionSource answer = new();
        printers.Answers = answer.Task;
        Choose( 1 );
        Assert.Equal( PrintSetupText.PrintJobAsking, dialog.PrinterNote );
        Assert.Equal( all, dialog.Listed );
        Choose( 0 );
        answer.SetResult();
        Dispatcher.UIThread.RunJobs();
        Assert.Null( dialog.PrinterNote );
        Assert.Equal( all, dialog.Listed );

        Choose( 1 );
        Assert.Equal( [ "A4", "Executive" ], dialog.Listed );
        Assert.Equal( ( "A5", true, null ), ( dialog.Shown.Name, dialog.Use.IsEnabled, dialog.Refusal ) );
        Find( "a4" );
        Assert.Equal( [ "A4" ], dialog.Listed );
        Find( "foolscap" );
        Assert.Equal( "Office laser has no such paper. “Every paper size” lists the others.", dialog.Refusal );
        Find( "" );

        Choose( 2 );
        Assert.Empty( dialog.Listed );
        Assert.True( dialog.Use.IsEnabled );
        Choose( 3 );
        Assert.Equal( all, dialog.Listed );
        Assert.Equal( "This printer does not name its papers, so every size is listed.", dialog.PrinterNote );

        Choose( 1 );
        dialog.CustomWidth.Value = 297;
        dialog.CustomHeight.Value = 420;
        Assert.Equal( ( "A3", null ), ( dialog.Shown.Name, dialog.Formats.SelectedItem ) );
        catalog.Use();
        Assert.Equal( new( PaperCatalog.Find( "A3" )!, false ), catalog.Chosen );
        return;

        void Find( string query )
        {
            dialog.Search.Text = query;
            Dispatcher.UIThread.RunJobs();
        }

        void Choose( int index )
        {
            dialog.Printers.SelectedIndex = index;
            Dispatcher.UIThread.RunJobs();
        }

        static PrinterCapabilities Offering( params ( long Width, long Height )[] papers ) =>
            new( [ .. papers.Select( paper => new PrinterPaper( "", PrinterMediaSize.Of( paper.Width, paper.Height ) ) ) ], AnyPaper: true, BothSides: true );
    }

    // #415: acceptance "independent of installed printer". Nothing asks for a printer where the platform names none or has none.
    [ AvaloniaTheory( DisplayName = "Without a printer to name, the catalog offers no choice of one and is otherwise the same" ) ]
    [ InlineData( PrinterAccess.None ) ]
    [ InlineData( PrinterAccess.PlatformDialog ) ]
    [ InlineData( PrinterAccess.Listed ) ]
    public void NeedsNoPrinter( PrinterAccess access )
    {
        Printer[] installed = access == PrinterAccess.Listed ? [] : [ new( "office", "Office laser" ) ];
        using Catalog catalog = new( "A5", printers: new PrintingTests.Printers( installed )
        {
            Access = access
        } );
        Assert.False( catalog.Dialog.Printers.IsVisible );
        Assert.Equal( PaperCatalog.All.Select( format => format.Id ), catalog.Dialog.Listed );
    }

    // #415: "recently used and favorite sizes". Marking a favorite in the catalog keeps the size selected and in its place,
    // and stays although the catalog is cancelled.
    [ AvaloniaFact( DisplayName = "A size marked in the catalog is a favorite at once and keeps its place and the selection" ) ]
    public void MarksFavorites()
    {
        using Catalog catalog = new( "SRA3" );
        catalog.Dialog.Favorite.IsChecked = true;
        Assert.Equal( [ "SRA3" ], catalog.Favorites.Ids );
        Assert.Equal( "SRA3", catalog.Dialog.Shown.Name );
        Assert.NotNull( catalog.Dialog.Formats.SelectedItem );
        Dispatcher.UIThread.RunJobs();
        Assert.Equal( "★ SRA3 · 320 × 450 mm · ISO 217, untrimmed",
            AutomationProperties.GetName( catalog.Dialog.Formats.ContainerFromIndex( catalog.Dialog.Formats.SelectedIndex )! ) );
        catalog.Press( Key.Escape, PhysicalKey.Escape );
        Assert.Null( catalog.Chosen );
        Assert.True( catalog.Favorites.Contains( "SRA3" ) );
    }

    // #415: "orientation"; "undo/revert" is the profile's own (#443). The chosen paper and its orientation are one step of the
    // profile the catalog was opened for; a cancelled catalog and one whose profile has changed meanwhile state nothing.
    [ AvaloniaFact( DisplayName = "A paper chosen in the catalog states its size and orientation as one step, and only in the profile the catalog was opened for" ) ]
    public async Task StatesChosenPaper()
    {
        RibbonMenu.LoadStyles();
        Recents recents = new();
        PrintSettingsPanel panel = new( new NameScope(), new Favorites(), paperRecents: recents );
        PrintProfileEditor editor = new( panel, _ =>
        {
        }, Nothing, Nothing );
        PreviewHost host = new( panel );
        using var workspace = new PrintWorkspace( host );
        var initial = panel.Profile;
        PaperChoice chosen = new( PaperCatalog.Resolve( OwnSize )!, false );
        host.ChoosePaper = request =>
        {
            Assert.Equal( ( "sheetPaper", PaperCatalogStart.CustomSize ), ( request.Setting.Key, request.Start ) );
            Assert.Same( host.Printers, request.Printers );
            Assert.Equal( new( PaperCatalog.Resolve( Stated( panel, "sheetPaper" ) )!, true ), request.Current );
            using PaperCatalogDialog dialog = new( request );
            Assert.Equal( "Sheet size · catalog", dialog.Title );
            return Task.FromResult<PaperChoice?>( chosen );
        };
        await ChooseAsync();
        Assert.Equal( ( OwnSize, "portrait" ), ( Stated( panel, "sheetPaper" ), Stated( panel, "sheetOrientation" ) ) );
        Assert.Equal( [ OwnSize ], recents.Ids );
        Assert.True( panel.UndoChange() );
        Assert.Equal( initial, panel.Profile );

        host.ChoosePaper = _ => Task.FromResult<PaperChoice?>( null );
        await ChooseAsync();
        Assert.Equal( initial, panel.Profile );
        Assert.True( panel.RedoChange(), "A cancelled catalog keeps the undone step" );

        var newer = PrintProfiles.Edit( panel.Profile, "gutter", PrintSettingValue.Of( 13m ) );
        host.ChoosePaper = _ =>
        {
            panel.Change( newer, "Gutter" );
            return Task.FromResult<PaperChoice?>( new( PaperCatalog.Find( "A3" )!, false ) );
        };
        await ChooseAsync();
        Assert.Equal( newer, panel.Profile );
        Assert.Equal( PrintSetupText.PrintOutputSourceChanged, host.Status );
        workspace.Cancel();
        return;

        Task ChooseAsync() => workspace.ChoosePaperAsync( editor, "sheetPaper", PaperCatalogStart.CustomSize );
    }

    private static void Nothing()
    {
    }

    /// <summary>The value the print resolves a setting to: the profile's own, or the default it states nothing over.</summary>
    private static string Stated( PrintSettingsPanel panel, string setting ) => panel.StatusOf( setting ).Effective.Value.Text;

    /// <summary>The catalog in a window, and what it closed with.</summary>
    private sealed class Catalog : IDisposable
    {
        private readonly Window _window;

        public Catalog( string current, PaperUnit unit = PaperUnit.Millimeter, PaperCatalogStart start = PaperCatalogStart.Search, IPrinters? printers = null )
        {
            // The list builds its rows, and the default and cancel buttons take their keys, in a templated window.
            RibbonMenu.LoadStyles( true );
            Dialog = new( new( PrintSettingRegistry.Find( "paper" )!, new( PaperCatalog.Resolve( current )!, false ), unit, Favorites, printers ?? new NoPrinters(), start ) );
            Dialog.CloseRequested += result => ( Closed, Chosen ) = ( true, ( PaperChoice? ) result );
            _window = new()
            {
                Width = 560,
                Height = 680,
                Content = Dialog
            };
            _window.Show();
            Dialog.ReportOpened();
            Dispatcher.UIThread.RunJobs();
        }

        public PaperCatalogDialog Dialog { get; }
        public Favorites Favorites { get; } = new();
        public bool Closed { get; private set; }
        public PaperChoice? Chosen { get; private set; }

        public void Press( Key key, PhysicalKey physical )
        {
            _window.KeyPress( key, RawInputModifiers.None, physical, null );
            _window.KeyRelease( key, RawInputModifiers.None, physical, null );
            Dispatcher.UIThread.RunJobs();
        }

        public void DoubleTap( Control row )
        {
            var centre = row.TranslatePoint( new( row.Bounds.Width / 2, row.Bounds.Height / 2 ), _window )!.Value;
            for ( var tap = 0; tap < 2; tap ++ )
            {
                _window.MouseDown( centre, MouseButton.Left );
                _window.MouseUp( centre, MouseButton.Left );
            }
            Dispatcher.UIThread.RunJobs();
        }

        public void Use() => Dialog.Use.RaiseEvent( new RoutedEventArgs( Button.ClickEvent ) );

        public void Dispose()
        {
            _window.Close();
            Dialog.Dispose();
        }
    }
}
