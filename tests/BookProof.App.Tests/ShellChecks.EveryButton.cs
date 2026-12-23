using System.Diagnostics;
using Avalonia.Automation;
using Microsoft.Extensions.DependencyInjection;
using Vipl.BookProof.Shell;

namespace Vipl.BookProof.App.Tests;

public sealed partial class ShellChecks
{
    /// <summary>Closes every dialog that a command opens until the window is idle.</summary>
    private static void Finish( StudioWindow studio, StreamWriter log )
    {
        var watch = Stopwatch.StartNew();
        for ( var idle = studio.WhenIdleAsync(); ; idle = studio.WhenIdleAsync() )
        {
            Dispatcher.UIThread.RunJobs();
            foreach ( var dialog in studio.OwnedWindows.Where( window => window is DialogViewWindow or StudioDialog ).ToArray() )
            {
                log.WriteLine( $"  dialog {dialog.Title}" );
                dialog.Close();
            }
            Dispatcher.UIThread.RunJobs();
            if ( idle.IsCompleted && !studio.OwnedWindows.Any( window => window is StudioDialog ) )
                return;
            if ( watch.Elapsed > UiWaitTimeout )
            {
                throw new TimeoutException( "Not idle; windows: " + string.Join( ", ", studio.OwnedWindows.Select( window => window.GetType().Name + " " + window.Title ) ) + "; status: " + studio.GlobalStatus.Text );
            }
            Thread.Sleep( 1 );
        }
    }

    // Exploration for #63: runs every command that the window offers in this state and writes what failed.
    [ AvaloniaTheory( DisplayName = "Explore every command" ) ]
    [ InlineData( "Empty" ), InlineData( "Demo" ), InlineData( "Review" ), InlineData( "Navigation" ), InlineData( "Edit" ) ]
    public void ExploreEveryCommand( string state )
    {
        if ( Environment.GetEnvironmentVariable( "BUTTONS_OUT" ) is not { } folder || !Environment.GetEnvironmentVariable( "BUTTONS_IN" )!.Split( ',' ).Contains( state ) )
            return;
        using var log = new StreamWriter( Path.Combine( folder, "command-" + state + ".txt" ) );
        log.AutoFlush = true;
        using var reports = new CommandFailureReports( TempDirectory );
        var studio = Open();
        var watch = Stopwatch.StartNew();
        string[] skipped = [ "exit", "window-close", "close-window", "interface-language" ];
        var commands = StudioCommandCatalog.Definitions.Select( definition => definition.Id ).Distinct( StringComparer.Ordinal ).ToArray();
        var ran = 0;
        foreach ( var id in commands )
        {
            if ( skipped.Contains( id ) || id.StartsWith( "language:", StringComparison.Ordinal ) || !studio.HandlesCommand( id ) || studio.CommandUnavailable( id ) is not null )
                continue;
            var before = reports.Items.Count;
            var from = watch.Elapsed;
            log.WriteLine( $"run {id}" );
            ran ++;
            try
            {
                _ = studio.ExecuteAsync( id );
                Finish( studio, log );
            }
            catch ( Exception error )
            {
                log.WriteLine( $"  FAILED {error.GetType().Name}: {error.Message}\n{string.Join( "\n", ( error.StackTrace ?? "" ).Split( '\n' ).Take( 7 ) )}" );
            }
            foreach ( var report in reports.Items.Skip( before ) )
            {
                log.WriteLine( $"  REPORTED {report.Origin}: {report.Error.GetType().Name}: {report.Error.Message}\n{string.Join( "\n", ( report.Error.StackTrace ?? "" ).Split( '\n' ).Take( 7 ) )}" );
            }
            if ( watch.Elapsed - from > TimeSpan.FromSeconds( 3 ) )
            {
                log.WriteLine( $"  slow {watch.Elapsed - from}" );
            }
            if ( state != "Empty" && studio.Session.Project.After is null )
            {
                log.WriteLine( "  the book is gone, opening it again" );
                Load( studio );
            }
        }
        log.WriteLine( $"{ran} of {commands.Length} commands in {watch.Elapsed}" );
        return;

        StudioWindow Open()
        {
            var window = OpenComposedStudio( services => services.AddSingleton<ICrashReports>( reports ) );
            Load( window );
            return window;
        }

        void Load( StudioWindow window )
        {
            switch ( state )
            {
                case "Review":
                    var ( original, revision ) = ReviewBooks();
                    Pump( window.LoadBookAsync( BookSide.Original, original ) );
                    Pump( window.LoadBookAsync( BookSide.Revision, revision ) );
                    Execute( window, "two-way" );
                    break;
                case "Navigation":
                    Pump( window.LoadBookAsync( BookSide.Revision, NavigationBook() ) );
                    break;
                case "Edit":
                    Pump( window.LoadBookAsync( BookSide.Revision, NavigationBook() ) );
                    Execute( window, "view-code" );
                    var editor = FocusRevisionCode( window );
                    editor.Select( editor.Text.IndexOf( "Second", StringComparison.Ordinal ), "Second".Length );
                    Dispatcher.UIThread.RunJobs();
                    break;
            }
        }
    }

