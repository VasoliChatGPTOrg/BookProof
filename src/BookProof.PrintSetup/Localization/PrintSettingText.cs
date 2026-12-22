using System.Globalization;

namespace Vipl.BookProof.PrintSetup.Localization;

/// <summary>
/// The interface text of the print settings. A setting, its help, a choice and a category are named in the catalog by
/// their key or token, so the registry stays free of languages and a new setting needs only its catalog entries.
/// </summary>
public static class PrintSettingText
{
    private const string SettingPrefix = "PrintSetting", HelpSuffix = "Help", ChoicePrefix = "PrintChoice", CategoryPrefix = "PrintSettingsCategory";

    /// <summary>What the identifiers of the symmetric metric margins start with; the millimeters follow.</summary>
    private const string MetricMargins = "metric-";

    /// <summary>The longest written value the inspector quotes; a longer one ends in an ellipsis.</summary>
    private const int QuotedValueLength = 60;

    public static string Label( PrintSettingDefinition definition ) => PrintSetupText.Lookup( SettingKey( definition ) );

    /// <summary>The label with the setting's unit, as a field shows it.</summary>
    public static string LabelWithUnit( PrintSettingDefinition definition ) =>
        definition.Unit.Length == 0 ? Label( definition ) : ControlsText.Format( PrintSetupText.LabelWithUnit, Label( definition ), definition.Unit );

    public static string? Help( PrintSettingDefinition definition ) => definition.HasHelp ? ControlsText.Format( PrintSetupText.Lookup( SettingKey( definition ) + HelpSuffix ) ) : null;

    public static string Category( PrintSettingCategory category ) => PrintSetupText.Lookup( CategoryPrefix + category );

    /// <summary>A group by the name of the print ribbon it belongs to.</summary>
    public static string Group( PrintSettingGroup group ) => group switch
    {
        PrintSettingGroup.PageLayout => PrintSetupText.PrintTabPageLayout,
        PrintSettingGroup.Typography => PrintSetupText.PrintTabTypesetting,
        PrintSettingGroup.Preparation => PrintSetupText.PrintTabPreparation,
        PrintSettingGroup.BookMatter => PrintSetupText.PrintTabBookMatter,
        _ => PrintSetupText.PrintTabPrintOutput
    };

    /// <summary>
    /// Says where a setting's effective value comes from: the default, the book's CSS and its rule, the output device, a
    /// value the profile sets, or an explicit zero or empty text; and when a hand-over toggle keeps the profile's value from applying.
    /// A value the profile file wrote that this version refused is named first, as written, since the field inherits instead.
    /// Issue #443 (contextual dependencies, engine-not-applied status): what else keeps the value from the print follows: a
    /// toggle it conflicts with, a toggle it waits for, and a print that does not apply the setting yet.
    /// </summary>
    public static string Status( PrintSettingStatus status )
    {
        var resolved = status.RefusedValue is { } refused ? ControlsText.Format( PrintSetupText.PrintSettingStateRefused, WrittenValue( refused ), Resolved( status ) ) : Resolved( status );
        return Notes( status ).Aggregate( resolved, ( text, note ) => ControlsText.Format( ControlsText.TwoPartDetail, text, note ) );
    }

    /// <summary>
    /// Issue #443 (engine-not-applied status, no fake effect): that the print does not apply the setting yet and which issue
    /// builds it, or that the setting changes only the interface; null for a setting the print applies.
    /// </summary>
    public static string? Effect( PrintSettingDefinition definition ) => definition.NotAppliedIssue is { } issue ? ControlsText.Format( PrintSetupText.PrintSettingStateNotApplied, issue )
        : definition.InterfaceOnly ? PrintSetupText.PrintSettingStateInterfaceOnly
        : null;

    /// <summary>
    /// What a command that stated a value says: the setting and its value as stored, and whether the print uses it or which
    /// issue it waits for. No print command states a setting that changes only the interface.
    /// </summary>
    public static string Stored( PrintSettingDefinition definition, PrintSettingValue value ) => definition.NotAppliedIssue is { } issue
        ? ControlsText.Format( PrintSetupText.PrintSettingStoredNotApplied, Label( definition ), Value( definition, value ), issue )
        : ControlsText.Format( PrintSetupText.PrintSettingStored, Label( definition ), Value( definition, value ) );

