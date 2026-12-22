using System.Collections.Immutable;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Vipl.BookProof.Core;
using Vipl.BookProof.PrintModel;
using Vipl.BookProof.PrintSetup.Localization;
using Vipl.BookProof.UI.Localization;
using Vipl.BookProof.UI.Themes;
using Xunit;

namespace Vipl.BookProof.PrintSetup.Tests;

/// <summary>
/// Issue #427 ("before/after inspection", "exact source/changed output anchors"; approved V17 Print › Preparation, "Conversion
/// changes"): the list of what preparing a print changed in the book, below the pages of the preview and in a dialog.
/// </summary>
public sealed class PrintChangesTests
{
    private const string Path = "text/one.xhtml";

    private static readonly IBrush DeleteInk = Brushes.Maroon, InsertInk = Brushes.DarkGreen;

    /// <summary>A reworded block, one that was left out and one that only the print has, on the second, third and fourth page of five.</summary>
    private static readonly PrintPreparationChange Reworded = Change( PrintPreparationChangeKind.Text, 1, [ Block( 1, "", "„Navod“ na početku." ) ], [ Block( 1, "", "\"Navod\" na početku." ) ] ),
        LeftOut = Change( PrintPreparationChangeKind.Structure, 2, [ Block( 2, "<p>", "\u00A0" ) ], [] ),
        Added = Change( PrintPreparationChangeKind.Structure, 3, [], [ Block( 3, "", "Pročitan dokument." ) ] );

    // #427: a side is an excerpt of its blocks (V17: 220 characters) around the place where the sides begin to differ, so a change
    // deep in a long paragraph is seen. Only the words and marks that differ are marked, so the quotation marks of a dialogue do not
    // hide each other. Blocks stand apart, and a changed no-break space, which looks like any other, is named, as the texts of the
    // comparison name it.
    // The rows state a side as its blocks, a line for each. An excerpt begins with a whole word, and a script without spaces is
    // compared character by character. The two faces share their first code unit, and the accent stands on the letter before it.
    [ Theory( DisplayName = "Both sides of a change mark the words that differ around the first of them, with blocks apart" ) ]
    [ InlineData( "„Navod“ na početku.", "\"Navod\" na početku.", "⟦„⟧Navod⟦“⟧ na početku. => ⟦\"⟧Navod⟦\"⟧ na početku." ) ]
    [ InlineData( "<p class=\"letter\">The colour of\u00A0it.",
        "<blockquote class=\"letter\">The color of\u00A0it.",
        "<⟦p⟧ class=\"letter\">The ⟦colour⟧ of\u00A0it. => <⟦blockquote⟧ class=\"letter\">The ⟦color⟧ of\u00A0it." ) ]
    [ InlineData( "Ово је 1. књига.", "Ovo je 1. knjiga.", "⟦Ово је⟧ 1. ⟦књига⟧. => ⟦Ovo je⟧ 1. ⟦knjiga⟧." ) ]
    [ InlineData( "<p>Prvi red\n<p>nastavlja se.", "<p>Prvi red nastavlja se.", "<p>Prvi red ⟦¶ <p>⟧nastavlja se. => <p>Prvi red nastavlja se." ) ]
    [ InlineData( "Početak reda koji je duži od onoga što stane pre stare reči.",
        "Početak reda koji je duži od onoga što stane pre nove reči.",
        "…koji je duži od onoga što stane pre ⟦stare⟧ reči. => …koji je duži od onoga što stane pre ⟦nove⟧ reči." ) ]
    [ InlineData( "これは古い本です", "これは新い本です", "これは⟦古⟧い本です => これは⟦新⟧い本です" ) ]
    [ InlineData( "a\U0001F600b", "a\U0001F601b", "a⟦\U0001F600⟧b => a⟦\U0001F601⟧b" ) ]
    [ InlineData( "cafe", "cafe\u0301", "⟦cafe⟧ => ⟦cafe\u0301⟧" ) ]
    public void ExcerptsShowWhatDiffers( string before, string after, string expected ) => Assert.Equal( expected, Excerpts( before, after ) );

