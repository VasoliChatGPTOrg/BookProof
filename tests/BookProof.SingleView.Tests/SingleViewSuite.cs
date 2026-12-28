using Avalonia.Automation;
using Avalonia.Threading;
using Vipl.BookProof.App;
using Vipl.BookProof.App.Dialogs;
using Vipl.BookProof.App.Infrastructure;
using Vipl.BookProof.App.Localization;
using Vipl.BookProof.Reading.Localization;
using Vipl.BookProof.Ribbon.Rendering;
using Vipl.BookProof.App.Startup;
using Vipl.BookProof.App.Tests;
using Vipl.BookProof.BookModel;
using Vipl.BookProof.Core;
using Vipl.BookProof.PdfEvidence;
using Vipl.BookProof.PrintModel;
using Vipl.BookProof.PrintSetup;
using Vipl.BookProof.Shell.Dialogs;
using Vipl.BookProof.Shell.Localization;
using Vipl.BookProof.UI.Dialogs;
using Vipl.BookProof.UI.Localization;
using BookProofApp = Vipl.BookProof.App.App;

namespace Vipl.BookProof.SingleView.Tests;

// Issue #399: the single-view build that the browser, Android and iOS heads run fills each form factor with the
// workspace, opens the demo book and shows its dialogs inside the view; these checks keep that host working.
internal sealed partial class SingleViewSuite( GuiCaptureReport? report )
{
    internal void BundledNotices()
    {
        Assert.True( BundledAssets.License( "PEACHPDF-LICENSE.txt" ).Contains( "Justin Haygood", StringComparison.Ordinal ),
            "The bundled PeachPDF license is missing its copyright holder" );
        Assert.True( BundledAssets.License( "PEACHPDF-THIRD-PARTY-LICENSES.md" ).Contains( "Hyphenation patterns", StringComparison.Ordinal ),
            "The bundled PeachPDF notices are missing the hyphenation patterns" );
        // Issue #673 ("licenses"): the phone and browser heads carry the notices of Skia, HarfBuzz and .NET as the desktop does.
        Assert.Contains( "HarfBuzz", BundledAssets.License( "PACKAGE-LICENSES.txt" ), StringComparison.Ordinal );
        Assert.Contains( "Copyright 2014 The PDFium Authors", BundledAssets.License( "PACKAGE-LICENSES.txt" ), StringComparison.Ordinal );
    }

    internal void WorkspaceSize( string name, int width, int height, bool touch )
    {
        var ( view, host, studio ) = Open( width, height, touch );
        Assert.True( ReferenceEquals( host.Workspace, studio ), "The workspace window is not the view's workspace" );
        var onScreen = OnScreen( studio );
        Assert.True( Math.Abs( onScreen.Width - width ) < 1 && Math.Abs( onScreen.Height - height ) < 1 && onScreen.Position == default,
            "The workspace covers " + onScreen + " of a " + width + "x" + height + " view" );
        Assert.True( studio.Bounds.Width >= studio.MinWidth, "The workspace is laid out below its minimum width" );
        // #399, #651: the single view shows the shared theme, so its window keeps the colour that Window.studio gives the desktop window.
        Assert.True( studio.TryFindResource( "Studio.Canvas", studio.ActualThemeVariant, out var canvas ) && ReferenceEquals( studio.Background, canvas ),
            "The workspace shows " + studio.Background + " instead of the theme's canvas" );
        Assert.True( studio.Session.Project.After is not null, "The demo book did not open" );
        // #647 and #441 extend the reduced edition checks to both pages in a single package.
        CheckWorkspacePage( studio, StudioRibbonTab.Reading, "reading" );
        Assert.True( studio.Ribbon.Items.OfType<TabItem>().Count( item => Equals( item.Tag, StudioRibbonTab.Annotations ) ) ==
            ( FullStudioModules.Modules.Any( module => module.Descriptor.Id.Value == "workspace.reading" ) ? 1 : 0 ),
            "The Annotations page did not follow the Reading workspace" );
        // #647 and #442. Removing the Print layout must remove its controls at every form factor.
        CheckPrintPages( studio );
        CheckWorkspacePage( studio, StudioRibbonTab.Publishing, "publishing" );
        CheckWorkspacePage( studio, StudioRibbonTab.Automation, "automation" );
        CheckSharedPages( studio );
        CheckTouchLayout( view, host, studio, width, height, touch );
        report?.Add( view, "single-view-" + name, "single-view", "light" );
        view.Close();
    }