    /// <summary>
    /// Issue #587 (effective computed preview): what the print does with the setting's value together with the others,
    /// one sentence per line: the line height of the body text and how it was decided, the space between paragraphs, the
    /// stated space a spacing mode replaces, and what the style policy does to the book's own styles: at the minimum line
    /// height the line heights it raises and those it cannot compare, at the colour filter the shorthands that keep their
    /// colour, at the inline styles toggle the style attributes the print leaves out. Empty for a setting whose own status
    /// says everything.
    /// </summary>
    public static IEnumerable<string> Computed( PrintSettingStatus status )
    {
        var key = status.Definition.Key;
        if ( status.Paragraph is { } paragraph )
        {
            if ( PrintParagraphStyle.LineHeightKeys.Contains( key ) )
            {
                yield return LineHeight( paragraph );
            }
            else if ( Spacing( paragraph, key ) is { } spacing )
            {
                yield return spacing;
            }
        }

        if ( status.BookStyles is not { } styles )
        {
            yield break;
        }
        ( int Count, string Text )[] counted = key switch
        {
            PrintLineHeightFloor.SettingKey => [ ( styles.Raised, PrintSetupText.PrintSettingComputedRaised ), ( styles.NotRaised, PrintSetupText.PrintSettingComputedNotRaised ) ],
            PrintStylePolicy.ColorFilterKey => [ ( styles.NotFiltered, PrintSetupText.PrintSettingComputedNotFiltered ) ],
            _ => [ ( styles.StyleAttributesLeftOut, PrintSetupText.PrintSettingComputedStyleAttributesLeftOut ) ]
        };
        foreach ( var ( count, text ) in counted.Where( entry => entry.Count > 0 ) )
        {
            yield return ControlsText.Format( text, count );
        }
    }

    /// <summary>The line height of the body text in the print and which setting decided it.</summary>
    private static string LineHeight( PrintParagraphStyle paragraph )
    {
        var amount = paragraph.LineHeightAmount.ToString( CultureInfo.CurrentCulture );
        return paragraph.LineHeightRule switch
        {
            PrintLineHeightRule.Exact => ControlsText.Format( PrintSetupText.PrintSettingComputedExactLine, amount ),
            PrintLineHeightRule.Minimum => ControlsText.Format( PrintSetupText.PrintSettingComputedMinimumLine, amount ),
            PrintLineHeightRule.Book => ControlsText.Format( PrintSetupText.PrintSettingComputedBookLine, amount ),
            _ => ControlsText.Format( PrintSetupText.PrintSettingComputedNormalLine, amount )
        };
    }

    /// <summary>
    /// The space between paragraphs in the print, at a spacing mode or the blank line size; at the space before or after, that
    /// a spacing mode replaces it, or nothing while it applies.
    /// </summary>
    private static string? Spacing( PrintParagraphStyle paragraph, string key )
    {
        if ( PrintParagraphStyle.SpacingModeKeys.Contains( key ) )
        {
            return paragraph.Spacing switch
            {
                PrintParagraphSpacing.None => PrintSetupText.PrintSettingComputedNoSpacing,
                PrintParagraphSpacing.BlankLine => ControlsText.Format( PrintSetupText.PrintSettingComputedBlankLine, paragraph.BlankLineSize.ToString( CultureInfo.CurrentCulture ) ),
                _ => PrintSetupText.PrintSettingComputedStatedSpacing
            };
        }

        return paragraph.SpacingModeKey is { } mode && PrintSettingRegistry.Find( mode ) is { } toggle ? ControlsText.Format( PrintSetupText.PrintSettingComputedUnusedWhile, Label( toggle ) ) : null;
    }

    private static IEnumerable<string> Notes( PrintSettingStatus status )
    {
        if ( status.Conflict is { } conflict )
        {
            yield return ControlsText.Format( PrintSetupText.PrintSettingStateConflict, Label( conflict ) );
        }

        if ( status.WaitingFor is { } toggle )
        {
            yield return ControlsText.Format( PrintSetupText.PrintSettingStateWaitsFor, Label( toggle ) );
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
                PrintSettingStatusKind.Default => ControlsText.Format( PrintSetupText.PrintSettingStateInherited, effective ),
                PrintSettingStatusKind.BookCss => ControlsText.Format( PrintSetupText.PrintSettingStateFromBookCss, effective, Source( status.BookCss?.Source ?? PrintAuthorSource.StyleRule ) ),
                PrintSettingStatusKind.Device => ControlsText.Format( PrintSetupText.PrintSettingStateFromDevice, effective ),
                PrintSettingStatusKind.ExplicitEmpty => ControlsText.Format( PrintSetupText.PrintSettingStateExplicitEmpty, Inherited( status ) ),
                _ when !status.Overrides => PrintSetupText.PrintSettingStateStated,
                _ when status.Inherited.Origin == PrintSettingOrigin.Document
                    => ControlsText.Format( PrintSetupText.PrintSettingStateOverridesBookCss, Value( definition, status.Inherited.Value ) ),
                _ => ControlsText.Format( PrintSetupText.PrintSettingStateChanged, Value( definition, status.Inherited.Value ) )
            };
        }