    [ Fact( DisplayName = "An excerpt names a changed no-break space, and starts and ends between whole characters deep in a paragraph" ) ]
    public void ExcerptsNameNoBreakSpaces()
    {
        Assert.Equal( $"10⟦{ControlsText.NonbreakingSpaceMarker}⟧km => 10⟦ ⟧km", Excerpts( "10\u00A0km", "10 km" ) );
        Assert.Equal( $"⟦<p>{ControlsText.Format( PrintSetupText.PrintChangesSpaces, 3 )}⟧ => ", Excerpts( "<p>\u00A0\u00A0\u00A0", "" ) );

        // In a paragraph of faces, each two code units long, the excerpt starts and ends between two of them.
        var faces = string.Concat( Enumerable.Repeat( "\U0001F600", 400 ) );
        var ( before, after ) = PrintChangeText.Of( new( PrintPreparationChangeKind.Text, Blocks( faces + "x" + faces ), Blocks( faces + "y" + faces ) ) );
        var context = string.Concat( Enumerable.Repeat( "\U0001F600", PrintChangeText.ContextCharacters / 2 ) );
        Assert.StartsWith( "…" + context + "x\U0001F600", before.Text );
        Assert.StartsWith( "…" + context + "y\U0001F600", after.Text );
        Assert.EndsWith( "\U0001F600…", before.Text );
        Assert.InRange( before.Text.Length, PrintChangeText.ExcerptCharacters - 1, PrintChangeText.ExcerptCharacters + 2 );
    }