    internal void WidenedRibbon( int width, int height, bool demo )
    {
        const int WideWidth = 1440;
        const int WideHeight = 900;
        var ( wide, _, expected ) = Open( WideWidth, WideHeight, demo: demo );
        var commands = RibbonCommands( expected );
        wide.Close();
        Assert.NotEmpty( commands );

        var ( view, _, studio ) = Open( width, height, demo: demo );
        view.Width = WideWidth;
        view.Height = WideHeight;
        var idle = studio.WhenIdleAsync();
        Wait( () => idle );
        Settle( view );
        report?.Add( view, "single-view-widened-" + ( demo ? "demo-" : "empty-" ) + width, "single-view", "light" );
        Assert.Equal( commands, RibbonCommands( studio ) );
        view.Close();
    }

    /// <summary>The ribbon's visible command buttons with their sizes and the colours of their icons.</summary>
    private static string[] RibbonCommands( StudioWindow studio ) =>
    [
        .. studio.Ribbon.GetVisualDescendants()
            .OfType<Button>()
            .Where( button => button.IsEffectivelyVisible && button.Tag is string )
            .Select( button => button.Tag + " " + button.Bounds.Size + " " +
                string.Join( ",", button.GetVisualDescendants().OfType<Avalonia.Controls.Shapes.Path>().Select( icon => icon.Stroke?.ToString() ) ) )
    ];

    internal void PrimaryIcon()
    {
        var ( view, _, studio ) = Open( 1440, 900, demo: false );
        var open = studio.GetVisualDescendants().OfType<Button>().Single( button => button.IsEffectivelyVisible && button.Classes.Contains( StudioClasses.Primary ) );
        var icon = open.GetVisualDescendants().OfType<Avalonia.Controls.Shapes.Path>().Single();
        Assert.True( studio.TryFindResource( "Studio.OnPrimary", studio.ActualThemeVariant, out var ink ) );
        Assert.Same( ink, icon.Stroke );
        view.Close();
    }

    internal void InViewDialog()
    {
        var ( view, host, studio ) = Open( 800, 1280 );
        var ( dialog, answer ) = ShowFixture( studio, 300 );
        Settle( view );
        Assert.True( dialog.IsOpen && dialog.IsModal && host.GetVisualDescendants().Contains( dialog ), "The dialog is not shown inside the view" );
        Assert.True( dialog.Bounds.Width <= 800 && dialog.TranslatePoint( default, host ) is { X: >= 0, Y: >= 0 }, "The dialog leaves the view: " + dialog.Bounds );
        Assert.True( studio.IsEffectivelyVisible && host.Workspace == studio, "Opening a dialog replaced the workspace" );
        var cancelled = false;
        void Refuse( object? sender, Vipl.BookProof.App.WindowClosingEventArgs e ) => e.Cancel = cancelled = true;
        dialog.Closing += Refuse;
        dialog.Close( "ignored" );
        Assert.True( cancelled && dialog.IsOpen && !answer.IsCompleted, "A cancelled close removed the dialog" );
        dialog.Closing -= Refuse;
        report?.Add( view, "single-view-dialog", "single-view", "light" );
        dialog.Close( "accepted" );
        Settle( view );
        Assert.True( !dialog.IsOpen && !host.GetVisualDescendants().Contains( dialog ), "The closed dialog is still in the view" );
        Assert.True( answer.IsCompleted && answer.Result == "accepted", "The dialog result was lost" );
        view.Close();
    }

    /// <summary>Asks through a dialog that is wider than any view.</summary>
    private static ( Vipl.BookProof.App.Window Dialog, Task<string> Answer ) ShowFixture( StudioWindow studio, double height )
    {
        var dialog = new Vipl.BookProof.App.Window
        {
            Title = "Fixture",
            Width = 2000,
            Height = height,
            Content = new TextBlock
            {
                Text = "In-app dialog"
            }
        };
        return ( dialog, dialog.ShowDialog<string>( studio ) );
    }

    internal void ExternalLinks()
    {
        var ( view, _, studio ) = Open( 800, 1280 );
        Assert.True( studio.ExternalLinks is ExternalLinks, "The single view does not open links with the production opener" );
        Assert.True( ReferenceEquals( TopLevel.GetTopLevel( studio ), view ), "The workspace does not resolve the view's top level" );
        var address = new Uri( "https://example.org/" );
        var opened = studio.ExternalLinks.OpenAsync( studio, address );
        Wait( () => opened );
        var launched = view.Launcher.LaunchUriAsync( address );
        Wait( () => launched );
        Assert.True( opened.Result == launched.Result, "The link did not take the host launcher's answer: " + opened.Result );
        view.Close();
    }