        var stated = Value( definition, status.ProfileValue ?? status.Effective.Value );
        return status.Kind == PrintSettingStatusKind.Device
            ? ControlsText.Format( PrintSetupText.PrintSettingStateYieldsToDevice, effective, ToggleLabel( definition.YieldsToDeviceWhen ), stated )
            : ControlsText.Format( PrintSetupText.PrintSettingStateYieldsToBookCss, effective, ToggleLabel( definition.YieldsToDocumentWhen ), stated );
    }

    /// <summary>What the setting would inherit without the profile's value, and from where.</summary>
    private static string Inherited( PrintSettingStatus status )
    {
        var inherited = Value( status.Definition, status.Inherited.Value );
        return status.Inherited.Origin switch
        {
            PrintSettingOrigin.Document => ControlsText.Format( PrintSetupText.PrintSettingInheritedBookCss, inherited ),
            PrintSettingOrigin.Device => ControlsText.Format( PrintSetupText.PrintSettingInheritedDevice, inherited ),
            _ => ControlsText.Format( PrintSetupText.PrintSettingInheritedDefault, inherited )
        };
    }

    private static string Source( PrintAuthorSource source ) => source switch
    {
        PrintAuthorSource.PageRule => PrintSetupText.PrintSettingSourcePageRule,
        PrintAuthorSource.ParagraphRule => PrintSetupText.PrintSettingSourceParagraphRule,
        _ => PrintSetupText.PrintSettingSourceStyleRule
    };

    private static string ToggleLabel( string? key ) => key is not null && PrintSettingRegistry.Find( key ) is { } toggle ? Label( toggle ) : "";

    /// <summary>A value as a profile file wrote it, quoted on one line and at most <see cref="QuotedValueLength"/> characters; the file keeps it whole.</summary>
    public static string WrittenValue( string json )
    {
        var line = string.Join( ' ', json.Split( ( char[]? ) null, StringSplitOptions.RemoveEmptyEntries ) );
        return line.Length <= QuotedValueLength ? line : line[ .. ( QuotedValueLength - 1 ) ] + "…";
    }

    /// <summary>A choice as a person reads it: the translated token, or the name itself for a font family.</summary>
    public static string Choice( PrintSettingDefinition definition, string choice ) => definition.ChoicesAreNames || definition.Kind != PrintSettingKind.Choice
        ? choice
        : PrintSetupText.Lookup( ChoicePrefix + string.Concat( choice.Split( '-' ).Select( part => char.ToUpperInvariant( part[ 0 ] ) + part[ 1 .. ] ) ) );

    /// <summary>Margins by the name of their preset, or as custom ones (#416: "common named presets").</summary>
    public static string MarginName( PrintMarginPreset margins ) => margins.Id switch
    {
        "normal" => PrintSetupText.PrintMarginNormal,
        "narrow" => PrintSetupText.PrintMarginNarrow,
        "moderate" => PrintSetupText.PrintMarginModerate,
        "wide" => PrintSetupText.PrintMarginWide,
        "office-2003" => PrintSetupText.PrintMarginOffice2003,
        "word-mirrored" => PrintSetupText.PrintMarginWordMirrored,
        "mirrored-book" => PrintSetupText.PrintMarginMirroredBook,
        "book-compact" => PrintSetupText.PrintMarginBookCompact,
        "book-generous" => PrintSetupText.PrintMarginBookGenerous,
        "classical-ninths" => PrintSetupText.PrintMarginClassicalNinths,
        "thesis-bound" => PrintSetupText.PrintMarginThesisBound,
        "borderless" => PrintSetupText.PrintMarginBorderless,
        _ when margins.Id.StartsWith( MetricMargins, StringComparison.Ordinal ) => ControlsText.Format( PrintSetupText.PrintMarginMetric, margins.Id[ MetricMargins.Length .. ] ),
        _ => PrintSetupText.PrintMarginCustom
    };

    /// <summary>
    /// The exact edges of margins in <paramref name="unit"/> (#416: "exact values"): inside and outside where they mirror, one
    /// length where all are equal, and the parts of the page of a proportional preset, which has no length of its own.
    /// </summary>
    public static string MarginEdges( PrintMarginPreset margins, PaperUnit unit ) => margins.PageParts > 0
        ? Parts( margins, PrintSetupText.PrintMarginEdgesInParts )
        : Edges( margins, unit, margins.Mirrored ? PrintSetupText.PrintMarginEdgesMirrored : PrintSetupText.PrintMarginEdges );

    /// <summary>The same edges without their names, in the order top, right or outside, bottom, left or inside, as the V17 margin menu lists its presets.</summary>
    public static string MarginEdgesInOrder( PrintMarginPreset margins, PaperUnit unit ) => margins.PageParts > 0
        ? Parts( margins, PrintSetupText.PrintMarginPartsInOrder )
        : Edges( margins, unit, PrintSetupText.PrintMarginEdgesInOrder );

    private static string Parts( PrintMarginPreset margins, string format ) => ControlsText.Format( format, margins.Top, margins.Right, margins.Bottom, margins.Left, margins.PageParts );

    private static string Edges( PrintMarginPreset margins, PaperUnit unit, string format )
    {
        var symbol = PaperUnits.Symbol( unit );
        return !margins.Mirrored && margins.Top == margins.Right && margins.Top == margins.Bottom && margins.Top == margins.Left
            ? ControlsText.Format( PrintSetupText.PrintMarginEdgesEqual, Length( margins.Top ), symbol )
            : ControlsText.Format( format, Length( margins.Top ), Length( margins.Right ), Length( margins.Bottom ), Length( margins.Left ), symbol );

        decimal Length( long micrometers ) => PaperUnits.FromMicrometers( micrometers, unit );
    }

    /// <summary>Margins as one line: their name and their exact edges.</summary>
    public static string Margins( PrintMarginPreset margins, PaperUnit unit ) => ControlsText.Format( PrintSetupText.PrintMarginListed, MarginName( margins ), MarginEdges( margins, unit ) );

    /// <summary>A value as a person reads it, in the interface language and its number format.</summary>
    public static string Value( PrintSettingDefinition definition, PrintSettingValue value ) => value.Kind switch
    {
        PrintValueKind.Toggle => value.Flag ? PrintSetupText.PrintSettingOn : PrintSetupText.PrintSettingOff,
        PrintValueKind.Number => value.Number.ToString( CultureInfo.CurrentCulture ),
        _ when definition.Kind == PrintSettingKind.Paper && PaperCatalog.Resolve( value.Text ) is { } format => PaperName( format, PaperUnit.Millimeter ),
        _ when definition.Kind == PrintSettingKind.Device && DeviceProfileCatalog.Find( value.Text ) is { } device => device.Name,
        _ when definition.Kind == PrintSettingKind.Margins && PrintMargins.Find( value.Text ) is { } margins => Margins( margins, PaperUnit.Millimeter ),
        _ => value.Text.Length == 0 ? NoValue : Choice( definition, value.Text )
    };

    /// <summary>A catalog format by its name, or a custom one by its dimensions in <paramref name="unit"/>.</summary>
    private static string PaperName( PaperFormat format, PaperUnit unit ) =>
        format.IsCustom ? ControlsText.Format( PrintSetupText.PaperCustomName, Size( format, unit ) ) : format.Name;

    /// <summary>A format as a picker lists it: its name, dimensions in <paramref name="unit"/>, standard, and whether it is historical or a favorite.</summary>
    public static string Paper( PaperFormat format, PaperUnit unit, bool favorite )
    {
        var listed = format.IsCustom
            ? PaperName( format, unit )
            : ControlsText.Format( format.Historical ? PrintSetupText.PaperListedHistorical : PrintSetupText.PaperListed, format.Name, Size( format, unit ), format.Standard );
        return favorite ? ControlsText.Format( PrintSetupText.PaperListedFavorite, listed ) : listed;
    }

    /// <summary>A device as a picker lists it: its name and the screen it has in the role the setting names.</summary>
    public static string Device( DeviceProfile device, bool input ) => ( input ? device.Input : device.Output ) is not { } screen ? device.Name
        : screen is { WidthPixels: { } width, HeightPixels: { } height }
            ? ControlsText.Format( PrintSetupText.DeviceListed, device.Name, width, height, screen.PixelsPerInch )
            : ControlsText.Format( PrintSetupText.DeviceListedWithoutScreen, device.Name, screen.PixelsPerInch );

    private static string Size( PaperFormat format, PaperUnit unit ) => ControlsText.Format( PrintSetupText.PaperSize,
        PaperUnits.FromMicrometers( format.WidthMicrometers, unit ),
        PaperUnits.FromMicrometers( format.HeightMicrometers, unit ),
        PaperUnits.Symbol( unit ) );

    private static string SettingKey( PrintSettingDefinition definition ) => SettingPrefix + char.ToUpperInvariant( definition.Key[ 0 ] ) + definition.Key[ 1 .. ];
}
