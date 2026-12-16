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
using Vipl.BookProof.Core;
using Vipl.BookProof.PdfEvidence;
using Vipl.BookProof.PrintModel;
using Vipl.BookProof.PrintSetup;
using Vipl.BookProof.Shell.Localization;
using Vipl.BookProof.UI.Dialogs;
using Vipl.BookProof.UI.Localization;
using BookProofApp = Vipl.BookProof.App.App;

namespace Vipl.BookProof.SingleView.Tests;

// Issue #399: the single-view build that the browser, Android and iOS heads run fills each form factor with the
// workspace, opens the demo book and shows its dialogs inside the view; these checks keep that host working.
internal sealed partial class SingleViewSuite( string? output )
{
    // Issue #573: tablets and phones are touch screens; the desktop browser has a mouse and keeps the desktop layout.
    private static readonly ( string Name, int Width, int Height, bool Touch )[] FormFactors =
    [
        ( "tablet-landscape", 1280, 800, true ),
        ( "tablet-portrait", 800, 1280, true ),
        ( "phone-portrait", 390, 844, true ),
        ( "phone-landscape", 844, 390, true ),
        ( "browser-desktop", 1440, 900, false )
    ];

    private int _passed, _failed;

    internal int Run()
    {
        // #522, #667 and build 1163: single-view heads ship the PeachPDF notices in the app without loading the desktop Print module.
        Test( "Single-view reads both PeachPDF notices from its own resources",
            () =>
        {
            Check( BundledAssets.License( "PEACHPDF-LICENSE.txt" ).Contains( "Justin Haygood", StringComparison.Ordinal ),
                "The bundled PeachPDF license is missing its copyright holder" );
            Check( BundledAssets.License( "PEACHPDF-THIRD-PARTY-LICENSES.md" ).Contains( "Hyphenation patterns", StringComparison.Ordinal ),
                "The bundled PeachPDF notices are missing the hyphenation patterns" );
        } );

        var report = output is null ? null : new GuiCaptureReport( output );
        foreach ( var ( name, width, height, touch ) in FormFactors )
        {
            Test( "The workspace fills a " + name + " view and opens the demo book",
                () =>
            {
                var ( view, host, studio ) = Open( width, height, touch );
                Check( ReferenceEquals( host.Workspace, studio ), "The workspace window is not the view's workspace" );
                var shown = studio.GetTransformedBounds()!.Value;
                var onScreen = shown.Bounds.TransformToAABB( shown.Transform );
                Check( Math.Abs( onScreen.Width - width ) < 1 && Math.Abs( onScreen.Height - height ) < 1 && onScreen.Position == default,
                    "The workspace covers " + onScreen + " of a " + width + "x" + height + " view" );
                Check( studio.Bounds.Width >= studio.MinWidth, "The workspace is laid out below its minimum width" );
                Check( studio.Session.Project.After is not null, "The demo book did not open" );
                // #647 and #441 extend the reduced edition checks to both pages in a single package.
                CheckWorkspacePage( studio, StudioRibbonTab.Reading, "reading" );
                Check( studio.Ribbon.Items.OfType<TabItem>().Count( item => Equals( item.Tag, StudioRibbonTab.Annotations ) ) ==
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
            } );
        }

        Test( "A dialog opens inside the view above a scrim, stays within its bounds and returns its result",
            () =>
        {
            var ( view, host, studio ) = Open( 800, 1280 );
            var dialog = new Vipl.BookProof.App.Window
            {
                Title = "Fixture",
                Width = 2000,
                Height = 300,
                Content = new TextBlock
                {
                    Text = "In-app dialog"
                }
            };
            var answer = dialog.ShowDialog<string>( studio );
            Settle( view );
            Check( dialog.IsOpen && dialog.IsModal && host.GetVisualDescendants().Contains( dialog ), "The dialog is not shown inside the view" );
            Check( dialog.Bounds.Width <= 800 && dialog.TranslatePoint( default, host ) is { X: >= 0, Y: >= 0 }, "The dialog leaves the view: " + dialog.Bounds );
            Check( studio.IsEffectivelyVisible && host.Workspace == studio, "Opening a dialog replaced the workspace" );
            var cancelled = false;
            void Refuse( object? sender, Vipl.BookProof.App.WindowClosingEventArgs e ) => e.Cancel = cancelled = true;
            dialog.Closing += Refuse;
            dialog.Close( "ignored" );
            Check( cancelled && dialog.IsOpen && !answer.IsCompleted, "A cancelled close removed the dialog" );
            dialog.Closing -= Refuse;
            report?.Add( view, "single-view-dialog", "single-view", "light" );
            dialog.Close( "accepted" );
            Settle( view );
            Check( !dialog.IsOpen && !host.GetVisualDescendants().Contains( dialog ), "The closed dialog is still in the view" );
            Check( answer.IsCompleted && answer.Result == "accepted", "The dialog result was lost" );
            view.Close();
        } );

        // Issue #610 (single-view build regression from the explicit online dictionary lookup of #440): on the browser,
        // Android and iOS heads the shared StudioWindow is a view inside the host's top level, not a TopLevel itself, so the
        // explicit "open online" action must reach the host's launcher through the asking view, and a launcher that cannot
        // open the address is reported as false rather than failing the lookup.
        Test( "An explicitly opened external link reaches the launcher of the view's host top level",
            () =>
        {
            var ( view, _, studio ) = Open( 800, 1280 );
            Check( studio.ExternalLinks is ExternalLinks, "The single view does not open links with the production opener" );
            Check( ReferenceEquals( TopLevel.GetTopLevel( studio ), view ), "The workspace does not resolve the view's top level" );
            var address = new Uri( "https://example.org/" );
            var opened = studio.ExternalLinks.OpenAsync( studio, address );
            Wait( () => opened );
            var launched = view.Launcher.LaunchUriAsync( address );
            Wait( () => launched );
            Check( opened.Result == launched.Result, "The link did not take the host launcher's answer: " + opened.Result );
            view.Close();
        } );

        // Issue #572, criteria 1 and 3: the demo opens with its scan on every single-view head, and the scan's text layer
        // is read there. The browser smoke test (tests/browser/scan-workflow.mjs) checks the same inside a browser tab.
        Test( "The demo opens with its scan, whose text layer the single view reads",
            () =>
        {
            var ( view, _, studio ) = Open( 1440, 900 );
            var scan = studio.Session.Project.PdfContent;
            Check( !scan.IsDefault && studio.Session.Project.PdfName == "source.pdf", "The demo opened without its scan" );
            Wait( () => studio.PdfTextTask );
            var text = PdfTextReader.Read( scan, CancellationToken.None );
            Check( text.Pages is [ _, _, var last ] && last.Contains( "Numbers matter", StringComparison.Ordinal ),
                "The demo scan's text layer was not read: " + string.Join( " | ", text.Pages ) );
            view.Close();
        } );

        // Issue #572, criterion 1: replacing a scan while the project has unsaved changes asks through a confirmation
        // dialog that names itself in its constructor. The single-view window joined the view, and was styled, before that
        // constructor ran, so Avalonia refused the name and the browser reported an unexpected error instead of asking.
        Test( "A dialog that names itself in its constructor opens in the view and returns its choice",
            () =>
        {
            var ( view, host, studio ) = Open( 1440, 900 );
            var answer = studio.Choices.ReplacePdfAsync( studio );
            Settle( view );
            // #649: the same modal host now displays the shared confirmation view.
            var dialog = host.GetVisualDescendants().OfType<DialogViewWindow>().SingleOrDefault( window => window.Content is ConfirmationDialog );
            Check( dialog is { Name: "StudioReplacePdfDialog", IsOpen: true, IsModal: true }, "The replace-scan confirmation did not open in the view" );
            dialog!.Close( ConfirmationChoice.Replace );
            Settle( view );
            Check( answer.IsCompleted && answer.Result == ConfirmationChoice.Replace, "The confirmation lost its choice" );
            view.Close();
        } );

        RunTouchChecks();
        report?.Save();
        Console.WriteLine( _passed + " single-view checks passed; " + _failed + " failed." );
        return _failed == 0 ? 0 : 1;
    }

    // #647 and #600. Extend the real single-view startup exercised by #399 and 20b46c77.
    // An omitted workspace has neither a hidden page nor a binary, and its command still explains the absence.
    private static void CheckWorkspacePage( StudioWindow studio, StudioRibbonTab tab, string name )
    {
        var included = FullStudioModules.Modules.Any( module => module.Descriptor.Id.Value == "workspace." + name );
        var binary = Path.Combine( AppContext.BaseDirectory, $"BookProof.Workspaces.{tab}.dll" );
        Check( File.Exists( binary ) == included, $"The {tab} package does not match the edition" );
        var pages = studio.Ribbon.Items.OfType<TabItem>().Count( item => Equals( item.Tag, tab ) );
        Check( pages == ( included ? 1 : 0 ), $"The {tab} page does not match the edition" );
        Check( studio.CommandUnavailable( "workspace-" + name ) == ( included ? null : ShellText.WorkspaceNotIncluded ),
            $"The {tab} command does not match the edition" );
    }

    // #647, #399 and #470 (8f88023e, 7aa8e154). These pages are shared across workspaces.
    // Removing Review, Accessibility or Structure must not remove or duplicate the tools of another workspace.
    private static void CheckSharedPages( StudioWindow studio )
    {
        StudioRibbonTab[] shared = [ StudioRibbonTab.References, StudioRibbonTab.Epub, StudioRibbonTab.Proofing, StudioRibbonTab.Validation, StudioRibbonTab.View ];
        var registeredOrder = studio.Ribbon.Items.OfType<TabItem>().Select( page => page.Tag ).OfType<StudioRibbonTab>().Where( shared.Contains );
        Check( registeredOrder.SequenceEqual( shared ), "The shared ribbon pages changed identity, order or count" );
        foreach ( var name in new[] { "Review", "Accessibility", "Structure" } )
        {
            var id = name.ToLowerInvariant();
            var installed = FullStudioModules.Modules.Any( module => module.Descriptor.Id.Value == "workspace." + id );
            var binary = Path.Combine( AppContext.BaseDirectory, $"BookProof.Workspaces.{name}.dll" );
            Check( File.Exists( binary ) == installed, $"The {name} binary does not match the edition" );
            Check( studio.CommandUnavailable( "workspace-" + id ) == ( installed ? null : ShellText.WorkspaceNotIncluded ),
                $"The {name} command does not match the installed workspace" );
        }
    }

    // #647 extends #399. Print has five page identities, all different from the package name.
    private static void CheckPrintPages( StudioWindow studio )
    {
        // #700 and #647 (c9572e57): both single-view editions keep the inspector and its catalog without PeachPDF.
        Check( FullStudioModules.Modules.OfType<PrintSetupModule>().Count() == 1, "The shared print setup module is missing or duplicated" );
        Check( !File.Exists( Path.Combine( AppContext.BaseDirectory, "BookProof.Print.dll" ) ), "The single-view host ships the desktop print engine" );
        Check( studio.PrintSettings.Profile.Name.Length > 0, "The inspector cannot open without a print engine" );
        var included = FullStudioModules.Modules.Any( module => module.Descriptor.Id.Value == "workspace.print" );
        var binary = Path.Combine( AppContext.BaseDirectory, "BookProof.Workspaces.Print.dll" );
        Check( File.Exists( binary ) == included, "The Print workspace binary does not match the edition" );
        StudioRibbonTab[] tabs = [ StudioRibbonTab.PageLayout, StudioRibbonTab.Typesetting, StudioRibbonTab.Preparation, StudioRibbonTab.BookMatter, StudioRibbonTab.PrintOutput ];
        var registered = studio.Ribbon.Items.OfType<TabItem>().Select( page => page.Tag ).OfType<StudioRibbonTab>().Where( tabs.Contains );
        Check( registered.SequenceEqual( included ? tabs : [] ), "The Print tabs do not match the edition" );
        Check( studio.CommandUnavailable( "workspace-print" ) == ( included ? null : ShellText.WorkspaceNotIncluded ),
            "The Print workspace command does not match the edition" );
    }

    // #653: an edition compiled with Dictionary Lookup omitted still opens the book in Reading and Edit. Its module
    // binary, resources, command handler, catalog entry and UI placements must all be absent.
    internal int RunWithoutLexicon()
    {
        Test( "The edition without Lexicon opens the demo in Edit and Reading without Dictionary Lookup",
            () =>
        {
            const string lookup = "dictionary-lookup";
            Check( !File.Exists( Path.Combine( AppContext.BaseDirectory, "BookProof.Lexicon.dll" ) ), "The edition ships the Lexicon binary" );
            // #653: neither a leftover Studio catalog nor a satellite of the omitted package may ship.
            Check( !typeof( StudioWindow ).Assembly.GetManifestResourceNames().Any( name => name.EndsWith( ".DictionaryUiText.resources", StringComparison.Ordinal ) ),
                "The edition embeds the dictionary UI catalog" );
            Check( !Directory.EnumerateFiles( AppContext.BaseDirectory, "BookProof.Lexicon.resources.dll", SearchOption.AllDirectories ).Any(),
                "The edition ships dictionary translations" );
            var ( view, _, studio ) = Open( 1440, 900 );
            try
            {
                var revision = studio.Session.Project.After;
                Check( revision is not null, "The demo book did not open" );
                foreach ( var ( command, workspace ) in new[]
                {
                    ( "workspace-edit", WorkspaceKind.Edit ), ( "workspace-reading", WorkspaceKind.Reading )
                } )
                {
                    var activation = studio.ExecuteAsync( command );
                    Wait( () => activation );
                    activation.GetAwaiter().GetResult();
                    Settle( view );
                    Check( studio.State.ActiveWorkspace == workspace && ReferenceEquals( studio.Session.Project.After, revision ),
                        "The book did not stay open in " + workspace );
                    Check( studio.ContentCommands.All( handler => handler.Id != lookup ) && !studio.Commands.ContainsKey( lookup ) &&
                        studio.SearchCommandsFor( lookup ).All( result => result.Id != lookup ),
                        "Dictionary Lookup was exposed in " + workspace );
                }

                // #647 and #653. The Reading page must retain its other five groups in order
                // without an empty dictionary group taking space when no provider is installed.
                var reading = studio.Ribbon.Items.OfType<TabItem>().Single( item => Equals( item.Tag, StudioRibbonTab.Reading ) );
                var strip = ( RibbonStrip ) reading.Content!;
                var captions = strip.Children.OfType<RibbonGroup>().Select( AutomationProperties.GetName );
                Check( captions.SequenceEqual( [ ReadingText.RibbonNavigation, ReadingText.RibbonChapters, ControlsText.Typography, ReadingText.RibbonFlow, ReadingText.RibbonSourcePages ] ),
                    "The edition without Lexicon did not retain exactly the five Reading groups" );
            }
            finally
            {
                view.Close();
            }
        } );
        return _failed == 0 ? 0 : 1;
    }

    // #662 and #683. Export belongs to the file host and works independently of the readiness dashboard.
    internal int RunWithoutPublishing()
    {
        Test( "The edition without Publishing keeps the revision and export command", () =>
        {
            foreach ( var name in new[] { "BookProof.Publishing.dll", "BookProof.Publishing.resources.dll", "BookProof.Workspaces.Publishing.dll" } )
            {
                Check( !Directory.EnumerateFiles( AppContext.BaseDirectory, name, SearchOption.AllDirectories ).Any(), name );
            }
            var ( view, _, studio ) = Open( 1440, 900 );
            try
            {
                Check( studio.Session.Project.After is not null && studio.HandlesCommand( "export" ), "The revision lost EPUB export" );
                Check( studio.CommandUnavailable( "workspace-publishing" ) == ShellText.WorkspaceNotIncluded, "The workspace is still available" );
                Check( !studio.HandlesCommand( "publication-readiness" ) && !studio.Commands.ContainsKey( "publication-readiness" ),
                    "The omitted readiness dialog still has a command" );
                // #647. Saved aliases for missing panels return a localized refusal and stay out of the palette.
                Check( studio.CommandUnavailable( "panel-publication" ) == UiText.PanelNotInstalled &&
                    studio.SearchCommandsFor( "panel-publication" ).All( result => result.Id != "panel-publication" ),
                    "The omitted dashboard still has a usable panel toggle" );
            }
            finally
            {
                view.Close();
            }
        } );
        return _failed == 0 ? 0 : 1;
    }

    private static ( Avalonia.Controls.Window View, SingleViewHost Host, StudioWindow Studio ) Open( int width, int height, bool touch = false )
    {
        // The same entry point the browser, Android and iOS heads use.
        BookProofApp.StartupArguments = [ "--demo" ];
        var host = BookProofApp.CreateSingleView();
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
        Wait( () => studio.PreviewUpdateTask );
        Settle( view );
        return ( view, host, studio );
    }

    private static void Wait( Func<Task?> pending )
    {
        while ( pending() is { IsCompleted: false } )
        {
            Dispatcher.UIThread.RunJobs();
            Thread.Sleep( 1 );
        }
    }

    private static void Settle( Avalonia.Controls.Window view )
    {
        Dispatcher.UIThread.RunJobs();
        view.UpdateLayout();
        Dispatcher.UIThread.RunJobs();
    }

    private static void Check( bool condition, string message )
    {
        if ( !condition )
        {
            throw new InvalidOperationException( message );
        }
    }

    private void Test( string name, Action body )
    {
        try
        {
            body();
            _passed ++;
            Console.WriteLine( "PASS " + name );
        }
        catch ( Exception error )
        {
            _failed ++;
            Console.WriteLine( "FAIL " + name + ": " + error );
        }
    }
}