    internal void DemoScan()
    {
        var ( view, _, studio ) = Open( 1440, 900 );
        var scan = studio.Session.Project.PdfContent;
        Assert.True( !scan.IsDefault && studio.Session.Project.PdfName == "source.pdf", "The demo opened without its scan" );
        Wait( () => studio.PdfPages.TextLayer.Pending );
        var text = PdfTextReader.Read( scan, CancellationToken.None );
        Assert.True( text.Pages is [ _, _, var last ] && last.Contains( "Numbers matter", StringComparison.Ordinal ),
            "The demo scan's text layer was not read: " + string.Join( " | ", text.Pages ) );
        view.Close();
    }

    internal void Confirmation()
    {
        var ( view, host, studio ) = Open( 1440, 900 );
        var answer = studio.Choices.ReplacePdfAsync( studio );
        Settle( view );
        // #649: the same modal host now displays the shared confirmation view.
        var dialog = host.GetVisualDescendants().OfType<DialogViewWindow>().SingleOrDefault( window => window.Content is ConfirmationDialog );
        Assert.True( dialog is { Name: "StudioReplacePdfDialog", IsOpen: true, IsModal: true }, "The replace-scan confirmation did not open in the view" );
        dialog!.Close( ConfirmationChoice.Replace );
        Settle( view );
        Assert.True( answer.IsCompleted && answer.Result == ConfirmationChoice.Replace, "The confirmation lost its choice" );
        view.Close();
    }
    // #647 and #600. Extend the real single-view startup exercised by #399 and 20b46c77.
    // An omitted workspace has neither a hidden page nor a binary, and its command still explains the absence.
    private static void CheckWorkspacePage( StudioWindow studio, StudioRibbonTab tab, string name )
    {
        var included = FullStudioModules.Modules.Any( module => module.Descriptor.Id.Value == "workspace." + name );
        var binary = Path.Combine( AppContext.BaseDirectory, $"BookProof.Workspaces.{tab}.dll" );
        Assert.True( File.Exists( binary ) == included, $"The {tab} package does not match the edition" );
        var pages = studio.Ribbon.Items.OfType<TabItem>().Count( item => Equals( item.Tag, tab ) );
        Assert.True( pages == ( included ? 1 : 0 ), $"The {tab} page does not match the edition" );
        Assert.True( studio.CommandUnavailable( "workspace-" + name ) == ( included ? null : ShellText.WorkspaceNotIncluded ),
            $"The {tab} command does not match the edition" );
    }

    // #647, #399 and #470 (8f88023e, 7aa8e154). These pages are shared across workspaces.
    // Removing Review, Accessibility or Structure must not remove or duplicate the tools of another workspace.
    private static void CheckSharedPages( StudioWindow studio )
    {
        StudioRibbonTab[] shared = [ StudioRibbonTab.References, StudioRibbonTab.Epub, StudioRibbonTab.Proofing, StudioRibbonTab.Validation, StudioRibbonTab.View ];
        var registeredOrder = studio.Ribbon.Items.OfType<TabItem>().Select( page => page.Tag ).OfType<StudioRibbonTab>().Where( shared.Contains );
        Assert.True( registeredOrder.SequenceEqual( shared ), "The shared ribbon pages changed identity, order or count" );
        foreach ( var name in new[] { "Review", "Accessibility", "Structure" } )
        {
            var id = name.ToLowerInvariant();
            var installed = FullStudioModules.Modules.Any( module => module.Descriptor.Id.Value == "workspace." + id );
            var binary = Path.Combine( AppContext.BaseDirectory, $"BookProof.Workspaces.{name}.dll" );
            Assert.True( File.Exists( binary ) == installed, $"The {name} binary does not match the edition" );
            Assert.True( studio.CommandUnavailable( "workspace-" + id ) == ( installed ? null : ShellText.WorkspaceNotIncluded ),
                $"The {name} command does not match the installed workspace" );
        }
    }

