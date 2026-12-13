using Vipl.BookProof.Ribbon;

namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    /// <summary>The steps the font size commands move the print base size by, in points.</summary>
    private const decimal PrintFontSizeStep = 0.5m;

    private static readonly PrintSettingCategory[] PreparationCategories =
        [ PrintSettingCategory.TextNormalization, PrintSettingCategory.Heuristics, PrintSettingCategory.StructureDetection ];

    internal PrintSettingsPanel PrintSettings => field ??= BuildPrintSettings();

    /// <summary>The project's print profile: the one its workspace state carries, or a new one that states nothing.</summary>
    private PrintProfile ProjectPrintProfile =>
        PrintProfileFile.Restore( State.PrintProfile ) ?? PrintProfiles.Create( PrintProfiles.NewId(), UiText.PrintProfileDefaultName );

    internal ImmutableArray<PrintProfile> KeptPrintProfiles() => _runtime.PrintProfiles.Read();

    private PrintSettingsPanel BuildPrintSettings()
    {
        var panel = new PrintSettingsPanel( _names,
            _runtime.PaperFavorites,
            () => Storage.PickAsync( StorageProvider, UiText.PrintCoverFilePick, [ .. ImageAsset.FilePatterns ] ),
            () => PrintEngine.InstalledFonts );
        panel.Edited += KeepPrintProfile;
        return panel;
    }

    /// <summary>
    /// The stored profile the inspector shows, so that it is shown again only when the project's state carries another one.
    /// No profile file is empty, so the first showing also shows a project that carries none, and fills the ribbon's fields.
    /// </summary>
    private string? _shownPrintProfile = "";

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

    /// <summary>The revision and the versions of its resources and documents whose CSS the inspector resolved the settings with.</summary>
    private ( Book? Book, long Resources, long Documents ) _printBookStyleSource = ( null, - 1, - 1 );

    /// <summary>
    /// Gives the settings inspector what the revision's CSS states for print while its Print tab is offered, read again only
    /// once the revision, a resource or a document changed. A stylesheet draft that is not committed is not the book's CSS yet.
    /// </summary>
    private void ShowPrintBookStyle()
    {
        if ( _inspector.Tabs.Items.OfType<TabItem>().FirstOrDefault( tab => tab.Tag is InspectorTab.Print ) is not { IsVisible: true } )
            return;
        var book = Session.BookFor( BookSide.Revision );
        var source = ( book, book?.Resources.Revision ?? - 1, book?.AllDocuments.Sum( document => document.Revision ) ?? - 1 );
        if ( source == _printBookStyleSource )
            return;
        _printBookStyleSource = source;
        PrintSettings.ShowBookStyle( book is null ? PrintAuthorStyle.None : PrintAuthorStyle.Read( book ), book is not null );
        ShowPrintRibbonFields();
    }

    /// <summary>Shows the open project's profile in the settings inspector once its state carries another one, for example after a project was opened.</summary>
    private void ShowProjectPrintProfile()
    {
        ShowPrintInspectorTab();
        ShowPrintBookStyle();
        ShowPrintCommandAvailability();
        if ( State.PrintProfile == _shownPrintProfile )
            return;
        _shownPrintProfile = State.PrintProfile;
        PrintSettings.Show( ProjectPrintProfile );
        ShowPrintRibbonState();
    }

    /// <summary>
    /// Keeps a profile the inspector reported as changed with the project, which lays the preview out again. Only the
    /// project's state changes: no book, draft or output is touched.
    /// </summary>
    private void KeepPrintProfile( PrintProfile profile )
    {
        State.PrintProfile = _shownPrintProfile = PrintProfileFile.Serialize( profile );
        Session.Touch();
        ShowPrintRibbonState();
    }

    /// <summary>
    /// Takes a profile a command or a ribbon field changed into the project as one step that the inspector's undo returns.
    /// Successive values of one ribbon field share the merge key the inspector's own field uses, so they form one step. The
    /// inspector reports the committed change, which <see cref="KeepPrintProfile"/> keeps once (TD-78, #625).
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
        return UiText.Format( UiText.TwoPartDetail, state is { } on ? UiText.Format( UiText.TwoPartDetail, named, on ? UiText.CommandStateOn : UiText.CommandStateOff ) : named, effect );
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
            return PrintPreviewCommandState( preview );
        return binding.Action == PrintRibbonAction.Toggle ? PrintProfiles.Value( profile, binding.Key! ).Flag : PrintProfiles.Value( profile, binding.Key! ).Text == binding.Choice;
    }

    private void RevealPrintSettings( PrintSettingCategory category, string? key = null )
    {
        State.InspectorHidden = false;
        State.InspectorPinned = true;
        ApplyResponsiveWorkspace();
        SelectTab( _inspector.Tabs, InspectorTab.Print );
        ShowPrintInspectorTab();
        ShowPrintBookStyle();
        PrintSettings.Reveal( category, key );
    }

    /// <summary>
    /// Runs a command that works on one setting or category. A field's command run from elsewhere, such as the command search,
    /// reveals its setting in the inspector, where the same value is edited.
    /// </summary>
    private void RunPrintCommand( PrintRibbonCommand command )
    {
        var binding = command.Binding;
        switch ( binding.Action )
        {
            case PrintRibbonAction.Toggle:
                StatePrintSetting( binding.Key!, PrintSettingValue.Of( !PrintProfiles.Value( PrintSettings.Profile, binding.Key! ).Flag ) );
                break;
            case PrintRibbonAction.Choose:
                StatePrintSetting( binding.Key!, PrintSettingValue.Of( binding.Choice! ) );
                break;
            case PrintRibbonAction.Reveal or PrintRibbonAction.Edit:
                var definition = binding.Setting!;
                RevealPrintSettings( definition.Category, definition.Key );
                GlobalStatus.Text = UiText.Format( UiText.PrintSettingRevealed, PrintSettingText.Label( definition ) );
                break;
            default:
                var category = binding.Category ?? PrintSettings.ShownCategory;
                RevealPrintSettings( category );
                GlobalStatus.Text = UiText.Format( UiText.PrintSettingRevealed, PrintSettingText.Category( category ) );
                break;
        }
    }

    /// <summary>
    /// States a setting from a command as a person's edit, which switches off a toggle the setting excludes, and says whether
    /// the print uses it or which issue it waits for. A refused value changes nothing and is explained.
    /// </summary>
    private void StatePrintSetting( string key, PrintSettingValue value, string? mergeKey = null )
    {
        var definition = PrintSettingRegistry.Find( key )!;
        try
        {
            ChangePrintProfile( PrintProfiles.Edit( PrintSettings.Profile, key, value ), UiText.Format( UiText.PrintSettingsChangeField, PrintSettingText.Label( definition ) ), mergeKey );
            GlobalStatus.Text = PrintSettingText.Stored( definition, value );
        }
        catch ( InvalidDataException refused )
        {
            GlobalStatus.Text = UiText.Format( UiText.PrintSettingRefused, PrintSettingText.Label( definition ), refused.Message );
        }
    }

    /// <summary>Steps the print base size from the size the ribbon's field and the inspector show, which may be the book's own.</summary>
    private void StepPrintFontSize( decimal step )
    {
        var size = PrintSettingRegistry.Find( "size" )!;
        var next = Math.Clamp( PrintSettings.StatusOf( size.Key ).Effective.Value.Number + step, size.Minimum, size.Maximum );
        StatePrintSetting( size.Key, PrintSettingValue.Of( next ) );
    }

    private void ResetPrintPreparation()
    {
        ChangePrintProfile( PreparationCategories.Aggregate( PrintSettings.Profile, PrintProfiles.Reset ),
            UiText.Format( UiText.PrintSettingsResetField, string.Join( ", ", PreparationCategories.Select( PrintSettingText.Category ) ) ) );
        GlobalStatus.Text = UiText.PrintPreparationReset;
    }

    /// <summary>Keeps the project's profile with the person's presets, replacing the preset it was kept as before.</summary>
    private void KeepPrintPreset()
    {
        var profile = PrintSettings.Profile;
        var kept = KeptPrintProfiles();
        try
        {
            var next = PrintProfileLibrary.Add( kept.RemoveAll( other => other.Id == profile.Id ),
                profile,
                PrintProfileLibrary.Collisions( kept, profile ).All( other => other.Id == profile.Id ) ? PrintProfileCollision.Replace : PrintProfileCollision.KeepBoth );
            GlobalStatus.Text = _runtime.PrintProfiles.Write( next ) ? UiText.Format( UiText.PrintProfileKept, next[ ^ 1 ].Name ) : UiText.PrintProfileCouldNotBeStored;
        }
        catch ( InvalidDataException refused )
        {
            GlobalStatus.Text = refused.Message;
        }
    }

    /// <summary>Starts the project on a profile that states nothing, or on a copy of the present one, under a name no kept preset uses.</summary>
    private void StartPrintProfile( bool copy )
    {
        var taken = KeptPrintProfiles().Select( profile => profile.Name ).Append( PrintSettings.Profile.Name ).ToHashSet( StringComparer.OrdinalIgnoreCase );
        var name = Enumerable.Range( 1, int.MaxValue - 1 )
            .Select( number => number == 1 ? UiText.PrintProfileNewName : UiText.Format( UiText.NumberedName, UiText.PrintProfileNewName, number ) )
            .First( candidate => !taken.Contains( candidate ) );
        var started = copy
            ? PrintSettings.Profile with
            {
                Id = PrintProfiles.NewId(),
                Name = name
            }
            : PrintProfiles.Create( PrintProfiles.NewId(), name );
        ChangePrintProfile( started, UiText.Format( UiText.PrintSettingsUseProfile, name ) );
        GlobalStatus.Text = UiText.Format( copy ? UiText.PrintProfileDuplicated : UiText.PrintProfileStarted, name );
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
        .. KeptPrintProfiles().Select( preset => ( preset.Name, ( Action ) ( () => UsePrintPreset( preset ) ) ) ),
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
        GlobalStatus.Text = UiText.PrintOutputSourceChanged;
        return false;
    }

    /// <summary>Starts the project on a kept preset. The preset keeps its identity, so keeping it again replaces it.</summary>
    private void UsePrintPreset( PrintProfile preset )
    {
        ChangePrintProfile( preset, UiText.Format( UiText.PrintSettingsUseProfile, preset.Name ) );
        GlobalStatus.Text = UiText.Format( UiText.PrintProfileApplied, preset.Name );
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
            ChangePrintProfile( profile, UiText.Format( UiText.PrintSettingsUseProfile, profile.Name ) );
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
                    _commandRouter.Register( command.Id, () => RunPrintCommand( command ), RevisionUnavailable );
                    break;
            }
        }

        _commandRouter.Register( "print-font-grow", () => StepPrintFontSize( PrintFontSizeStep ), RevisionUnavailable );
        _commandRouter.Register( "print-font-shrink", () => StepPrintFontSize( - PrintFontSizeStep ), RevisionUnavailable );
        _commandRouter.Register( "print-reset-preparation", ResetPrintPreparation, RevisionUnavailable );
        _commandRouter.Register( "print-profile", ShowPrintProfileChoices, RevisionUnavailable );
        _commandRouter.Register( "print-profile-save", KeepPrintPreset, RevisionUnavailable );
        _commandRouter.Register( "print-profile-new", () => StartPrintProfile( false ), RevisionUnavailable );
        _commandRouter.Register( "print-profile-duplicate", () => StartPrintProfile( true ), RevisionUnavailable );
        _commandRouter.Register( "print-profile-export", ExportPrintProfileAsync, RevisionUnavailable );
        RegisterTransformRuleCommands();
        RegisterAutomationCommands();
        RegisterPreparationReviewCommands();
    }

    private void RegisterPrintPreviewCommand( string id, PrintPreviewCommand preview ) =>
        _commandRouter.Register( id, () => RunPrintPreviewCommand( preview ), preview == PrintPreviewCommand.Compare ? PrintCompareUnavailable : PrintPreviewUnavailable );

    private void RegisterPrintOutputCommand( string id, PrintOutputCommand output ) =>
        _commandRouter.Register( id, () => RunPrintOutputCommandAsync( output ), PrintPreviewUnavailable );
}