    // #427 and V17 "Conversion changes · N blocks": the command of the Preparation ribbon lists the changes below the pages, each
    // with its kind, its page and both sides, what differs in the colors of a comparison and never by color alone, since both
    // texts stand beside each other. A selected change shows its page or the side that carries it, Enter opens its source in the
    // Revision, and the status line counts the changes whether or not they are listed. Nothing here edits the book or the profile.
    [ AvaloniaFact( DisplayName = "The preview lists the changes of its print below the pages: a row leads to its page, Enter to its source, and the list hides again" ) ]
    public async Task ListsChangesBelowPages()
    {
        var ( host, workspace, window ) = await OpenAsync( Print( Reworded, LeftOut, Added ) );
        using var printing = workspace;
        var ( panel, list ) = ( workspace.PrintPreview, workspace.PrintPreview.Changes.List );
        Assert.Null( panel.ChangesHeading );
        Assert.False( workspace.PrintPreviewCommandState( PrintPreviewCommand.Changes ) );
        Assert.Contains( ControlsText.Format( PrintSetupText.PrintChangesCount, 3 ), panel.StatusText );

        var fitted = panel.ShownPercent;
        Run( PrintPreviewCommand.Changes );
        Assert.True( workspace.PrintPreviewCommandState( PrintPreviewCommand.Changes ) );
        Assert.True( panel.ShownPercent < fitted && host.Status == panel.StatusText, $"The status does not name the scale beside the list: {host.Status} at {panel.ShownPercent}" );
        Assert.Equal( ControlsText.Format( ControlsText.TwoPartDetail, PrintSetupText.PrintChangesTitle, 3 ), panel.ChangesHeading );
        Assert.Null( panel.Changes.Message );
        Assert.Equal( [ Spoken( PrintSetupText.PrintChangesText, 2, "„Navod“ na početku.", "\"Navod\" na početku." ),
            Spoken( PrintSetupText.PrintChangesStructure, 3, "<p>" + ControlsText.NonbreakingSpaceMarker, PrintSetupText.PrintChangesLeftOut ),
            Spoken( PrintSetupText.PrintChangesStructure, 4, PrintSetupText.PrintChangesAdded, "Pročitan dokument." ) ],
            Enumerable.Range( 0, 3 ).Select( row => AutomationProperties.GetName( Row( row ) ) ) );
        Assert.Equal( [ ( "„", DeleteInk ), ( "“", DeleteInk ), ( "\"", InsertInk ), ( "\"", InsertInk ) ],
            Row( 0 ).GetVisualDescendants().OfType<TextBlock>().SelectMany( text => text.Inlines ?? [] ).OfType<Run>().Where( run => ReferenceEquals( run.Foreground, DeleteInk ) || ReferenceEquals( run.Foreground, InsertInk ) ).Select( run => ( run.Text, run.Foreground ) ) );

        list.SelectedIndex = 1;
        Assert.Equal( 2, panel.View.Page );
        Run( PrintPreviewCommand.Sheets );
        list.SelectedIndex = 0;
        Assert.Equal( ( 1, 1 ), ( panel.View.Side, panel.View.Page ) );
        Enter( 0 );
        Assert.Equal( [ Reworded.Before[ 0 ] ], host.OpenedSources );
        Enter( 2 );
        Assert.Equal( PrintSetupText.PrintChangesAdded, host.Status );

        // The offsets of the list are those of the text that was printed, so a source that changed since is not opened by them.
        host.Session.Workspace.PrintProfile = PrintProfileFile.Serialize( PrintProfiles.Edit( host.Settings.Profile, "gutter", PrintSettingValue.Of( 9m ) ) );
        Enter( 0 );
        Assert.Equal( PrintSetupText.PrintOutputSourceChanged, host.Status );
        Assert.Single( host.OpenedSources );

        var hide = panel.GetVisualDescendants().OfType<Button>().Single( button => AutomationProperties.GetName( button ) == ControlsText.CloseDialog );
        hide.RaiseEvent( new RoutedEventArgs( Button.ClickEvent ) );
        Assert.Null( panel.ChangesHeading );
        Assert.False( workspace.PrintPreviewCommandState( PrintPreviewCommand.Changes ) );
        window.Close();
        return;

        ListBoxItem Row( int index ) => Assert.IsType<ListBoxItem>( list.ContainerFromIndex( index ) );

        void Enter( int index )
        {
            list.SelectedIndex = index;
            Dispatcher.UIThread.RunJobs();
            Row( index ).Focus();
            window.KeyPress( Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null );
            Dispatcher.UIThread.RunJobs();
        }

        void Run( PrintPreviewCommand command )
        {
            workspace.RunPrintPreviewCommand( command );
            Dispatcher.UIThread.RunJobs();
        }

        static string Spoken( string kind, int page, string before, string after ) => ControlsText.Format( PrintSetupText.PrintChangesRow,
            ControlsText.Format( ControlsText.TwoPartDetail, kind, ControlsText.Format( PrintSetupText.PrintChangesPage, page ) ),
            before,
            after );
    }

    // #427: a part of a long book's print (#702) does not know the changes behind it, so the list waits for the whole print and says
    // so; a print whose steps changed nothing says that. A reader who tries settings keeps the change they look at in the next
    // print, and the pages stay where the reader left them.
    [ AvaloniaFact( DisplayName = "The list of changes waits for the whole print, says when nothing changed and keeps the selected change over a new print" ) ]
    public void FollowsThePrint()
    {
        LoadStyles();
        using PrintPreviewPanel panel = new( new() );
        var window = Show( panel );
        var profile = PrintProfiles.Create( PrintProfiles.NewId(), "Proof copy" );
        panel.Change( ( view, _ ) => view with
        {
            Changes = true
        } );
        Assert.Null( panel.ChangesHeading );

        panel.Show( Print( Reworded, LeftOut ), profile, partialPreview: true );
        Assert.Equal( ( PrintSetupText.PrintChangesTitle, PrintSetupText.PrintChangesPartial, 0 ), ( panel.ChangesHeading, panel.Changes.Message, panel.Changes.List.ItemCount ) );
        panel.Show( Print( Reworded, LeftOut ), profile );
        Assert.Equal( ( null, 2 ), ( panel.Changes.Message, panel.Changes.List.ItemCount ) );

        panel.Changes.List.SelectedIndex = 1;
        panel.Change( ( view, plan ) => plan.Go( view, 4 ) );
        panel.Show( Print( Reworded ), profile, partialPreview: true );
        panel.Show( Print( Added, Reworded, Change( PrintPreparationChangeKind.Text, 2, [ Block( 2, "", "Drugi" ) ], [ Block( 2, "", "Treći" ) ] ) ), profile );
        Assert.Equal( ( 2, 4 ), ( panel.Changes.List.SelectedIndex, panel.View.Page ) );

        panel.Show( Print(), profile );
        Assert.Equal( ( PrintSetupText.PrintChangesNone, 0 ), ( panel.Changes.Message, panel.Changes.List.ItemCount ) );
        Assert.DoesNotContain( ControlsText.Format( PrintSetupText.PrintChangesCount, 0 ), panel.StatusText );
        panel.ShowMessage( "No print" );
        Assert.Null( panel.ChangesHeading );
        window.Close();
    }

