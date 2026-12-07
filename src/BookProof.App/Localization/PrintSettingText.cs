using System.Globalization;

namespace Vipl.BookProof.App.Localization;

/// <summary>
/// The interface text of the print settings. A setting, its help, a choice and a category are named in the catalog by
/// their key or token, so the registry stays free of languages and a new setting needs only its catalog entries.
/// </summary>
internal static class PrintSettingText
{
    private const string SettingPrefix = "PrintSetting", HelpSuffix = "Help", ChoicePrefix = "PrintChoice", CategoryPrefix = "PrintSettingsCategory";

    /// <summary>The longest written value the inspector quotes; a longer one ends in an ellipsis.</summary>
    private const int QuotedValueLength = 60;

    internal static string Label( PrintSettingDefinition definition ) => UiText.Lookup( SettingKey( definition ) );

    /// <summary>The label with the setting's unit, as a field shows it.</summary>
    internal static string LabelWithUnit( PrintSettingDefinition definition ) =>
        definition.Unit.Length == 0 ? Label( definition ) : UiText.Format( UiText.LabelWithUnit, Label( definition ), definition.Unit );

    internal static string? Help( PrintSettingDefinition definition ) => definition.HasHelp ? UiText.Lookup( SettingKey( definition ) + HelpSuffix ) : null;

    internal static string Category( PrintSettingCategory category ) => UiText.Lookup( CategoryPrefix + category );

    /// <summary>A group by the name of the print ribbon it belongs to.</summary>
    internal static string Group( PrintSettingGroup group ) => group switch
    {
        PrintSettingGroup.PageLayout => UiText.PrintTabPageLayout,
        PrintSettingGroup.Typography => UiText.PrintTabTypesetting,
        PrintSettingGroup.Preparation => UiText.PrintTabPreparation,
        PrintSettingGroup.BookMatter => UiText.PrintTabBookMatter,
        _ => UiText.PrintTabPrintOutput
    };

    /// <summary>A visual group of a print ribbon by its caption.</summary>
    internal static string Section( PrintRibbonSection section ) => section switch
    {
        PrintRibbonSection.Profile => UiText.PrintGroupProfile,
        PrintRibbonSection.PageSetup => UiText.PrintGroupPageSetup,
        PrintRibbonSection.Binding => UiText.PrintGroupBinding,
        PrintRibbonSection.Columns => UiText.PrintGroupColumns,
        PrintRibbonSection.Preview => UiText.PrintGroupPreview,
        PrintRibbonSection.Settings => UiText.PrintGroupSettings,
        PrintRibbonSection.Fonts => UiText.PrintGroupFonts,
        PrintRibbonSection.Alignment => UiText.PrintGroupAlignment,
        PrintRibbonSection.Spacing => UiText.PrintGroupSpacing,
        PrintRibbonSection.TextFlow => UiText.PrintGroupTextFlow,
        PrintRibbonSection.Css => UiText.PrintGroupCss,
        PrintRibbonSection.Text => UiText.PrintGroupText,
        PrintRibbonSection.Heuristics => UiText.PrintGroupHeuristics,
        PrintRibbonSection.Structure => UiText.PrintGroupStructure,
        PrintRibbonSection.Transform => UiText.PrintGroupTransform,
        PrintRibbonSection.Review => UiText.PrintGroupReview,
        PrintRibbonSection.Cover => UiText.PrintGroupCover,
        PrintRibbonSection.Contents => UiText.PrintGroupContents,
        PrintRibbonSection.Running => UiText.PrintGroupRunning,
        PrintRibbonSection.Output => UiText.PrintGroupOutput,
        PrintRibbonSection.Sheet => UiText.PrintGroupSheet,
        PrintRibbonSection.Range => UiText.PrintGroupRange,
        _ => UiText.PrintGroupPreflight
    };

