namespace Vipl.BookProof.PrintModel;

/// <summary>A resolved page or sheet: its edges in whole micrometers as printed, the format and where the format came from.</summary>
public readonly record struct PrintPageSize( long WidthMicrometers, long HeightMicrometers, PaperFormat Format, PrintSettingOrigin Origin );

/// <summary>
/// The physical sizes a profile prints on. The trim is the profile's paper in its orientation, or the book's own page
/// size where the profile leaves the paper to the document. An output device changes the trim only while the profile
/// asks for a device-sized document: the device's fixed screen at its resolution then becomes a custom format. A device
/// never changes the sheet, and its pixels never change the resolution images are written at.
/// </summary>
public static class PrintPageSizes
{
    private const string PaperKey = "paper";
    private const string OrientationKey = "orientation";
    private const string OutputDeviceKey = "outputProfile";
    private const string SheetKey = "sheetPaper";
    private const string Landscape = "landscape", Portrait = "portrait";

    /// <summary>The settings read here, by key.</summary>
    public static ImmutableArray<string> SettingKeys { get; } = [ PaperKey, OrientationKey, OutputDeviceKey, SheetKey ];

    /// <summary>The setting that says how the paper of a paper setting lies: the trim and the sheet each have their own (#415: "orientation").</summary>
    public static string OrientationKeyOf( string paperKey ) => paperKey == SheetKey ? PrintImpositionSettings.SheetOrientationKey : OrientationKey;

    /// <summary>Whether an orientation lays the paper on its long edge.</summary>
    public static bool IsLandscape( PrintSettingValue orientation ) => orientation.Text == Landscape;

    /// <summary>The value an orientation setting states.</summary>
    public static PrintSettingValue Orientation( bool landscape ) => PrintSettingValue.Of( landscape ? Landscape : Portrait );

    /// <summary>The trim size of each page.</summary>
    /// <param name="profile">The print profile whose paper, orientation and output device settings are read.</param>
    /// <param name="documentPaper">The paper the book's CSS states, if any, as a catalog identifier or custom size.</param>
    /// <param name="documentOrientation">The orientation the book's CSS states, if any.</param>
    public static PrintPageSize Trim( PrintProfile profile, string? documentPaper = null, string? documentOrientation = null )
    {
        var definition = Definition( PaperKey );
        var paper = PrintSettingResolver.Resolve( profile, definition, Offered( documentPaper ), DeviceOffer( profile, definition ) );
        var orientation = PrintSettingResolver.Resolve( profile, Definition( OrientationKey ), Offered( documentOrientation ) );
        return Oriented( PaperCatalog.Resolve( paper.Value.Text )!, IsLandscape( orientation.Value ), paper.Origin );
    }

    /// <summary>The trim size of each page where the book's <c>@page</c> rule may state the paper and the orientation.</summary>
    public static PrintPageSize Trim( PrintProfile profile, PrintAuthorStyle author ) => Trim( profile, author.Value( PaperKey )?.Text, author.Value( OrientationKey )?.Text );

    /// <summary>The press sheet the pages are imposed on, always in its own portrait orientation.</summary>
    public static PrintPageSize Sheet( PrintProfile profile )
    {
        var sheet = PrintSettingResolver.Resolve( profile, Definition( SheetKey ) );
        return Oriented( PaperCatalog.Resolve( sheet.Value.Text )!, false, sheet.Origin );
    }

    /// <summary>
    /// What the output device offers a setting: the page of a device-sized document for the paper while the profile hands
    /// the paper to the device. Otherwise the device offers nothing, not even a fallback.
    /// </summary>
    public static PrintSettingValue? DeviceOffer( PrintProfile profile, PrintSettingDefinition definition ) =>
        definition is { Key: PaperKey, YieldsToDeviceWhen: { } toggle } && PrintProfiles.Value( profile, toggle ).Flag
                                                                        && DevicePaper( PrintProfiles.Value( profile, OutputDeviceKey ).Text ) is { } page
            ? PrintSettingValue.Of( page.Id )
            : null;

    /// <summary>The page a device-sized document has on this device, or null for a device without a fixed screen.</summary>
    public static PaperFormat? DevicePaper( string deviceId ) =>
        DeviceProfileCatalog.Find( deviceId )?.Output?.PhysicalSize is { } screen && PaperCatalog.IsCustomSize( screen.WidthMicrometers, screen.HeightMicrometers )
            ? PaperCatalog.Custom( screen.WidthMicrometers, screen.HeightMicrometers )
            : null;

    private static PrintPageSize Oriented( PaperFormat format, bool landscape, PrintSettingOrigin origin ) => landscape
        ? new( format.HeightMicrometers, format.WidthMicrometers, format, origin )
        : new( format.WidthMicrometers, format.HeightMicrometers, format, origin );

    private static PrintSettingValue? Offered( string? text ) => text is null ? null : PrintSettingValue.Of( text );

    private static PrintSettingDefinition Definition( string key ) => PrintSettingRegistry.Find( key )!;
}
