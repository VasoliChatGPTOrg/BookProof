using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Reflection;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Vipl.BookProof.Catalog.TestFixtures;
using Vipl.BookProof.UI.Controls;
using Vipl.BookProof.UI.Diagnostics;
using Vipl.BookProof.UI.Dialogs;
using Vipl.BookProof.UI.Localization;
using Vipl.BookProof.UI.Themes;
using Vipl.BookProof.View.TestFixtures;

// #677 and #649: the shared UI package owns the dialog base, the common controls, the typed style classes, the layout
// metrics and their interface text, so it carries the checks of that contract instead of the application's GUI suite.
var failures = 0;

// #700, #443 (b32a8604) and 82602f03: the print inspector and draft history must agree on the platform command
// key. An Alt chord or the other platform's modifier must never consume a history entry.
foreach ( var mac in new[] { false, true } )
{
    ShortcutConvention platform = new( mac );
    var command = mac ? KeyModifiers.Meta : KeyModifiers.Control;
    var other = mac ? KeyModifiers.Control : KeyModifiers.Meta;
    Check( $"Undo with {command}", platform.IsHistoryKey( command, Key.Z, out var redo ) && !redo );
    Check( $"Redo with {command} and Shift", platform.IsHistoryKey( command | KeyModifiers.Shift, Key.Z, out redo ) && redo );
    Check( $"Redo with {command} and Y", platform.IsHistoryKey( command, Key.Y, out redo ) && redo );
    Check( $"Ignore {other} in history", !platform.IsHistoryKey( other, Key.Z, out _ ) );
    Check( $"Ignore {command} with Alt in history", !platform.IsHistoryKey( command | KeyModifiers.Alt, Key.Y, out _ ) );
    Check( $"Leave {command} and S to the router", !platform.IsHistoryKey( command, Key.S, out _ ) );
}

// #495 (0339a6bd): work an event starts is observed; a failure before or after its first await reaches the owner's
// report instead of the dispatcher. This runs before the platform starts, so the continuation resumes on this thread.
List<Exception> reported = [];

EventWork events = new( reported.Add );

TaskCompletionSource gate = new();

events.Start( async () =>
{
    await gate.Task;
    throw new InvalidOperationException( "late" );
} );

var reportedBeforeTheAwaitCompleted = reported.Count;

gate.SetResult();

Check( "Event work reports a failure after its first await to the owner",
    reportedBeforeTheAwaitCompleted == 0 && reported is [ InvalidOperationException { Message: "late" } ] );

events.Start( () => throw new InvalidOperationException( "early" ) );

Check( "Event work reports a failure before its first await to the owner", reported is [ _, InvalidOperationException { Message: "early" } ] );

// TD-30 (#529): each style class, marker and prefix is one distinct lowercase name, so two members never ask for the
// same selector under different purposes. tests/ci/test_architecture.py checks the selectors and readers of each name.
List<string> names =
[
    .. ClassNames( typeof( StudioClasses ) ),
    .. ClassNames( typeof( StudioClasses.Markers ) ),
    .. ClassNames( typeof( StudioClasses.Prefixes ) )
];

Check( "Every typed style class is one distinct selector name",
    names.Count > 0 && names.Distinct( StringComparer.Ordinal ).Count() == names.Count &&
    names.All( name => name.Length > 0 && name.All( letter => letter is >= 'a' and <= 'z' or >= '0' and <= '9' or '-' ) ) );

// #649 and #521: a module that owns interface text translates every entry in both Serbian scripts with the same placeholders.
await SerbianCatalogChecks.Verify( ControlsText.Resources );

Console.WriteLine( "PASS The shared controls translate every interface template in both Serbian scripts" );

// #667: the package uses the same isolated host as each feature view.
ViewTestHost.Start( () => new StudioPalette(), () => new StudioMetrics() );

// #655 and #649. The annotation swatches use two rows in a ribbon column without importing the ribbon renderer.
var top = StudioControls.Row();

var bottom = StudioControls.Row();

var swatches = StudioControls.Column( top, bottom );

Check( "Annotation rows retain their order and ribbon spacing", swatches.Classes.Contains( StudioClasses.RibbonStack ) &&
    swatches.Children.SequenceEqual( [ top, bottom ] ) );

// #649: loading the packaged UI alone provides palette variants, the source header and touch layout contracts.
Check( "The shared package supplies Studio themes and source layout without the application",
    StudioThemes.IsDark( StudioThemes.Graphite ) && !StudioThemes.IsDark( StudioThemes.WarmLight ) &&
    StudioLayout.Columns( "SourcePane.HeaderColumns" ).Count == 3 &&
    StudioLayout.Metric<ResourceDictionary>( "TouchMetrics" ).Count > 0 );

// 7230f37a: geometry comes from the Studio.Layout resources; a missing or negative metric is refused with its full
// resource name in the interface language instead of a silent default, and a host's own value precedes the application's.
Application.Current!.Resources[ "Studio.Layout.Test.Width" ] = 320d;

Application.Current.Resources[ "Studio.Layout.Test.Columns" ] = "2*,Auto,*";