    /// <summary>
    /// Says where a setting's effective value comes from: the default, the book's CSS and its rule, the output device, a
    /// value the profile sets, or an explicit zero or empty text; and when a hand-over toggle keeps the profile's value from applying.
    /// A value the profile file wrote that this version refused is named first, as written, since the field inherits instead.
    /// Issue #443 (contextual dependencies, engine-not-applied status): what else keeps the value from the print follows: a
    /// toggle it conflicts with, a toggle it waits for, and a print that does not apply the setting yet.
    /// </summary>
    internal static string Status( PrintSettingStatus status )
    {
        var resolved = status.RefusedValue is { } refused ? UiText.Format( UiText.PrintSettingStateRefused, WrittenValue( refused ), Resolved( status ) ) : Resolved( status );
        return Notes( status ).Aggregate( resolved, ( text, note ) => UiText.Format( UiText.TwoPartDetail, text, note ) );
    }

    /// <summary>
    /// Issue #443 (engine-not-applied status, no fake effect): that the print does not apply the setting yet and which issue
    /// builds it, or that the setting changes only the interface; null for a setting the print applies.
    /// </summary>
    internal static string? Effect( PrintSettingDefinition definition ) => definition.NotAppliedIssue is { } issue ? UiText.Format( UiText.PrintSettingStateNotApplied, issue )
        : definition.InterfaceOnly ? UiText.PrintSettingStateInterfaceOnly
        : null;

    /// <summary>
    /// What a command that stated a value says: the setting and its value as stored, and whether the print uses it or which
    /// issue it waits for. No print command states a setting that changes only the interface.
    /// </summary>
    internal static string Stored( PrintSettingDefinition definition, PrintSettingValue value ) => definition.NotAppliedIssue is { } issue
        ? UiText.Format( UiText.PrintSettingStoredNotApplied, Label( definition ), Value( definition, value ), issue )
        : UiText.Format( UiText.PrintSettingStored, Label( definition ), Value( definition, value ) );

    private static IEnumerable<string> Notes( PrintSettingStatus status )
    {
        if ( status.Conflict is { } conflict )
        {
            yield return UiText.Format( UiText.PrintSettingStateConflict, Label( conflict ) );
        }

        if ( status.WaitingFor is { } toggle )
        {
            yield return UiText.Format( UiText.PrintSettingStateWaitsFor, Label( toggle ) );
        }

        if ( Effect( status.Definition ) is { } effect )
        {
            yield return effect;
        }
    }

    private static string Resolved( PrintSettingStatus status )
    {
        var definition = status.Definition;
        var effective = Value( definition, status.Effective.Value );
        if ( !status.ProfileYields )
        {
            return status.Kind switch
            {
                PrintSettingStatusKind.Default => UiText.Format( UiText.PrintSettingStateInherited, effective ),
                PrintSettingStatusKind.BookCss => UiText.Format( UiText.PrintSettingStateFromBookCss, effective, Source( status.BookCss?.Source ?? PrintAuthorSource.StyleRule ) ),
                PrintSettingStatusKind.Device => UiText.Format( UiText.PrintSettingStateFromDevice, effective ),
                PrintSettingStatusKind.ExplicitEmpty => UiText.Format( UiText.PrintSettingStateExplicitEmpty, Inherited( status ) ),
                _ when !status.Overrides => UiText.PrintSettingStateStated,
                _ when status.Inherited.Origin == PrintSettingOrigin.Document
                    => UiText.Format( UiText.PrintSettingStateOverridesBookCss, Value( definition, status.Inherited.Value ) ),
                _ => UiText.Format( UiText.PrintSettingStateChanged, Value( definition, status.Inherited.Value ) )
            };
        }

        var stated = Value( definition, status.ProfileValue ?? status.Effective.Value );
        return status.Kind == PrintSettingStatusKind.Device
            ? UiText.Format( UiText.PrintSettingStateYieldsToDevice, effective, ToggleLabel( definition.YieldsToDeviceWhen ), stated )
            : UiText.Format( UiText.PrintSettingStateYieldsToBookCss, effective, ToggleLabel( definition.YieldsToDocumentWhen ), stated );
    }

    /// <summary>What the setting would inherit without the profile's value, and from where.</summary>
    private static string Inherited( PrintSettingStatus status )
    {
        var inherited = Value( status.Definition, status.Inherited.Value );
        return status.Inherited.Origin switch
        {
            PrintSettingOrigin.Document => UiText.Format( UiText.PrintSettingInheritedBookCss, inherited ),
            PrintSettingOrigin.Device => UiText.Format( UiText.PrintSettingInheritedDevice, inherited ),
            _ => UiText.Format( UiText.PrintSettingInheritedDefault, inherited )
        };
    }