    // Exploration for #63: presses every visible button of a workspace on every ribbon tab and writes what failed.
    [ AvaloniaTheory( DisplayName = "Explore every button" ) ]
    [ InlineData( WorkspaceKind.Edit ), InlineData( WorkspaceKind.Compare ), InlineData( WorkspaceKind.Reading ), InlineData( WorkspaceKind.Print ) ]
    [ InlineData( WorkspaceKind.Structure ), InlineData( WorkspaceKind.Review ), InlineData( WorkspaceKind.Publishing ), InlineData( WorkspaceKind.Styles ) ]
    [ InlineData( WorkspaceKind.References ), InlineData( WorkspaceKind.Accessibility ), InlineData( WorkspaceKind.Automation ), InlineData( WorkspaceKind.Designer ) ]
    public void ExploreEveryButton( WorkspaceKind kind )
    {
        if ( Environment.GetEnvironmentVariable( "BUTTONS_OUT" ) is not { } folder || !Environment.GetEnvironmentVariable( "BUTTONS_IN" )!.Split( ',' ).Contains( kind.ToString() ) )
            return;
        using var log = new StreamWriter( Path.Combine( folder, kind + ".txt" ) );
        log.AutoFlush = true;
        using var reports = new CommandFailureReports( TempDirectory );
        var studio = OpenComposedStudio( services => services.AddSingleton<ICrashReports>( reports ) );
        var ( original, revision ) = ReviewBooks();
        Pump( studio.LoadBookAsync( BookSide.Original, original ) );
        Pump( studio.LoadBookAsync( BookSide.Revision, revision ) );
        var open = WorkspaceRegistry.Definitions.Single( entry => entry.Kind == kind ).Command;
        Execute( studio, open );
        var pressed = new HashSet<string>( StringComparer.Ordinal );
        var watch = Stopwatch.StartNew();
        foreach ( var tab in ShownRibbonTabs( studio ) )
        {
            while ( watch.Elapsed < TimeSpan.FromMinutes( 6 ) )
            {
                if ( studio.State.ActiveWorkspace != kind || studio.Session.Project.After is null )
                {
                    Execute( studio, open );
                }
                if ( ShownRibbonTabs( studio ).Contains( tab ) )
                {
                    SelectRibbonPage( studio, tab );
                }
                Dispatcher.UIThread.RunJobs();
                var next = studio.GetVisualDescendants().OfType<Button>().Where( button => button.IsEffectivelyVisible && button.IsEffectivelyEnabled )
                    .Select( button => ( Button: button, Key: Key( button ) ) ).FirstOrDefault( entry => !pressed.Contains( entry.Key ) );
                if ( next.Button is null )
                    break;
                pressed.Add( next.Key );
                Press( next.Button, next.Key, tab );
            }
        }
        log.WriteLine( $"{pressed.Count} buttons in {watch.Elapsed}" );
        return;

        void Press( Button button, string key, StudioRibbonTab tab )
        {
            if ( button.Tag as string is "exit" or "window-close" or "close-window" || key.Contains( "WindowClose", StringComparison.Ordinal ) )
                return;
            var before = reports.Items.Count;
            var from = watch.Elapsed;
            log.WriteLine( $"press {tab} {key}" );
            try
            {
                button.RaiseEvent( new RoutedEventArgs( Button.ClickEvent ) );
                Dispatcher.UIThread.RunJobs();
                button.ContextMenu?.Close();
                button.Flyout?.Hide();
                Finish( studio, log );
            }
            catch ( Exception error )
            {
                log.WriteLine( $"  FAILED {error.GetType().Name}: {error.Message}\n{string.Join( "\n", ( error.StackTrace ?? "" ).Split( '\n' ).Take( 7 ) )}" );
            }
            foreach ( var report in reports.Items.Skip( before ) )
            {
                log.WriteLine( $"  REPORTED {report.Origin}: {report.Error.GetType().Name}: {report.Error.Message}\n{string.Join( "\n", ( report.Error.StackTrace ?? "" ).Split( '\n' ).Take( 7 ) )}" );
            }
            if ( watch.Elapsed - from > TimeSpan.FromSeconds( 3 ) )
            {
                log.WriteLine( $"  slow {watch.Elapsed - from}" );
            }
        }

        static string Key( Button button ) => string.Join( " ", button.GetType().Name, button.Name, button.Tag as string, AutomationProperties.GetName( button ), ( button.Content as TextBlock )?.Text ?? button.Content as string,
            button.GetVisualAncestors().OfType<Control>().Select( owner => owner.Name ).FirstOrDefault( name => name is not null ) );
    }
}
