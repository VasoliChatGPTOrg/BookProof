using System.Globalization;

namespace Vipl.BookProof.App.Localization;

/// <summary>
/// The interface text of the print settings. A setting, its help, a choice and a category are named in the catalog by
/// their key or token, so the registry stays free of languages and a new setting needs only its catalog entries.
/// </summary>
internal static class PrintSettingText
{
    private const string SettingPrefix = "PrintSetting", HelpSuffix = "Help", ChoicePrefix = "PrintChoice", CategoryPrefix = "PrintSettingsCategory";

    internal static string Label( PrintSettingDefinition definition ) => UiText.Lookup( SettingKey( definition ) );

    /// <summary>The label with the setting's unit, as a field shows it.</summary>
    internal static string LabelWithUnit( PrintSettingDefinition definition ) =>
        definition.Unit.Length == 0 ? Label( definition ) : UiText.Format( UiText.LabelWithUnit, Label( definition ), definition.Unit );

    internal static string? Help( PrintSettingDefinition definition ) => definition.HasHelp ? UiText.Lookup( SettingKey( definition ) + HelpSuffix ) : null;

    internal static string Category( PrintSettingCategory category ) => UiText.Lookup( CategoryPrefix + category );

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
        _ => value.Text.Length == 0 ? Shell.Panels.InspectorPanel.NoValue : Choice( definition, value.Text )
    };

    /// <summary>A catalog format by its name, or a custom one by its dimensions in <paramref name="unit"/>.</summary>
    internal static string PaperName( PaperFormat format, PaperUnit unit ) =>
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
