using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Reflection;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using Vipl.BookProof.Catalog.TestFixtures;
using Vipl.BookProof.UI.Controls;
using Vipl.BookProof.UI.Diagnostics;
using Vipl.BookProof.UI.Dialogs;
using Vipl.BookProof.UI.Localization;
using Vipl.BookProof.UI.Themes;
using Xunit;

namespace Vipl.BookProof.UI.Tests;

// #677 and #649. The shared package owns the dialog, control, style and layout contracts.
public sealed class UiTests
{
    // #700, #443 (b32a8604) and 82602f03: the print inspector and draft history must agree on the platform command
    // key. An Alt chord or the other platform's modifier must never consume a history entry.
    [ Theory ]
    [ InlineData( false ) ]
    [ InlineData( true ) ]
    public void PlatformHistoryShortcuts( bool mac )
    {
        ShortcutConvention platform = new( mac );
        var command = mac ? KeyModifiers.Meta : KeyModifiers.Control;
        var other = mac ? KeyModifiers.Control : KeyModifiers.Meta;
        Assert.True( platform.IsHistoryKey( command, Key.Z, out var redo ) && !redo, $"Undo with {command}" );
        Assert.True( platform.IsHistoryKey( command | KeyModifiers.Shift, Key.Z, out redo ) && redo, $"Redo with {command} and Shift" );
        Assert.True( platform.IsHistoryKey( command, Key.Y, out redo ) && redo, $"Redo with {command} and Y" );
        Assert.False( platform.IsHistoryKey( other, Key.Z, out _ ), $"Ignore {other} in history" );
        Assert.False( platform.IsHistoryKey( command | KeyModifiers.Alt, Key.Y, out _ ), $"Ignore {command} with Alt in history" );
        Assert.False( platform.IsHistoryKey( command, Key.S, out _ ), $"Leave {command} and S to the router" );
    }

    // #495 (0339a6bd): work an event starts is observed; a failure before or after its first await reaches the owner's
    // report. Wait for the notification independently of the test runner synchronization context.
    [ Fact ]
    public async Task EventFailuresReachOwner()
    {
        List<Exception> reported = [];
        TaskCompletionSource notified = new( TaskCreationOptions.RunContinuationsAsynchronously );
        EventWork events = new( error =>
        {
            reported.Add( error );
            notified.TrySetResult();
        } );
        TaskCompletionSource gate = new();
        events.Start( async () =>
        {
            await gate.Task;
            throw new InvalidOperationException( "late" );
        } );
        var reportedBeforeTheAwaitCompleted = reported.Count;
        gate.SetResult();
        await notified.Task.WaitAsync( TimeSpan.FromSeconds( 10 ), TestContext.Current.CancellationToken );
        Assert.True( reportedBeforeTheAwaitCompleted == 0
            && reported is [ InvalidOperationException { Message: "late" } ], "Event work reports a failure after its first await to the owner" );
        events.Start( () => throw new InvalidOperationException( "early" ) );
        Assert.True( reported is [ _, InvalidOperationException { Message: "early" } ], "Event work reports a failure before its first await to the owner" );
    }

    // TD-87 (#640): a window's idle wait covers the work its event handlers start, so GUI tests need no hook per
    // handler. The wait stays pending while any started work runs, including work that failed or finished first.
    [ Fact ]
    public async Task EventWorkReportsIdle()
    {
        List<Exception> reported = [];
        EventWork events = new( reported.Add );
        Assert.True( events.WhenIdle().IsCompleted, "Event work without started work is idle" );
        TaskCompletionSource first = new( TaskCreationOptions.RunContinuationsAsynchronously );
        TaskCompletionSource second = new( TaskCreationOptions.RunContinuationsAsynchronously );
        events.Start( () => first.Task );
        events.Start( async () =>
        {
            await second.Task;
            throw new InvalidOperationException( "late" );
        } );
        var idle = events.WhenIdle();
        first.SetResult();
        await Task.Delay( 50, TestContext.Current.CancellationToken );
        Assert.False( idle.IsCompleted, "Event work is not idle while another started handler runs" );
        second.SetResult();
        await idle.WaitAsync( TimeSpan.FromSeconds( 10 ), TestContext.Current.CancellationToken );
        Assert.True( reported is [ InvalidOperationException { Message: "late" } ] && events.WhenIdle().IsCompleted,
            "Event work becomes idle once its last handler ends, after its failure is reported" );
    }