    // #647 extends #399. Print has five page identities, all different from the package name.
    private static void CheckPrintPages( StudioWindow studio )
    {
        // #700 and #647 (c9572e57): both single-view editions keep the inspector and its catalog without PeachPDF.
        Assert.True( FullStudioModules.Modules.OfType<PrintSetupModule>().Count() == 1, "The shared print setup module is missing or duplicated" );
        Assert.False( File.Exists( Path.Combine( AppContext.BaseDirectory, "BookProof.Print.dll" ) ), "The single-view host ships the desktop print engine" );
        Assert.True( studio.PrintSettings.Profile.Name.Length > 0, "The inspector cannot open without a print engine" );
        var included = FullStudioModules.Modules.Any( module => module.Descriptor.Id.Value == "workspace.print" );
#if BOOKPROOF_WITHOUT_PRINT_WORKSPACE
        // #658. Matching tabs and binaries alone also pass if the host ignores the exclusion.
        Assert.False( included, "The reduced edition registered the Print workspace" );
#endif
        var binary = Path.Combine( AppContext.BaseDirectory, "BookProof.Workspaces.Print.dll" );
        Assert.True( File.Exists( binary ) == included, "The Print workspace binary does not match the edition" );
        StudioRibbonTab[] tabs = [ StudioRibbonTab.PageLayout, StudioRibbonTab.Typesetting, StudioRibbonTab.Preparation, StudioRibbonTab.BookMatter, StudioRibbonTab.PrintOutput ];
        var registered = studio.Ribbon.Items.OfType<TabItem>().Select( page => page.Tag ).OfType<StudioRibbonTab>().Where( tabs.Contains );
        Assert.True( registered.SequenceEqual( included ? tabs : [] ), "The Print tabs do not match the edition" );
        Assert.True( studio.CommandUnavailable( "workspace-print" ) == ( included ? null : ShellText.WorkspaceNotIncluded ),
            "The Print workspace command does not match the edition" );
    }

    internal void WithoutLexicon()
    {
        const string lookup = "dictionary-lookup";
        Assert.False( File.Exists( Path.Combine( AppContext.BaseDirectory, "BookProof.Lexicon.dll" ) ), "The edition ships the Lexicon binary" );
        // #653: neither a leftover Studio catalog nor a satellite of the omitted package may ship.
        Assert.False( typeof( StudioWindow ).Assembly.GetManifestResourceNames().Any( name => name.EndsWith( ".DictionaryUiText.resources", StringComparison.Ordinal ) ),
            "The edition embeds the dictionary UI catalog" );
        Assert.False( Directory.EnumerateFiles( AppContext.BaseDirectory, "BookProof.Lexicon.resources.dll", SearchOption.AllDirectories ).Any(),
            "The edition ships dictionary translations" );
        var ( view, _, studio ) = Open( 1440, 900 );
        try
        {
            var revision = studio.Session.Project.After;
            Assert.True( revision is not null, "The demo book did not open" );
            foreach ( var ( command, workspace ) in new[]
            {
                ( "workspace-edit", WorkspaceKind.Edit ), ( "workspace-reading", WorkspaceKind.Reading )
                } )
            {
                var activation = studio.ExecuteAsync( command );
                Wait( () => activation );
                activation.GetAwaiter().GetResult();
                Settle( view );
                Assert.True( studio.State.ActiveWorkspace == workspace && ReferenceEquals( studio.Session.Project.After, revision ),
                    "The book did not stay open in " + workspace );
                Assert.True( studio.ContentCommands.All( handler => handler.Id != lookup ) && !studio.Commands.ContainsKey( lookup ) &&
                    studio.SearchCommandsFor( lookup ).All( result => result.Id != lookup ),
                    "Dictionary Lookup was exposed in " + workspace );
            }

            // #647, #653 and #709. The Reading page must retain its other five groups in V18 order
            // without an empty dictionary group taking space when no provider is installed.
            var reading = studio.Ribbon.Items.OfType<TabItem>().Single( item => Equals( item.Tag, StudioRibbonTab.Reading ) );
            var strip = ( RibbonStrip ) reading.Content!;
            var captions = strip.Children.OfType<RibbonGroup>().Select( AutomationProperties.GetName );
            Assert.True( captions.SequenceEqual( [ ReadingText.RibbonNavigation, ReadingText.RibbonChapters, ReadingText.RibbonFlow, ControlsText.Typography, ReadingText.RibbonSourcePages ] ),
                "The edition without Lexicon did not retain exactly the five Reading groups" );
        }
        finally
        {
            view.Close();
        }
    }

