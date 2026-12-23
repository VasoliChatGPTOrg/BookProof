namespace Vipl.BookProof.PrintSetup;

/// <summary>Applies print commands through the inspector history and binds that history to the current project.</summary>
public sealed class PrintProfileEditor( PrintSettingsPanel settings, Action<string> report, Action refreshFields, Action refreshRibbon )
{
    internal PrintProfile Profile => settings.Profile;

    internal PrintSettingStatus StatusOf( string key ) => settings.StatusOf( key );

    internal IEnumerable<ViewChoice<string>> InstalledChoices( PrintSettingDefinition definition ) => settings.InstalledChoices( definition );

    internal PaperChoice PaperOf( string key ) => settings.PaperOf( key );

    internal PrintPageSize Page => settings.Page;

    internal IEnumerable<( PaperFormat Format, bool Favorite )> OfferedPapers => settings.OfferedPapers;

    /// <summary>The steps the font size commands move the print base size by, in points.</summary>
    private const decimal PrintFontSizeStep = 0.5m;

    private static readonly PrintSettingCategory[] PreparationCategories =
        [ PrintSettingCategory.TextNormalization, PrintSettingCategory.Heuristics, PrintSettingCategory.StructureDetection ];

    /// <summary>
    /// The stored profile the inspector shows, so that it is shown again only when the project's state carries another one.
    /// No profile file is empty, so the first showing also shows a project that carries none, and fills the ribbon's fields.
    /// </summary>
    private string? _shownPrintProfile = "";

    /// <summary>The revision and the versions of its resources and documents whose CSS the inspector resolved the settings with.</summary>
    private ( Book? Book, long Resources, long Documents ) _printBookStyleSource = ( null, - 1, - 1 );

    /// <summary>
    /// Gives the settings inspector what the revision's CSS states for print while its Print tab is offered, read again only
    /// once the revision, a resource or a document changed. A stylesheet draft that is not committed is not the book's CSS yet.
    /// </summary>
    public void ShowBookStyle( Book? book )
    {
        var source = ( book, book?.Resources.Revision ?? - 1, book?.AllDocuments.Sum( document => document.Revision ) ?? - 1 );
        if ( source == _printBookStyleSource )
            return;
        _printBookStyleSource = source;
        settings.ShowBookStyle( book is null ? PrintAuthorStyle.None : PrintAuthorStyle.Read( book ), book is not null );
        refreshFields();
    }

    /// <summary>Shows the open project's profile in the settings inspector once its state carries another one, for example after a project was opened.</summary>
    public void ShowProjectProfile( WorkspaceState state )
    {
        if ( state.PrintProfile == _shownPrintProfile )
            return;
        _shownPrintProfile = state.PrintProfile;
        settings.Show( PrintProfileFile.Restore( state.PrintProfile ) ?? PrintProfiles.Create( PrintProfiles.NewId(), PrintSetupText.PrintProfileDefaultName ) );
        refreshRibbon();
    }

    /// <summary>
    /// Keeps a profile the inspector reported as changed with the project, which lays the preview out again. Only the
    /// project's state changes: no book, draft or output is touched.
    /// </summary>
    public void KeepProfile( EditingSession session, PrintProfile profile )
    {
        session.Workspace.PrintProfile = _shownPrintProfile = PrintProfileFile.Serialize( profile );
        session.Touch();
        refreshRibbon();
    }

    /// <summary>
    /// Runs a command that works on one setting or category. A field's command run from elsewhere, such as the command search,
    /// reveals its setting in the inspector, where the same value is edited.
    /// </summary>
    public void Run( PrintRibbonCommand command, Action<PrintSettingCategory, string?> reveal )
    {
        var binding = command.Binding;
        switch ( binding.Action )
        {
            case PrintRibbonAction.Toggle:
                Edit( binding.Key!, PrintSettingValue.Of( !PrintProfiles.Value( settings.Profile, binding.Key! ).Flag ) );
                break;
            case PrintRibbonAction.Choose:
                Edit( binding.Key!, PrintSettingValue.Of( binding.Choice! ) );
                break;
            case PrintRibbonAction.Reveal or PrintRibbonAction.Edit:
                var definition = binding.Setting!;
                reveal( definition.Category, definition.Key );
                report( ControlsText.Format( PrintSetupText.PrintSettingRevealed, PrintSettingText.Label( definition ) ) );
                break;
            default:
                var category = binding.Category ?? settings.ShownCategory;
                reveal( category, null );
                report( ControlsText.Format( PrintSetupText.PrintSettingRevealed, PrintSettingText.Category( category ) ) );
                break;
        }
    }

