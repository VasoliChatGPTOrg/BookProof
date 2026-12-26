using Vipl.BookProof.Ribbon;

namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private PrintProfileEditor ProfileEditor => field ??= new( PrintSettings, message => GlobalStatus.Text = message, ShowPrintRibbonFields, ShowPrintRibbonState );

    private void ShowPrintRibbonFields() => PrintRibbon.RefreshFields( Commands );

    internal PrintSettingsPanel PrintSettings => field ??= BuildPrintSettings();

    internal ImmutableArray<PrintProfile> KeptPrintProfiles() => _runtime.PrintProfiles.Read();

    private PrintSettingsPanel BuildPrintSettings()
    {
        var panel = new PrintSettingsPanel( _names,
            _runtime.PaperFavorites,
            () => Storage.PickAsync( StorageProvider, UiText.PrintCoverFilePick, [ .. ImageAsset.FilePatterns ] ),
            () => PrintEngine.InstalledFonts,
            _runtime.PaperRecents );
        panel.Edited += profile => ProfileEditor.KeepProfile( Session, profile );
        return panel;
    }

    /// <summary>Lets the settings inspector follow the print ribbon that was opened to the categories of its setting group.</summary>
    private void FollowPrintRibbon()
    {
        var selected = SelectedRibbonTab;
        if ( _runtime.Ribbons.Pages.FirstOrDefault( page => page.Tab == selected ) is RibbonPage<PrintRibbonLayout> print )
        {
            PrintSettings.Follow( [ .. print.Model.Categories ] );
        }
    }

    private bool _printInspectorTabOffered;

    /// <summary>
    /// Offers the inspector's Print tab in the Print workspace, and elsewhere only while a command has revealed it, so
    /// that the other workspaces keep their three inspector tabs on one line. Leaving Print returns to the Text tab.
    /// </summary>
    private void ShowPrintInspectorTab()
    {
        if ( _inspector.Tabs.Items.OfType<TabItem>().FirstOrDefault( tab => tab.Tag is InspectorTab.Print ) is not { } print )
            return;
        var offered = ActiveWorkspace.Kind == WorkspaceKind.Print;
        if ( _printInspectorTabOffered && !offered && print.IsSelected )
        {
            SelectTab( _inspector.Tabs, InspectorTab.Text );
        }

        _printInspectorTabOffered = offered;
        print.IsVisible = offered || print.IsSelected;
    }

    private void ShowPrintBookStyle()
    {
        if ( _inspector.Tabs.Items.OfType<TabItem>().Any( tab => tab is { Tag: InspectorTab.Print, IsVisible: true } ) )
        {
            ProfileEditor.ShowBookStyle( Session.BookFor( BookSide.Revision ) );
        }
    }

    private void ShowProjectPrintProfile()
    {
        ShowPrintInspectorTab();
        ShowPrintBookStyle();
        UpdateCommandAvailability( PrintRibbon.Commands.Keys );
        ProfileEditor.ShowProjectProfile( State );
    }

    /// <summary>
    /// Takes a profile a command or a ribbon field changed into the project as one step that the inspector's undo returns.
    /// Successive values of one ribbon field share the merge key the inspector's own field uses, so they form one step. The
    /// inspector reports the committed change, which <see cref="PrintProfileEditor.KeepProfile"/> keeps once (TD-78, #625).
    /// </summary>
    internal void ChangePrintProfile( PrintProfile profile, string description, string? mergeKey = null ) => PrintSettings.Change( profile, description, mergeKey );

    /// <summary>Shows the profile in the print ribbons: the toggles and choices checked, and each field's resolved value.</summary>
    private void ShowPrintRibbonState() => PrintRibbon.Refresh( Printing, Commands, ( id, shown ) => ShowCommandToggle( id, shown ) );

    private bool? PrintCommandState( string id ) => PrintRibbon.Commands.TryGetValue( id, out var command ) ? Printing.CommandState( command ) : null;

    private void RevealPrintSettings( PrintSettingCategory category, string? key )
    {
        State.InspectorHidden = false;
        State.InspectorPinned = true;
        ApplyResponsiveWorkspace();
        SelectTab( _inspector.Tabs, InspectorTab.Print );
        ShowPrintInspectorTab();
        ShowPrintBookStyle();
        PrintSettings.Reveal( category, key );
    }

    private PrintProfileMenu ProfileMenu => field ??= new( KeptPrintProfiles,
        preset => ProfileEditor.UsePreset( preset ),
        () => _ = ImportPrintProfileAsync(),
        () => Events.Start( Printing.ImportPrintMetadataAsync ),
        () => Events.Start( Printing.EmbedPrintCoverAsync ) );

    internal IReadOnlyList<( string Label, Action Run )> PrintProfileChoices() => ProfileMenu.Choices();

    internal Task ImportPrintProfileAsync() => Printing.ImportPrintProfileAsync();

    private void ShowPrintProfileChoices() =>
        ProfileMenu.ShowAt( Commands.GetValueOrDefault( "print-profile" )?.FirstOrDefault( control => control.IsEffectivelyVisible ) ?? Ribbon );

    private void RegisterPrintCommands()
    {
        SessionViews.OnChange( QueuePrintPreview );
        Activity.WaitWhenIdle( () => PrintPreviewTask );
        ContentControlsChanged += ShowProjectPrintProfile;
        Printing.RegisterCommands( _commandRouter, PrintRibbon.Commands.Values, () => ProfileEditor, _runtime.PrintProfiles, RevealPrintSettings, ShowPrintProfileChoices );
        Reviews.Register( _commandRouter, RevisionUnavailable );
    }
}
