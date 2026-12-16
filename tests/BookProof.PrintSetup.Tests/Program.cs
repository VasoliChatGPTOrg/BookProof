using System.Collections.Immutable;
using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Interactivity;
using Microsoft.Extensions.DependencyInjection;
using Vipl.BookProof.Catalog.TestFixtures;
using Vipl.BookProof.Core;
using Vipl.BookProof.Modules;
using Vipl.BookProof.Preferences;
using Vipl.BookProof.PrintModel;
using Vipl.BookProof.PrintSetup;
using Vipl.BookProof.PrintSetup.Localization;
using Vipl.BookProof.UI.Controls;

// #700 and #521: both hosts can change language without the optional Print workspace or the desktop engine.
// The registry composes setting, choice and help keys at run time, so a missing entry must fail this package.
PrintSetupModule module = new();

await SerbianCatalogChecks.Verify( module.Texts );

var failures = 0;

// #658 and #700. The same portable profile and paper choices survive a new host without Studio or a desktop engine.
var directory = Directory.CreateTempSubdirectory( "bookproof-print-settings" );

try
{
    var path = Path.Combine( directory.FullName, "appearance.json" );
    ServiceProvider OpenHost() => ModuleComposition.Build( new ServiceCollection().AddSingleton<IWorkspacePreferences>( new Preferences( path ) ), [ module ] );

    var profile = PrintProfiles.Create( PrintProfiles.NewId(), "Proof copy" );
    var paper = PaperCatalog.All.First( format => !format.IsCustom ).Id;
    await using ( var first = OpenHost() )
    {
        Check( "Keep a portable print profile", first.GetRequiredService<PrintProfileStore>().Write( [ profile ] ) );
        first.GetRequiredService<PaperFavorites>().SetFavorite( paper, true );
    }
    await using var reopened = OpenHost();
    Check( "Reload the print profile in another host", reopened.GetRequiredService<PrintProfileStore>().Read().Single().Id == profile.Id );
    Check( "Reload the favorite paper in another host", reopened.GetRequiredService<PaperFavorites>().Contains( paper ) );
}
finally
{
    directory.Delete( true );
}

// #700 and #443. Reopening a profile menu must observe saved presets without issuing a command.
ImmutableArray<PrintProfile> presets = [];

List<string> invoked = [];

PrintProfileMenu profileMenu = new( () => presets, preset => invoked.Add( preset.Id ), () => invoked.Add( "import" ), () => invoked.Add( "cover" ) );

Check( "An empty menu offers import and cover", profileMenu.Choices().Count == 2 );

presets = [ PrintProfiles.Create( PrintProfiles.NewId(), "My profile" ) ];

var optionsBeforeLanguageChange = profileMenu.Choices();

Check( "A saved preset is offered first without applying it", optionsBeforeLanguageChange[ 0 ].Label == presets[ 0 ].Name && invoked.Count == 0 );

foreach ( var choice in optionsBeforeLanguageChange )
{
    choice.Run();
}

Check( "Each menu item runs its own action once", invoked.SequenceEqual( [ presets[ 0 ].Id, "import", "cover" ] ) );

foreach ( var language in new[] { "en", "sr-Latn", "sr-Cyrl" } )
{
    CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo( language );
    // #700 and #521. An existing menu follows all three interface languages before the next opening.
    Check( $"Print menu language in {language}",
        profileMenu.Choices().Select( choice => choice.Label )
        .SequenceEqual( [ presets[ 0 ].Name, PrintSetupText.PrintProfileImport, PrintSetupText.PrintProfileEmbedCover ] ) );
    Check( $"Setting labels and help in {language}", PrintSettingRegistry.All.All( HasCaptions ) );
    Check( $"Category names in {language}", Enum.GetValues<PrintSettingCategory>().All( category => PrintSettingText.Category( category ).Length > 0 ) );

    // #442 (5d4d26fc) and #700: the same bindings get fresh captions even when the layout that places them is absent.
    var commands = PrintRibbonCommands.Create();
    Check( $"Ribbon bindings in {language}", commands.Select( command => command.Binding ).SequenceEqual( PrintRibbons.Commands ) );
    Check( $"Current profile command language in {language}",
        commands.Single( command => command.Id == "print-profile" ).Title == module.Texts.GetString( "PrintCommandProfile", CultureInfo.CurrentUICulture ) );
}

CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo( "en" );

AppBuilder.Configure<Application>().UseHeadless( new AvaloniaHeadlessPlatformOptions() ).SetupWithoutStarting();

Application.Current!.Styles.Add( module.CreateStyles() );

// #700 and #677: a host can replace a saved metric without changing the defaults for other views.
Border host = new();

var gap = StudioLayout.Number( "PrintPreview.UnitGap" );

host.Resources[ "Studio.Layout.PrintPreview.UnitGap" ] = gap + 1;