    // TD-30 (#529): each style class, marker and prefix is one distinct lowercase name, so two members never ask for the
    // same selector under different purposes. StudioPolicyTests checks the selectors and readers of each name.
    [ Fact ]
    public void DistinctStyleClasses()
    {
        List<string> names = [ .. ClassNames( typeof( StudioClasses ) ), .. ClassNames( typeof( StudioClasses.Markers ) ), .. ClassNames( typeof( StudioClasses.Prefixes ) ) ];
        Assert.True( names.Count > 0
            && names.Distinct( StringComparer.Ordinal ).Count() == names.Count
            && names.All( name => name.Length > 0
            && name.All( letter => letter is >= 'a' and <= 'z' or >= '0' and <= '9' or '-' ) ),
            "Every typed style class is one distinct selector name" );
    }

    // #649 and #521: a module that owns interface text translates every entry in both Serbian scripts with the same placeholders.
    [ Fact ]
    public async Task SerbianControlCatalogs()
    {
        await SerbianCatalogChecks.Verify( ControlsText.Resources );
    }

    // #667: the package uses the same isolated host as each feature view. The headless xUnit platform runs it now, because the checks of
    // the docked panes (#599, #467) share the process.
    [ AvaloniaFact ]
    public async Task StandaloneControlsAndDialogLifecycle()
    {
        Application.Current!.Styles.AddRange( [ new StudioPalette(), new StudioMetrics() ] );
        // #655 and #649. The annotation swatches use two rows in a ribbon column without importing the ribbon renderer.
        var top = StudioControls.Row();
        var bottom = StudioControls.Row();
        var swatches = StudioControls.Column( top, bottom );
        Assert.True( swatches.Classes.Contains( StudioClasses.RibbonStack )
            && swatches.Children.SequenceEqual( [ top, bottom ] ), "Annotation rows retain their order and ribbon spacing" );
        // #649, #709. The UI package supplies the palette and shared touch metrics. Shell checks the document rows.
        Assert.True( StudioThemes.IsDark( StudioThemes.Graphite )
            && !StudioThemes.IsDark( StudioThemes.WarmLight )
            && StudioLayout.Replacements( "TouchMetrics" ).Any(),
            "The shared package supplies Studio themes and touch metrics without the application" );
        // 7230f37a: geometry comes from the Studio.Layout resources; a missing or negative metric is refused with its full
        // resource name in the interface language instead of a silent default, and a host's own value precedes the application's.
        Application.Current.Resources[ "Studio.Layout.Test.Width" ] = 320d;
        Application.Current.Resources[ "Studio.Layout.Test.Columns" ] = "2*,Auto,*";
        Application.Current.Resources[ "Studio.Layout.Test.Negative" ] = - 1d;
        Border host = new()
        {
            Resources =
            {
                [ "Studio.Layout.Test.Width" ] = 480d
            }
        };
        Assert.True( StudioLayout.Number( "Test.Width" ) is 320d
            && StudioLayout.Number( "Test.Width", host ) is 480d
            && StudioLayout.Columns( "Test.Columns" ).Count == 3, "Layout metrics read the application's resources and prefer the host's own value" );
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo( "sr-Latn" );
        Assert.True( Refusal( () => StudioLayout.Number( "Test.Missing" ) ) is { } missing
            && missing.Contains( "Studio.Layout.Test.Missing", StringComparison.Ordinal )
            && missing == string.Format( CultureInfo.CurrentCulture, ControlsText.Resources.GetString( "InvalidLayoutMetric", CultureInfo.GetCultureInfo( "sr-Latn" ) )!, "Studio.Layout.Test.Missing" )
            && Refusal( () => StudioLayout.Number( "Test.Negative" ) )?.Contains( "Studio.Layout.Test.Negative", StringComparison.Ordinal ) == true,
            "A missing or negative layout metric is refused with its resource name in the interface language" );
        // e167bdda and e5c643a0: every dialog shares one shell whose controls are found by their registered names, with
        // Cancel before the primary action. #677: a module owns the content of its dialogs as a view, which runs without a
        // window of its own (the single-view heads of #572 have none); the host closes its window when the view asks.
        ProbeView view = new();
        List<object?> closed = [];
        view.CloseRequested += closed.Add;
        var buttons = view.Shell.Children.OfType<WrapPanel>().Single( panel => panel.Classes.Contains( StudioClasses.DialogShellActions ) ).Children.OfType<Button>().ToList();
        Assert.True( view is { Title: "Probe", SizeToContent: SizeToContent.Height, CanResize: true }
            && view.FindControl<TextBox>( "ProbeName" ) is { Text: "first" }
            && buttons is [ { IsCancel: true, Content: "Otkaži" }, { IsDefault: true, Content: "Apply" } ]
            && buttons[ 1 ].Classes.Contains( StudioClasses.Primary ),
            "A dialog view registers its fields by name and orders Cancel before the primary action in Serbian" );
        // #709 and WCAG 2.2, 1.3.1 and 4.1.3: a screen reader finds the title as a heading and speaks a message that changes while the focus stays in a field.
        var probed = view.Shell.GetLogicalDescendants().OfType<TextBlock>().Single( text => text.Text == "Probe" );
        var message = new DialogForms( NoClose, view.Names ).Register( "ProbeMessage", StudioControls.WrappedText( "" ) );
        Assert.True( AutomationProperties.GetHeadingLevel( probed ) == 1 && AutomationProperties.GetHeadingLevel( StudioControls.Heading( "Part" ) ) == 2 && AutomationProperties.GetHeadingLevel( message ) == 0 );
        Assert.True( AutomationProperties.GetLiveSetting( message ) == AutomationLiveSetting.Polite && AutomationProperties.GetLiveSetting( probed ) == AutomationLiveSetting.Off );
        buttons[ 1 ].RaiseEvent( new RoutedEventArgs( Button.ClickEvent ) );
        Assert.True( closed is [ "first" ], "The primary action asks the host to close the dialog with its result" );
        buttons[ 0 ].RaiseEvent( new RoutedEventArgs( Button.ClickEvent ) );
        Assert.True( closed is [ "first", null ], "Cancel asks the host to close the dialog without a result" );
        // The window that shows a view builds its own parts on the view's names, so the window and the view find the same controls.
        DialogForms hostParts = new( NoClose, view.Names );
        var hostAction = hostParts.ActionButton( "HostAction", "Run", NoAction );
        Assert.True( ReferenceEquals( hostParts.Names.Find( "ProbeName" ), view.FindControl<TextBox>( "ProbeName" ) )
            && ReferenceEquals( view.Names.Find( "HostAction" ), hostAction ), "A host that adopts a view's names finds the view's controls and registers into the same scope" );
        // #495 (0339a6bd): a view has no status line, so a failure of its event work goes to the report its host supplies.
        List<Exception> hostReports = [];
        view.FailureReport = hostReports.Add;
        view.Fail( new InvalidOperationException( "view" ) );
        Assert.True( hostReports is [ InvalidOperationException { Message: "view" } ], "A dialog view passes the failure of its event work to its host" );
        // #484 (4303454a): a dialog that owns background work releases it when its window closes; the host disposes the view then.
        // #649 (build 1396): cleanup must also work through the base reference kept by the host and run before
        // closing callbacks. The host can dispose the view again after the window's close handler.
        DialogView hosted = view;
        var releasedAtClose = 0;
        await using var closing = view.ClosedToken.Register( () => releasedAtClose = view.Released );
        hosted.Dispose();
        Assert.True( view.Released == 1, "Disposing a dialog view releases the work it owns" );
        Assert.True( releasedAtClose == 1, "Closing callbacks observe the released operation" );
        hosted.Dispose();
        Assert.True( view.Released == 1, "Closing the host again does not release the operation twice" );
    }