    // #427, V17 dialog "Conversion changes" with "Compare in workspace": the same rows on their own, with their count and that the
    // book stays as it is. Going on beside the pages, by the button or Enter on a change, opens the list there at that change;
    // closing the dialog leaves the preview as it was. The preflight counts the changes by kind, without the text of the book,
    // which a saved report does not hold.
    [ AvaloniaFact( DisplayName = "The dialog of the changes leads to the selected change below the pages, and the preflight counts the changes by kind" ) ]
    public async Task InspectsChangesInDialog()
    {
        var print = Print( Reworded, LeftOut, Added );
        var ( host, workspace, window ) = await OpenAsync( print );
        using var printing = workspace;
        var panel = workspace.PrintPreview;
        host.InspectChanges = shown =>
        {
            Assert.Same( print, shown );
            return Answered( shown, dialog => dialog.FindControl<Button>( "PrintChangesClose" )! );
        };
        await workspace.RunPrintOutputCommandAsync( PrintOutputCommand.Changes );
        Assert.Null( panel.ChangesHeading );

        host.InspectChanges = shown => Answered( shown,
            dialog =>
            {
                Assert.Contains( ControlsText.Format( PrintSetupText.PrintChangesSummary, 3 ), dialog.GetLogicalDescendants().OfType<TextBlock>().Select( text => text.Text ) );
                dialog.Table.List.SelectedIndex = 2;
                return dialog.FindControl<Button>( "PrintChangesCompare" )!;
            } );
        await workspace.RunPrintOutputCommandAsync( PrintOutputCommand.Changes );
        Assert.NotNull( panel.ChangesHeading );
        Assert.Equal( ( 2, 3 ), ( panel.Changes.List.SelectedIndex, panel.View.Page ) );
        Assert.Equal( panel.StatusText, host.Status );

        using ( PrintChangesDialog unchanged = new( Print() ) )
        {
            Assert.False( unchanged.FindControl<Button>( "PrintChangesCompare" )!.IsEnabled );
            Assert.Equal( PrintSetupText.PrintChangesNone, unchanged.Table.Message );
        }

        var note = ControlsText.Format( PrintSetupText.PrintPreflightChanges, 3, 1, 2, 0 );
        Assert.Contains( new( PrintPreflightSeverity.Note, note ), PrintPreflightReport.Create( print, host.Settings.Profile, PrintPreviewSurface.Pages ).Items );
        Assert.DoesNotContain( PrintPreflightReport.Create( Print(), host.Settings.Profile, PrintPreviewSurface.Pages ).Items, item => item.Message.StartsWith( note[ .. 20 ], StringComparison.Ordinal ) );
        window.Close();
        return;

        static PrintChangesChoice? Answered( PrintArtifacts print, Func<PrintChangesDialog, Button> pressed )
        {
            using PrintChangesDialog dialog = new( print );
            object? answer = null;
            dialog.CloseRequested += result => answer = result;
            pressed( dialog ).RaiseEvent( new RoutedEventArgs( Button.ClickEvent ) );
            return ( PrintChangesChoice? ) answer;
        }
    }

