using Vipl.BookProof.Ribbon;

namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private PrintProfileEditor ProfileEditor => field ??= new( PrintSettings, message => GlobalStatus.Text = message, ShowPrintRibbonFields, ShowPrintRibbonState );

    private PrintRibbonFields ProfileFields => field ??= new( () => ProfileEditor, ( id, control ) =>
    {
        Track( id, control );
        Titled( control );
    } );

    private void ShowPrintRibbonFields() => ProfileFields.Refresh( _printCommands.Values, Commands );

    internal PrintSettingsPanel PrintSettings => field ??= BuildPrintSettings();

    internal ImmutableArray<PrintProfile> KeptPrintProfiles() => _runtime.PrintProfiles.Read();

    private PrintSettingsPanel BuildPrintSettings()
    {
        var panel = new PrintSettingsPanel( _names,
            _runtime.PaperFavorites,
            () => Storage.PickAsync( StorageProvider, UiText.PrintCoverFilePick, [ .. ImageAsset.FilePatterns ] ),
            () => PrintEngine.InstalledFonts );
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
        if ( _inspector.Tabs.Items.OfType<TabItem>().Any( tab => tab.Tag is InspectorTab.Print && tab.IsVisible ) )
        {
            ProfileEditor.ShowBookStyle( Session.BookFor( BookSide.Revision ) );
        }
    }

    private void ShowProjectPrintProfile()
    {
        ShowPrintInspectorTab();
        ShowPrintBookStyle();
        ShowPrintCommandAvailability();
        ProfileEditor.ShowProjectProfile( State );
    }

    /// <summary>
    /// Takes a profile a command or a ribbon field changed into the project as one step that the inspector's undo returns.
    /// Successive values of one ribbon field share the merge key the inspector's own field uses, so they form one step. The
    /// inspector reports the committed change, which <see cref="PrintProfileEditor.KeepProfile"/> keeps once (TD-78, #625).
    /// </summary>
    internal void ChangePrintProfile( PrintProfile profile, string description, string? mergeKey = null ) => PrintSettings.Change( profile, description, mergeKey );

    /// <summary>Shows the profile in the print ribbons: the toggles and choices checked, and each field's resolved value.</summary>
    private void ShowPrintRibbonState()
    {
        foreach ( var command in _printCommands.Values.Where( command => command.Checkable ) )
        {
            var state = PrintCommandState( command.Id );
            ShowCommandToggle( command.Id, state, PrintSettingTip( command, state ) );
        }

        ShowPrintRibbonFields();
    }

    /// <summary>
    /// Issue #443 (engine-not-applied status, no fake effect) and #442 (tooltips): a command whose setting the print does not
    /// apply yet says so beside its name, and beside its state where it shows one; null for any other command.
    /// </summary>
    private static string? PrintSettingTip( PrintRibbonCommand command, bool? state = null )
    {
        if ( command.Waiting is not null || command.Binding.Setting is not { } definition || PrintSettingText.Effect( definition ) is not { } effect )
            return null;
        var named = CommandTip( command.Id, command.Title );
        return UiText.Format( ControlsText.TwoPartDetail, state is { } on ? UiText.Format( ControlsText.TwoPartDetail, named, on ? UiText.CommandStateOn : UiText.CommandStateOff ) : named, effect );
    }

    /// <summary>Enables each print command that can run now; one that waits for a missing part stays disabled and its tooltip says why.</summary>
    private void ShowPrintCommandAvailability()
    {
        foreach ( var id in _printCommands.Keys )
        {
            var available = CommandUnavailable( id ) is null;
            foreach ( var control in Commands.GetValueOrDefault( id ) ?? [] )
            {
                control.IsEnabled = available;
            }
        }
    }

    /// <summary>Whether a print command that mirrors the profile is on: its toggle is on, or the profile resolves to its choice.</summary>
    private bool? PrintCommandState( string id )
    {
        if ( !_printCommands.TryGetValue( id, out var command ) || !command.Checkable )
            return null;
        var profile = PrintSettings.Profile;
        var binding = command.Binding;
        if ( binding.Preview is { } preview )
            return Printing.PrintPreviewCommandState( preview );
        return binding.Action == PrintRibbonAction.Toggle ? PrintProfiles.Value( profile, binding.Key! ).Flag : PrintProfiles.Value( profile, binding.Key! ).Text == binding.Choice;
    }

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

    /// <summary>Writes the project's profile as a portable versioned file. Neither the project nor a book changes.</summary>
    private async Task ExportPrintProfileAsync()
    {
        var profile = PrintSettings.Profile;
        if ( await SaveLivePathAsync( FilePatterns.PrintProfileFileName( profile.Name ), FilePatterns.PrintProfilePattern ) is not { } path || _closed )
            return;
        await Storage.WritePrintProfileAsync( profile, path, ProtectedFileInputs() );
        GlobalStatus.Text = UiText.Format( UiText.PrintProfileExported, profile.Name, Path.GetFileName( path ) );
    }

    /// <summary>What the profile command offers: kept presets, profile import and portable cover selection.</summary>
    internal IReadOnlyList<( string Label, Action Run )> PrintProfileChoices() =>
    [
        .. KeptPrintProfiles().Select( preset => ( preset.Name, ( Action ) ( () => ProfileEditor.UsePreset( preset ) ) ) ),
        ( UiText.PrintProfileImport, () => _ = ImportPrintProfileAsync() ),
        ( UiText.PrintProfileEmbedCover, () => Events.Start( EmbedPrintCoverAsync ) )
    ];

    /// <summary>Copies an explicitly selected image into the current print profile as one undo step.</summary>
    internal async Task EmbedPrintCoverAsync()
    {
        var session = Session;
        var profile = PrintSettings.Profile;
        if ( await PickLiveAsync( UiText.PrintProfileEmbedCover, [ .. ImageAsset.FilePatterns ] ) is not { } path || !PrintProfileEditIsCurrent( session, profile ) )
            return;

        try
        {
            var image = await Storage.ReadImageAsync( path, CancellationToken.None );
            if ( !PrintProfileEditIsCurrent( session, profile ) )
                return;

            var name = Path.GetFileName( path );
            var updated = PrintProfiles.WithEmbeddedCover( profile, name, image.Bytes );
            ChangePrintProfile( updated, UiText.PrintProfileEmbedCover );
            GlobalStatus.Text = UiText.Format( UiText.PrintProfileCoverAdded, name );
        }
        catch ( Exception refused ) when ( refused is InvalidDataException or IOException or UnauthorizedAccessException )
        {
            if ( PrintProfileEditIsCurrent( session, profile ) )
            {
                GlobalStatus.Text = UiText.Format( UiText.PrintProfileCoverNotAdded, refused.Message );
            }
        }
    }

    /// <summary>Checks that an awaited profile edit still owns its session and the profile it started from.</summary>
    private bool PrintProfileEditIsCurrent( EditingSession session, PrintProfile profile )
    {
        if ( _closed || !ReferenceEquals( session, Session ) )
            return false;
        if ( ReferenceEquals( profile, PrintSettings.Profile ) )
            return true;
        GlobalStatus.Text = PrintSetupText.PrintOutputSourceChanged;
        return false;
    }

    /// <summary>Reads a profile file into the project. A file that is not a usable profile changes nothing and is explained.</summary>
    internal async Task ImportPrintProfileAsync()
    {
        var session = Session;
        var startingProfile = PrintSettings.Profile;
        if ( await PickLiveAsync( UiText.PrintProfileImport, [ FilePatterns.PrintProfilePattern ] ) is not { } path || !PrintProfileEditIsCurrent( session, startingProfile ) )
            return;
        try
        {
            var bytes = await Storage.ReadResourceAsync( path, CancellationToken.None );
            if ( !PrintProfileEditIsCurrent( session, startingProfile ) )
                return;
            var profile = PrintProfileFile.ParseUtf8( bytes.AsSpan() );
            ChangePrintProfile( profile, UiText.Format( PrintSetupText.PrintSettingsUseProfile, profile.Name ) );
            GlobalStatus.Text = UiText.Format( UiText.PrintProfileImported, profile.Name, Path.GetFileName( path ) );
        }
        catch ( Exception refused ) when ( refused is InvalidDataException or IOException or UnauthorizedAccessException )
        {
            if ( PrintProfileEditIsCurrent( session, startingProfile ) )
            {
                GlobalStatus.Text = UiText.Format( UiText.PrintProfileNotImported, Path.GetFileName( path ), refused.Message );
            }
        }
    }

    /// <summary>Opens the profile choices beside the profile command, or over the ribbon when the command came from elsewhere.</summary>
    private void ShowPrintProfileChoices()
    {
        var menu = new MenuFlyout();
        foreach ( var ( label, run ) in PrintProfileChoices() )
        {
            var item = new MenuItem
            {
                Header = label
            };
            item.Click += ( _, _ ) => run();
            menu.Items.Add( item );
        }

        menu.ShowAt( Commands.GetValueOrDefault( "print-profile" )?.FirstOrDefault( control => control.IsEffectivelyVisible ) ?? Ribbon );
    }

    private void RegisterPrintCommands()
    {
        foreach ( var command in _printCommands.Values )
        {
            switch ( command.Binding.Action )
            {
                case PrintRibbonAction.Profile or PrintRibbonAction.Rules or PrintRibbonAction.Review:
                    continue;
                case PrintRibbonAction.Preview:
                    RegisterPrintPreviewCommand( command.Id, command.Binding.Preview!.Value );
                    break;
                case PrintRibbonAction.Output:
                    RegisterPrintOutputCommand( command.Id, command.Binding.Output!.Value );
                    break;
                case PrintRibbonAction.Unavailable:
                    // Nothing runs: the router refuses the command with the reason, which the status line shows.
                    _commandRouter.Register( command.Id, () => Refused( command.Waiting ), () => command.Waiting );
                    break;
                default:
                    _commandRouter.Register( command.Id, () => ProfileEditor.Run( command, RevealPrintSettings ), RevisionUnavailable );
                    break;
            }
        }

        _commandRouter.Register( "print-font-grow", () => ProfileEditor.StepFontSize( true ), RevisionUnavailable );
        _commandRouter.Register( "print-font-shrink", () => ProfileEditor.StepFontSize( false ), RevisionUnavailable );
        _commandRouter.Register( "print-reset-preparation", () => ProfileEditor.ResetPreparation(), RevisionUnavailable );
        _commandRouter.Register( "print-profile", ShowPrintProfileChoices, RevisionUnavailable );
        _commandRouter.Register( "print-profile-save", () => ProfileEditor.KeepPreset( KeptPrintProfiles(), _runtime.PrintProfiles.Write ), RevisionUnavailable );
        _commandRouter.Register( "print-profile-new", () => ProfileEditor.StartProfile( false, KeptPrintProfiles() ), RevisionUnavailable );
        _commandRouter.Register( "print-profile-duplicate", () => ProfileEditor.StartProfile( true, KeptPrintProfiles() ), RevisionUnavailable );
        _commandRouter.Register( "print-profile-export", ExportPrintProfileAsync, RevisionUnavailable );
        RegisterTransformRuleCommands();
        RegisterPreparationReviewCommands();
    }

    private void RegisterPrintPreviewCommand( string id, PrintPreviewCommand preview ) =>
        _commandRouter.Register( id, () => Printing.RunPrintPreviewCommand( preview ), preview == PrintPreviewCommand.Compare ? Printing.PrintCompareUnavailable : Printing.PrintPreviewUnavailable );

    private void RegisterPrintOutputCommand( string id, PrintOutputCommand output ) =>
        _commandRouter.Register( id, () => Printing.RunPrintOutputCommandAsync( output ), Printing.PrintPreviewUnavailable );
}