    internal async Task WithoutPublishingAsync()
    {
        foreach ( var name in new[]
        {
            "BookProof.Publishing.dll", "BookProof.Publishing.resources.dll", "BookProof.Workspaces.Publishing.dll"
        } )
        {
            Assert.False( Directory.EnumerateFiles( AppContext.BaseDirectory, name, SearchOption.AllDirectories ).Any(), name );
        }
        var ( view, _, studio ) = Open( 1440, 900 );
        try
        {
            Assert.True( studio.Session.Project.After is not null && studio.HandlesCommand( "export" ), "The revision lost EPUB export" );
            Assert.True( studio.CommandUnavailable( "workspace-publishing" ) == ShellText.WorkspaceNotIncluded, "The workspace is still available" );
            Assert.True( !studio.HandlesCommand( "publication-readiness" ) && !studio.Commands.ContainsKey( "publication-readiness" ),
                "The omitted readiness dialog still has a command" );
            // #647. Saved aliases for missing panels return a localized refusal and stay out of the palette.
            Assert.True( studio.CommandUnavailable( "panel-publication" ) == UiText.PanelNotInstalled &&
                studio.SearchCommandsFor( "panel-publication" ).All( result => result.Id != "panel-publication" ),
                "The omitted dashboard still has a usable panel toggle" );
            await VerifyExportAsync( studio );
        }
        finally
        {
            view.Close();
        }
    }

    // #675, #683, #600. An installed export handler must still write a readable revision
    // when the optional readiness dashboard and its providers are absent.
    private static async Task VerifyExportAsync( StudioWindow studio )
    {
        var revision = Assert.IsType<Book>( studio.Session.Project.After );
        var expected = Contents( revision );
        Assert.NotEmpty( expected );
        var path = Path.Combine( Path.GetTempPath(), Guid.NewGuid() + ".epub" );
        try
        {
            await studio.ExportRevisionToAsync( path );
            var exported = await Book.LoadAsync( path, TestContext.Current.CancellationToken );
            Assert.Equal( expected, Contents( exported ) );
            Assert.Equal( expected, Contents( revision ) );
        }
        finally
        {
            File.Delete( path );
        }

        static ( string Path, string Source )[] Contents( Book book ) => [ .. book.Documents.Select( document => ( document.Path, document.Serialize() ) ) ];
    }

    private static ( Avalonia.Controls.Window View, SingleViewHost Host, StudioWindow Studio ) Open( int width, int height, bool touch = false,
        Func<SingleViewHost>? create = null, bool demo = true )
    {
        // The same entry point the browser, Android and iOS heads use.
        BookProofApp.StartupArguments = demo ? [ "--demo" ] : [];
        var host = ( create ?? BookProofApp.CreateSingleView )();
        host.TouchInput = touch;
        var view = new Avalonia.Controls.Window
        {
            Width = width,
            Height = height,
            Content = host
        };
        view.Show();
        Settle( view );
        var studio = host.Workspace as StudioWindow ?? throw new InvalidOperationException( "The view did not create its workspace when it was attached." );
        var startup = studio.StartupTask;
        while ( !startup.IsCompleted )
        {
            Dispatcher.UIThread.RunJobs();
            Thread.Sleep( 1 );
        }
        startup.GetAwaiter().GetResult();
        var idle = studio.WhenIdleAsync();
        Wait( () =>
        {
            PostponeRecovery( host );
            return idle;
        } );
        Settle( view );
        return ( view, host, studio );
    }

    /// <summary>
    /// A workspace without the demo offers the recovery copies that views of earlier checks left, and is not idle before the offer
    /// is answered. Closing it keeps the copies, as a reader who decides later does.
    /// </summary>
    private static void PostponeRecovery( SingleViewHost host ) => host.GetVisualDescendants()
        .OfType<RecoveryDialog>()
        .FirstOrDefault()?.FindAncestorOfType<Vipl.BookProof.App.Window>()?.Close();

    /// <summary>The part of the view a window or a popup covers, with the scale it is shown at.</summary>
    private static Rect OnScreen( Visual visual )
    {
        var shown = visual.GetTransformedBounds()!.Value;
        return shown.Bounds.TransformToAABB( shown.Transform );
    }

    private static void Wait( Func<Task?> pending )
    {
        while ( pending() is { IsCompleted: false } )
        {
            Dispatcher.UIThread.RunJobs();
            Thread.Sleep( 1 );
        }
    }

    /// <summary>Waits for work that has been started, and fails with it.</summary>
    private static void Await( Task? pending )
    {
        Wait( () => pending );
        pending?.GetAwaiter().GetResult();
    }

    private static void Settle( Avalonia.Controls.Window view )
    {
        Dispatcher.UIThread.RunJobs();
        view.UpdateLayout();
        Dispatcher.UIThread.RunJobs();
    }
}