Check( "Preview layout respects a host override", StudioLayout.Number( "PrintPreview.UnitGap", host ) == gap + 1 && StudioLayout.Number( "PrintPreview.UnitGap" ) == gap );

// #446 and #591: the host supplies the cache limits and the preview must work before an engine produces a PDF.
PrintPreviewOptions options = new();

Check( "The default preview options are valid", options.IsValid );

Check( "Zoom resolution cannot fall below preview resolution", !new PrintPreviewOptions
{
    MaximumZoomDpi = options.PreviewDpi - 1
}.IsValid );

Check( "A preview must have space for at least one page", !new PrintPreviewOptions
{
    CachedPages = 0
}.IsValid );

using var preview = new PrintPreviewPanel( options );

Check( "The preview starts without a document", preview.Artifacts is null && preview.Message == PrintSetupText.PrintPreviewPreparing );

// #443 and #700: settings are editable without a file picker or a font service, and two windows have separate histories.
PrintSettingsPanel panel = new( new NameScope(), new Favorites() );

PrintSettingsPanel second = new( new NameScope(), new Favorites() );

var initial = panel.Profile;

var changed = PrintProfiles.Edit( initial, "gutter", PrintSettingValue.Of( 7.5m ) );

panel.Change( changed, "Gutter" );

Check( "The other window has no history", !second.UndoChange() );

Check( "Undo restores the initial profile", panel.UndoChange() && panel.Profile == initial );

Check( "Redo restores the edited profile", panel.RedoChange() && panel.Profile == changed );

// #700 and TD-78. Updating the print ribbon must not record a change. Typing twice in one field makes one undo step.
PrintProfileEditor editor = new( second, _ =>
{
}, () =>
{
}, () =>
{
} );

Dictionary<string, List<Control>> fields = new( StringComparer.Ordinal );

PrintRibbonFields ribbon = new( () => editor, ( id, control ) => fields.Add( id, [ control ] ) );

var gutter = PrintRibbonCommands.Create().Single( command => command.Id == "print-gutter" );

ribbon.Create( gutter );

ribbon.Refresh( [ gutter ], fields );

var number = ( NumericUpDown ) fields[ gutter.Id ].Single();

var original = second.Profile;

Check( "Showing an inherited gutter leaves the inspector history empty", number.Value == second.StatusOf( "gutter" ).Effective.Value.Number && !second.UndoChange() );

number.Value = 7;

number.Value = 8;

Check( "The inspector receives the last typed gutter", second.StatusOf( "gutter" ).Effective.Value.Number == 8 );

Check( "One undo reverts both edits", second.UndoChange() && second.Profile == original && !second.UndoChange() );

// #700 and #446. A platform without a print engine may edit a profile, but must never pick a destination or render.
PreviewHost unsupported = new( second );

using var workspace = new PrintWorkspace( unsupported );

// #442, #658 and #700. PrintSetup owns the bindings on both hosts. No inspector or native file picker is needed to query them.
var bindings = PrintRibbonCommands.Create();

var router = new CommandRegistry<PrintDeclaration>( () => null, () => [ .. bindings.Select( command => new PrintDeclaration( command.Id ) ) ] );

workspace.RegisterCommands( router,
    bindings,
    () => throw new InvalidOperationException(),
    new PrintProfileStore( Path.Combine( directory.FullName, PrintProfileStore.SettingsFileName ) ),
    ( _, _ ) => throw new InvalidOperationException(),
    () => throw new InvalidOperationException() );

string[] profileActions = [ "print-profile", "print-profile-save", "print-profile-new", "print-profile-duplicate", "print-profile-export" ];

Check( "Every profile action is routed", profileActions.All( router.HasHandler ) );

Check( "Unrelated settings stay available without the desktop engine", router.Unavailable( "print-gutter" ) is null );

Check( "All output commands explain the missing engine",
    bindings.Where( command => command.Binding.Action == PrintRibbonAction.Output )
    .All( command => router.HasHandler( command.Id ) && router.Unavailable( command.Id ) == PrintSetupText.PrintPreviewNeedsDesktop ) );

Check( "The separate preparation editors retain their commands", bindings.Where( command => command.Binding.Action is PrintRibbonAction.Rules or PrintRibbonAction.Review )
    .All( command => !router.HasHandler( command.Id ) ) );

workspace.QueuePrintPreview();

Check( "Preview explains a missing print engine", workspace.PrintPreview.Message == PrintSetupText.PrintPreviewNeedsDesktop );

await workspace.RunPrintOutputCommandAsync( PrintOutputCommand.ExportPdf );

Check( "Export refuses a missing print engine before asking for a path", unsupported.Status == PrintSetupText.PrintPreviewNeedsDesktop );

// #658 and GuiSuite.PrintSettings. Changing a setting while the picker is open invalidates the pending file.
unsupported.PickInput = () =>
{
    second.Change( PrintProfiles.Edit( second.Profile, "gutter", PrintSettingValue.Of( 13m ) ), "Newer setting" );
    return Task.FromResult<string?>( "pending.bpprint" );
};