Application.Current.Resources[ "Studio.Layout.Test.Negative" ] = - 1d;

Border host = new()
{
    Resources =
    {
        [ "Studio.Layout.Test.Width" ] = 480d
    }
};

Check( "Layout metrics read the application's resources and prefer the host's own value",
    StudioLayout.Number( "Test.Width" ) is 320d && StudioLayout.Number( "Test.Width", host ) is 480d && StudioLayout.Columns( "Test.Columns" ).Count == 3 );

CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo( "sr-Latn" );

Check( "A missing or negative layout metric is refused with its resource name in the interface language",
    Refusal( () => StudioLayout.Number( "Test.Missing" ) ) is { } missing && missing.Contains( "Studio.Layout.Test.Missing", StringComparison.Ordinal ) &&
    missing == string.Format( CultureInfo.CurrentCulture, ControlsText.Resources.GetString( "InvalidLayoutMetric", CultureInfo.GetCultureInfo( "sr-Latn" ) )!, "Studio.Layout.Test.Missing" ) &&
    Refusal( () => StudioLayout.Number( "Test.Negative" ) )?.Contains( "Studio.Layout.Test.Negative", StringComparison.Ordinal ) == true );

// e167bdda and e5c643a0: every dialog shares one shell whose controls are found by their registered names, with
// Cancel before the primary action. #677: a module owns the content of its dialogs as a view, which runs without a
// window of its own (the single-view heads of #572 have none); the host closes its window when the view asks.
ProbeView view = new();

List<object?> closed = [];

view.CloseRequested += closed.Add;

var buttons = view.Shell.Children.OfType<StackPanel>().Single( panel => panel.Classes.Contains( StudioClasses.DialogShellActions ) ).Children.OfType<Button>().ToList();

Check( "A dialog view registers its fields by name and orders Cancel before the primary action in Serbian",
    view is { Title: "Probe", SizeToContent: SizeToContent.Height } && view.FindControl<TextBox>( "ProbeName" ) is { Text: "first" } &&
    buttons is [ { IsCancel: true, Content: "Otkaži" }, { IsDefault: true, Content: "Apply" } ] && buttons[ 1 ].Classes.Contains( StudioClasses.Primary ) );

buttons[ 1 ].RaiseEvent( new RoutedEventArgs( Button.ClickEvent ) );

Check( "The primary action asks the host to close the dialog with its result", closed is [ "first" ] );

buttons[ 0 ].RaiseEvent( new RoutedEventArgs( Button.ClickEvent ) );

Check( "Cancel asks the host to close the dialog without a result", closed is [ "first", null ] );

// The window that shows a view builds its own parts on the view's names, so the window and the view find the same controls.
DialogForms hostParts = new( NoClose, view.Names );

var hostAction = hostParts.ActionButton( "HostAction", "Run", NoAction );

Check( "A host that adopts a view's names finds the view's controls and registers into the same scope",
    ReferenceEquals( hostParts.Names.Find( "ProbeName" ), view.FindControl<TextBox>( "ProbeName" ) ) && ReferenceEquals( view.Names.Find( "HostAction" ), hostAction ) );

// #495 (0339a6bd): a view has no status line, so a failure of its event work goes to the report its host supplies.
List<Exception> hostReports = [];

view.FailureReport = hostReports.Add;

view.Fail( new InvalidOperationException( "view" ) );

Check( "A dialog view passes the failure of its event work to its host", hostReports is [ InvalidOperationException { Message: "view" } ] );

// #484 (4303454a): a dialog that owns background work releases it when its window closes; the host disposes the view then.
// #649 (build 1396): cleanup must also work through the base reference kept by the host and run before
// closing callbacks. The host can dispose the view again after the window's close handler.
DialogView hosted = view;

var releasedAtClose = 0;

await using var closing = view.ClosedToken.Register( () => releasedAtClose = view.Released );

hosted.Dispose();

Check( "Disposing a dialog view releases the work it owns", view.Released == 1 );

Check( "Closing callbacks observe the released operation", releasedAtClose == 1 );

hosted.Dispose();

Check( "Closing the host again does not release the operation twice", view.Released == 1 );

return failures == 0 ? 0 : 1;

void Check( string name, bool passed )
{
    Console.WriteLine( ( passed ? "PASS " : "FAIL " ) + name );
    if ( !passed )
    {
        failures ++;
    }
}

static void NoClose( object? result )
{
}

static void NoAction()
{
}

static string? Refusal( Action read )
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

static IEnumerable<string> ClassNames( [ DynamicallyAccessedMembers( DynamicallyAccessedMemberTypes.PublicFields ) ] Type owner ) => owner
    .GetFields( BindingFlags.Public | BindingFlags.Static )
    .Where( field => field is { IsLiteral: true } && field.FieldType == typeof( string ) )
    .Select( field => ( string ) field.GetRawConstantValue()! );

/// <summary>A dialog built only from the shared parts: one named field in the scrolling shell, and work to release.</summary>
internal sealed class ProbeView : OperationDialogView<ProbeOperation>
{
    public ProbeView()
    {
        Title = "Probe";
        SizeToContent = SizeToContent.Height;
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