    /// <summary>The print workspace of a revision whose print is the stated one, with its preview in a window.</summary>
    private static async Task<( PreviewHost Host, PrintWorkspace Workspace, Window Window )> OpenAsync( PrintArtifacts print )
    {
        LoadStyles();
        ( Application.Current!.Resources[ "Studio.Diff.DeleteText" ], Application.Current.Resources[ "Studio.Diff.InsertText" ] ) = ( DeleteInk, InsertInk );
        PreviewHost host = new( new( new NameScope(), new Favorites() ) )
        {
            Render = _ => print,
            Options =
            {
                RefreshMilliseconds = 0
            }
        };
        host.Session.SetBook( BookSide.Revision, await PrintSetupTests.LongBookAsync() );
        PrintWorkspace workspace = new( host );
        var window = Show( workspace.PreparePreviewPane() );
        await workspace.PrintPreviewTask;
        Dispatcher.UIThread.RunJobs();
        return ( host, workspace, window );
    }

    /// <summary>Loads the styles of the module over the shared metrics, which give the button of the list its size.</summary>
    private static void LoadStyles()
    {
        RibbonMenu.LoadStyles( true );
        Application.Current!.Styles.Insert( 1, new StudioMetrics() );
    }

    private static Window Show( PrintPreviewPanel panel )
    {
        Window window = new()
        {
            Width = 900,
            Height = 900,
            Classes = { StudioClasses.Studio },
            Content = panel
        };
        window.Show();
        return window;
    }

    /// <summary>A print of five A5 pages, each with one paragraph of the document, and of its sheets with a page on every side.</summary>
    private static PrintArtifacts Print( params PrintPreparationChange[] changes )
    {
        const int pages = 5;
        PrintImpositionSettings settings = new( PrintImpositionKind.Sequential, 0, PrintSheetDuplex.LongEdge, 210_000, 297_000, 0, 0, 0, false );
        return new( [ 1 ],
            [ 2 ],
            pages,
            420,
            595,
            PrintImpositionPlan.Create( pages, 148_000, 210_000, settings ),
            [],
            [ .. Enumerable.Repeat( "", pages ) ] )
        {
            PageSources = [ .. Enumerable.Range( 0, pages ).Select( page => ImmutableArray.Create( Position( page ) ) ) ],
            PreparationChanges = [ .. changes ]
        };
    }

    private static PrintPosition Position( int page ) => new( Path, $"/html/body[1]/p[{page + 1}]" );

    private static PrintPreparedBlock Block( int page, string markup, string text ) => new( Position( page ), page * 100, markup, text );

    private static PrintPreparationChange Change( PrintPreparationChangeKind kind, int page, ImmutableArray<PrintPreparedBlock> before, ImmutableArray<PrintPreparedBlock> after ) => new( kind, before, after )
    {
        Place = Position( page )
    };

    /// <summary>The blocks of a side as a test states them: a line for each, which may begin with its start tag.</summary>
    private static ImmutableArray<PrintPreparedBlock> Blocks( string side ) => [ .. side.Split( '\n', StringSplitOptions.RemoveEmptyEntries ).Select( ( line, index ) =>
    {
        var text = line.StartsWith( '<' ) ? line.IndexOf( '>', StringComparison.Ordinal ) + 1 : 0;
        return Block( index + 1, line[ .. text ], line[ text .. ] );
    } ) ];

    /// <summary>Both excerpts of a change, each with the part that differs in brackets.</summary>
    private static string Excerpts( string before, string after )
    {
        var sides = PrintChangeText.Of( new( PrintPreparationChangeKind.Text, Blocks( before ), Blocks( after ) ) );
        return Marked( sides.Before ) + " => " + Marked( sides.After );

        static string Marked( PrintChangeText side ) => side.Changed.Reverse().Aggregate( side.Text, ( text, range ) => text.Insert( range.End.Value, "⟧" ).Insert( range.Start.Value, "⟦" ) );
    }
}