await workspace.ImportPrintProfileAsync();

Check( "A superseded profile import stops before reading the file", unsupported.Status == PrintSetupText.PrintOutputSourceChanged );

workspace.Cancel();

// #461 and #596 (99ffc418): a missing PDF blocks output and diagnostic export includes book text only on request.
// Exercise the shared view directly, without a native window, a printer or a PDF renderer.
var sheets = PrintImpositionPlan.Create( 0, 0, 0, new( PrintImpositionKind.Sequential, 0, PrintSheetDuplex.Off, 0, 0, 0, 0, 0, false ) );

PrintArtifacts empty = new( [], [], 0, 0, 0, sheets, [], [] );

var report = PrintPreflightReport.Create( empty, initial, PrintPreviewSurface.Pages );

Check( "An empty print blocks output", !report.CanWrite && report.Blocking.Contains( PrintSetupText.PrintPreviewNoPages, StringComparison.Ordinal ) );

foreach ( var include in new[] { false, true } )
{
    using var dialog = new PrintPreflightDialog( report );
    var consent = dialog.FindControl<CheckBox>( "PrintPreflightIncludeBookText" )!;
    Check( "Book text starts excluded", consent.IsChecked == false );
    if ( include )
    {
        consent.IsChecked = true;
    }

    object? answer = null;
    dialog.CloseRequested += result => answer = result;
    dialog.FindControl<Button>( "PrintPreflightSaveDiagnostics" )!.RaiseEvent( new RoutedEventArgs( Button.ClickEvent ) );
    Check( "Only explicit consent includes book text", answer is PrintPreflightChoice { Action: PrintPreflightAction.SaveDiagnostics } choice && choice.IncludesBookText == include );
}

return failures == 0 ? 0 : 1;

static bool HasCaptions( PrintSettingDefinition setting ) =>
    PrintSettingText.Label( setting ).Length > 0 && ( !setting.HasHelp || PrintSettingText.Help( setting ) is { Length: > 0 } )
    && ( setting.Choices.IsDefaultOrEmpty || setting.Choices.All( choice => PrintSettingText.Choice( setting, choice ).Length > 0 ) );

void Check( string name, bool passed )
{
    Console.WriteLine( ( passed ? "PASS " : "FAIL " ) + name );
    if ( !passed )
    {
        failures ++;
    }
}

internal sealed record PrintDeclaration( string Id, string? MissingHandlerReason = null, ContentCommandScope? RequiredContentScope = null ) : ICommandDeclaration;

internal sealed record Preferences( string SettingsPath ) : IWorkspacePreferences;

internal sealed class Favorites : IPaperFavorites
{
    private readonly HashSet<string> _formats = new( StringComparer.Ordinal );

    public bool Contains( string id ) => _formats.Contains( id );

    public void SetFavorite( string id, bool favorite )
    {
        if ( favorite )
        {
            _formats.Add( id );
        }
        else
        {
            _formats.Remove( id );
        }
    }
}

internal sealed class PreviewHost( PrintSettingsPanel settings ) : IPrintWorkspaceHost
{
    public EditingSession Session { get; } = new();

    public PrintSettingsPanel Settings => settings;

    public PrintPreviewOptions Options { get; } = new();

    public bool PreviewOffered => true;

    public bool IsSupported => false;

    public bool Closed => false;

    public string? Status { get; private set; }

    public string? RevisionUnavailable() => null;

    public void ViewChanged()
    {
    }

    public void Report( string message ) => Status = message;

    public Task<PrintArtifacts> RenderAsync( BookSnapshot snapshot, PrintProfile profile, CancellationToken cancellationToken ) => throw new NotSupportedException();

    public Task<PrintPreflightChoice> ReviewAsync( PrintPreflightReport report ) => throw new NotSupportedException();

    public Func<Task<string?>>? PickInput { get; set; }

    public Task<string?> PickProfileInputAsync( PrintProfileInput input ) => PickInput?.Invoke() ?? throw new NotSupportedException();

    public Task<ImmutableArray<byte>> ReadProfileInputAsync( PrintProfileInput input, string path ) => throw new NotSupportedException();

    public Task<string?> SaveProfilePathAsync( string profileName ) => throw new NotSupportedException();

    public Task WriteProfileAsync( PrintProfile profile, string path ) => throw new NotSupportedException();

    public Task<string?> SavePathAsync( PrintDestination destination ) => throw new NotSupportedException();

    public Task WritePdfAsync( ImmutableArray<byte> pdf, string path ) => throw new NotSupportedException();

    public Task WriteReportAsync( string report, string path ) => throw new NotSupportedException();

    public Task WriteDiagnosticsAsync( byte[] diagnostics, string path ) => throw new NotSupportedException();
}