    private static void NoClose( object? result )
    {
    }

    private static void NoAction()
    {
    }

    private static string? Refusal( Action read )
    {
        try
        {
            read();
            return null;
        }
        catch ( InvalidDataException refusal )
        {
            return refusal.Message;
        }
    }

    private static IEnumerable<string> ClassNames( [ DynamicallyAccessedMembers( DynamicallyAccessedMemberTypes.PublicFields ) ] Type owner ) => owner.GetFields( BindingFlags.Public | BindingFlags.Static ).Where( field => field is { IsLiteral: true }
        && field.FieldType == typeof( string ) ).Select( field => ( string ) field.GetRawConstantValue()! );
}

/// <summary>A dialog built only from the shared parts: one named field in the scrolling shell, and work to release.</summary>
internal sealed class ProbeView : OperationDialogView<ProbeOperation>
{
    public ProbeView()
    {
        Title = "Probe";
        SizeToContent = SizeToContent.Height;
        CanResize = true;
        var name = Forms.TextField( "ProbeName", "first", "Name" );
        Content = Shell = Forms.ScrollingForm( [ DialogForms.DialogTitle( "Probe" ) ], Forms.PrimaryButton( "Apply", () => name.Text ), DialogForms.FormFields( name ) );
    }

    public DockPanel Shell { get; }

    public int Released => Operation.Released;

    public CancellationToken ClosedToken => Closing;

    public void Fail( Exception failure ) => Events.Start( () => Task.FromException( failure ) );
}

internal sealed class ProbeOperation : IDisposable
{
    public int Released { get; private set; }

    public void Dispose() => Released ++;
}