    /// <summary>
    /// States a setting from a command as a person's edit, which switches off a toggle the setting excludes, and says whether
    /// the print uses it or which issue it waits for. A refused value changes nothing and is explained.
    /// </summary>
    internal void Edit( string key, PrintSettingValue value, string? mergeKey = null ) => Edit( settings.Profile, key, value, mergeKey );

    /// <summary>States a paper chosen from a menu or the catalog (#415) and, where it lies the other way, its orientation, as one step.</summary>
    internal void ChoosePaper( string key, PaperChoice paper )
    {
        var profile = paper.Landscape == settings.PaperOf( key ).Landscape
            ? settings.Profile
            : PrintProfiles.Edit( settings.Profile, PrintPageSizes.OrientationKeyOf( key ), PrintPageSizes.Orientation( paper.Landscape ) );
        Edit( profile, key, PrintSettingValue.Of( paper.Format.Id ) );
        settings.UsePaper( paper.Format.Id );
    }

    private void Edit( PrintProfile profile, string key, PrintSettingValue value, string? mergeKey = null )
    {
        var definition = PrintSettingRegistry.Find( key )!;
        try
        {
            settings.Change( PrintProfiles.Edit( profile, key, value ), ControlsText.Format( PrintSetupText.PrintSettingsChangeField, PrintSettingText.Label( definition ) ), mergeKey );
            report( PrintSettingText.Stored( definition, value ) );
        }
        catch ( InvalidDataException refused )
        {
            report( ControlsText.Format( PrintSetupText.PrintSettingRefused, PrintSettingText.Label( definition ), refused.Message ) );
        }
    }

    /// <summary>Steps the print base size from the size the ribbon's field and the inspector show, which may be the book's own.</summary>
    public void StepFontSize( bool grow )
    {
        var size = PrintSettingRegistry.Find( "size" )!;
        var next = Math.Clamp( settings.StatusOf( size.Key ).Effective.Value.Number + ( grow ? PrintFontSizeStep : - PrintFontSizeStep ), size.Minimum, size.Maximum );
        Edit( size.Key, PrintSettingValue.Of( next ) );
    }

    public void ResetPreparation()
    {
        settings.Change( PreparationCategories.Aggregate( settings.Profile, PrintProfiles.Reset ),
            ControlsText.Format( PrintSetupText.PrintSettingsResetField, string.Join( ", ", PreparationCategories.Select( PrintSettingText.Category ) ) ) );
        report( PrintSetupText.PrintPreparationReset );
    }

    /// <summary>Keeps the project's profile with the person's presets, replacing the preset it was kept as before.</summary>
    public void KeepPreset( ImmutableArray<PrintProfile> kept, Func<ImmutableArray<PrintProfile>, bool> write )
    {
        var profile = settings.Profile;
        try
        {
            var next = PrintProfileLibrary.Add( kept.RemoveAll( other => other.Id == profile.Id ),
                profile,
                PrintProfileLibrary.Collisions( kept, profile ).All( other => other.Id == profile.Id ) ? PrintProfileCollision.Replace : PrintProfileCollision.KeepBoth );
            report( write( next ) ? ControlsText.Format( PrintSetupText.PrintProfileKept, next[ ^ 1 ].Name ) : PrintSetupText.PrintProfileCouldNotBeStored );
        }
        catch ( InvalidDataException refused )
        {
            report( refused.Message );
        }
    }

    /// <summary>Starts the project on a profile that states nothing, or on a copy of the present one, under a name no kept preset uses.</summary>
    public void StartProfile( bool copy, ImmutableArray<PrintProfile> kept )
    {
        var taken = kept.Select( profile => profile.Name ).Append( settings.Profile.Name ).ToHashSet( StringComparer.OrdinalIgnoreCase );
        var name = Enumerable.Range( 1, int.MaxValue - 1 )
            .Select( number => number == 1 ? PrintSetupText.PrintProfileNewName : ControlsText.Format( ControlsText.NumberedName, PrintSetupText.PrintProfileNewName, number ) )
            .First( candidate => !taken.Contains( candidate ) );
        var started = copy
            ? settings.Profile with
            {
                Id = PrintProfiles.NewId(),
                Name = name
            }
            : PrintProfiles.Create( PrintProfiles.NewId(), name );
        settings.Change( started, ControlsText.Format( PrintSetupText.PrintSettingsUseProfile, name ) );
        report( ControlsText.Format( copy ? PrintSetupText.PrintProfileDuplicated : PrintSetupText.PrintProfileStarted, name ) );
    }

    /// <summary>Starts the project on a kept preset. The preset keeps its identity, so keeping it again replaces it.</summary>
    public void UsePreset( PrintProfile preset )
    {
        settings.Change( preset, ControlsText.Format( PrintSetupText.PrintSettingsUseProfile, preset.Name ) );
        report( ControlsText.Format( PrintSetupText.PrintProfileApplied, preset.Name ) );
    }
}
