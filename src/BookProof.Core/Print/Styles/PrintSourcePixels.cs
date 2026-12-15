using System.Globalization;
using System.Text.RegularExpressions;

namespace Vipl.BookProof.Core;

/// <summary>
/// Issue #417 (input device profile, V17 mockup "Legacy interpretation of device-relative units"): the pixels of a book
/// made for one reading device, read as that device's pixels instead of CSS reference pixels. A device screen of 168 pixels
/// per inch makes a 168px length one inch on paper, where CSS would make it 1.75 inches. Every <c>px</c> length the book's
/// stylesheets and kept style attributes state is written as the CSS pixels of the same physical length; text in quotes and
/// <c>url()</c> stays as written. Only a profile that states a device other than <see cref="ReferenceDeviceId"/> changes
/// the book's pixels, so the default print keeps CSS pixels. Sizes that follow the profile's base size (#447) keep their
/// proportion to the body text instead, and HTML size attributes such as an image's <c>width</c> stay CSS pixels.
/// </summary>
/// <param name="PixelsPerInch">The resolution of the device the book was made for.</param>
public sealed partial record PrintSourcePixels( decimal PixelsPerInch )
{
    /// <summary>The key of the input device profile.</summary>
    public const string SettingKey = DeviceProfileCatalog.InputSettingKey;

    /// <summary>The device that stands for CSS as written: its pixels stay CSS reference pixels.</summary>
    public const string ReferenceDeviceId = "default";

    /// <summary>The CSS reference pixel: 96 to the inch.</summary>
    private const decimal ReferencePixelsPerInch = 96;

    private const string PixelUnit = "px";

    /// <summary>How the book's pixels are read for a profile, or null where they stay CSS pixels.</summary>
    public static PrintSourcePixels? Read( PrintProfile profile )
    {
        ArgumentNullException.ThrowIfNull( profile );
        var device = PrintProfiles.Value( profile, SettingKey ).Text;
        return PrintProfiles.States( profile, SettingKey ) && device != ReferenceDeviceId && DeviceProfileCatalog.Find( device )?.Input is { } screen && screen.PixelsPerInch > 0
            ? new( screen.PixelsPerInch )
            : null;
    }

    /// <summary>A declared value with each of its pixel lengths written as the CSS pixels of the same physical length.</summary>
    public string Reinterpret( string value )
    {
        ArgumentNullException.ThrowIfNull( value );
        return PixelLength().Replace( value, match => match.Groups[ "kept" ].Success ? match.Value : CssPixels( match.Groups[ "number" ].Value ) );
    }

    private string CssPixels( string number ) =>
        ( decimal.Parse( number, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture ) * ReferencePixelsPerInch / PixelsPerInch )
        .ToString( "0.####", CultureInfo.InvariantCulture ) + PixelUnit;

    [ GeneratedRegex( """(?<kept>"(?:[^"\\]|\\.)*"|'(?:[^'\\]|\\.)*'|url\([^)]*\))|(?<![\w.#-])(?<number>[+-]?(?:\d+\.?\d*|\.\d+))px(?![\w-])""",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant ) ]
    private static partial Regex PixelLength();
}