    private static string Source( PrintAuthorSource source ) => source switch
    {
        PrintAuthorSource.PageRule => UiText.PrintSettingSourcePageRule,
        PrintAuthorSource.ParagraphRule => UiText.PrintSettingSourceParagraphRule,
        _ => UiText.PrintSettingSourceStyleRule
    };

    private static string ToggleLabel( string? key ) => key is not null && PrintSettingRegistry.Find( key ) is { } toggle ? Label( toggle ) : "";

    /// <summary>A value as a profile file wrote it, quoted on one line and at most <see cref="QuotedValueLength"/> characters; the file keeps it whole.</summary>
    internal static string WrittenValue( string json )
    {
        var line = string.Join( ' ', json.Split( ( char[]? ) null, StringSplitOptions.RemoveEmptyEntries ) );
        return line.Length <= QuotedValueLength ? line : line[ .. ( QuotedValueLength - 1 ) ] + "…";
    }

    /// <summary>A choice as a person reads it: the translated token, or the name itself for a font family.</summary>
    internal static string Choice( PrintSettingDefinition definition, string choice ) => definition.ChoicesAreNames || definition.Kind != PrintSettingKind.Choice
        ? choice
        : UiText.Lookup( ChoicePrefix + string.Concat( choice.Split( '-' ).Select( part => char.ToUpperInvariant( part[ 0 ] ) + part[ 1 .. ] ) ) );

    /// <summary>A value as a person reads it, in the interface language and its number format.</summary>
    internal static string Value( PrintSettingDefinition definition, PrintSettingValue value ) => value.Kind switch
    {
        PrintValueKind.Toggle => value.Flag ? UiText.PrintSettingOn : UiText.PrintSettingOff,
        PrintValueKind.Number => value.Number.ToString( CultureInfo.CurrentCulture ),
        _ when definition.Kind == PrintSettingKind.Paper && PaperCatalog.Resolve( value.Text ) is { } format => PaperName( format, PaperUnit.Millimeter ),
        _ when definition.Kind == PrintSettingKind.Device && DeviceProfileCatalog.Find( value.Text ) is { } device => device.Name,
        _ => value.Text.Length == 0 ? InspectorPanel.NoValue : Choice( definition, value.Text )
    };

    /// <summary>A catalog format by its name, or a custom one by its dimensions in <paramref name="unit"/>.</summary>
    private static string PaperName( PaperFormat format, PaperUnit unit ) =>
        format.IsCustom ? UiText.Format( UiText.PaperCustomName, Size( format, unit ) ) : format.Name;

    /// <summary>A format as a picker lists it: its name, dimensions in <paramref name="unit"/>, standard, and whether it is historical or a favorite.</summary>
    internal static string Paper( PaperFormat format, PaperUnit unit, bool favorite )
    {
        var listed = format.IsCustom
            ? PaperName( format, unit )
            : UiText.Format( format.Historical ? UiText.PaperListedHistorical : UiText.PaperListed, format.Name, Size( format, unit ), format.Standard );
        return favorite ? UiText.Format( UiText.PaperListedFavorite, listed ) : listed;
    }

    /// <summary>A device as a picker lists it: its name and the screen it has in the role the setting names.</summary>
    internal static string Device( DeviceProfile device, bool input ) => ( input ? device.Input : device.Output ) is not { } screen ? device.Name
        : screen is { WidthPixels: { } width, HeightPixels: { } height }
            ? UiText.Format( UiText.DeviceListed, device.Name, width, height, screen.PixelsPerInch )
            : UiText.Format( UiText.DeviceListedWithoutScreen, device.Name, screen.PixelsPerInch );

    private static string Size( PaperFormat format, PaperUnit unit ) => UiText.Format( UiText.PaperSize,
        PaperUnits.FromMicrometers( format.WidthMicrometers, unit ),
        PaperUnits.FromMicrometers( format.HeightMicrometers, unit ),
        PaperUnits.Symbol( unit ) );

    private static string SettingKey( PrintSettingDefinition definition ) => SettingPrefix + char.ToUpperInvariant( definition.Key[ 0 ] ) + definition.Key[ 1 .. ];
}
