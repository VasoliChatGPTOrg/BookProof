using System.Globalization;

namespace Vipl.BookProof.PrintModel;

/// <summary>What a print setting holds; the kind decides which values a profile accepts for it.</summary>
public enum PrintSettingKind
{
    Toggle, Number, Choice, Text, LongText, Paper, Margins, Device, File
}

/// <summary>The settings inspector's categories in display order. Transform rules are the profile's rule list.</summary>
public enum PrintSettingCategory
{
    PageSetup, Fonts, Paragraphs, Css, TextNormalization, Heuristics, StructureDetection, TransformRules, CoverAndMetadata, ContentsAndIndex, RunningMatter, SheetAndBinding,
    PdfSettings, Diagnostics
}

/// <summary>
/// The typed groups the categories form, one for each print ribbon of the V17 reference: page layout, typography,
/// preparation (normalization, heuristics, structure detection and the transform rules), book matter (cover and
/// metadata, contents and running matter) and output (sheet, PDF and diagnostics).
/// </summary>
public enum PrintSettingGroup
{
    PageLayout, Typography, Preparation, BookMatter, Output
}

/// <summary>Which group each category belongs to; every category belongs to exactly one.</summary>
public static class PrintSettingGroups
{
    public static PrintSettingGroup Of( PrintSettingCategory category ) => category switch
    {
        PrintSettingCategory.PageSetup => PrintSettingGroup.PageLayout,
        PrintSettingCategory.Fonts or PrintSettingCategory.Paragraphs or PrintSettingCategory.Css => PrintSettingGroup.Typography,
        PrintSettingCategory.TextNormalization or PrintSettingCategory.Heuristics or PrintSettingCategory.StructureDetection or PrintSettingCategory.TransformRules
            => PrintSettingGroup.Preparation,
        PrintSettingCategory.CoverAndMetadata or PrintSettingCategory.ContentsAndIndex or PrintSettingCategory.RunningMatter => PrintSettingGroup.BookMatter,
        PrintSettingCategory.SheetAndBinding or PrintSettingCategory.PdfSettings or PrintSettingCategory.Diagnostics => PrintSettingGroup.Output,
        _ => throw new ArgumentOutOfRangeException( nameof( category ), category, null )
    };

    /// <summary>The categories of a group in display order.</summary>
    public static IEnumerable<PrintSettingCategory> Categories( PrintSettingGroup group ) => Enum.GetValues<PrintSettingCategory>().Where( category => Of( category ) == group );
}

public enum PrintValueKind
{
    Toggle, Number, Text
}

/// <summary>One value of a print setting: a toggle, a number or a text. A choice, paper, preset, device or file is a text.</summary>
public readonly record struct PrintSettingValue
{
    private PrintSettingValue( PrintValueKind kind, bool flag, decimal number, string text )
    {
        Kind = kind;
        Flag = flag;
        Number = number;
        Text = text;
    }

    public PrintValueKind Kind { get; }
    public bool Flag { get; }
    public decimal Number { get; }
    public string Text { get; } = "";

    public static PrintSettingValue Of( bool flag ) => new( PrintValueKind.Toggle, flag, 0, "" );

    public static PrintSettingValue Of( decimal number ) => new( PrintValueKind.Number, false, number, "" );

    public static PrintSettingValue Of( string text ) => new( PrintValueKind.Text, false, 0, text );

    /// <summary>The value as an invariant text, for a file, a log or a comparison shown to a person.</summary>
    public override string ToString() => Kind switch
    {
        PrintValueKind.Toggle => Flag ? "true" : "false",
        PrintValueKind.Number => Number.ToString( CultureInfo.InvariantCulture ),
        _ => Text
    };
}

/// <summary>
/// A print setting: its stable key, category, kind, default and the values it accepts. A setting the book's own CSS can
/// state is marked, and may name the profile toggle that lets the document or the output device decide instead.
/// Choices are invariant tokens the interface translates, unless they are names such as font families; a setting may
/// have a help text in the interface catalog.
/// Issue #443 (engine-not-applied status, contextual dependencies, no fake effect): a setting the print does not apply
/// yet names the issue that builds it (<see cref="NotAppliedIssue"/>), and one that only changes how the interface shows
/// values says so (<see cref="InterfaceOnly"/>). A toggle may exclude another toggle (<see cref="Excludes"/>), and a
/// setting may take effect only while a toggle is on (<see cref="AppliesWhen"/>), or while another choice has one stated
/// value (<see cref="AppliesWhenChoice"/>), as the custom page range does (#418).
/// Issue #592 (installed-font selection): a choice of names may be open (<see cref="OpenChoices"/>), accepting any name
/// besides its listed choices, such as a font family installed on the system that prints.
/// </summary>
public sealed record PrintSettingDefinition( string Key,
    PrintSettingCategory Category,
    PrintSettingKind Kind,
    PrintSettingValue Default,
    ImmutableArray<string> Choices = default,
    decimal Minimum = 0,
    decimal Maximum = 0,
    decimal Step = 0,
    string Unit = "",
    bool DocumentCanSupply = false,
    string? YieldsToDocumentWhen = null,
    string? YieldsToDeviceWhen = null,
    bool ChoicesAreNames = false,
    bool HasHelp = false,
    int? NotAppliedIssue = null,
    bool InterfaceOnly = false,
    string? Excludes = null,
    string? AppliesWhen = null,
    string? AppliesWhenChoice = null,
    bool OpenChoices = false )
{
    /// <summary>The longest text a profile holds in one setting; a stylesheet or a description fits, a pasted book does not.</summary>
    public const int MaximumTextLength = 64 * 1024;

    /// <summary>The longest name an open choice accepts, such as the name of an installed font family.</summary>
    public const int MaximumNameLength = 256;

    /// <summary>Whether a print uses the setting: it changes the print, rather than waiting for an issue or changing only the interface.</summary>
    public bool Printed => NotAppliedIssue is null && !InterfaceOnly;

    public PrintValueKind ValueKind => Kind switch
    {
        PrintSettingKind.Toggle => PrintValueKind.Toggle,
        PrintSettingKind.Number => PrintValueKind.Number,
        _ => PrintValueKind.Text
    };

    /// <summary>
    /// Whether the profile may hold the value: the right kind, inside the range, one of the choices, a catalog paper
    /// format or custom size, a catalog device, or a text of a bounded length.
    /// </summary>
    public bool Accepts( PrintSettingValue value ) => value.Kind == ValueKind && Kind switch
    {
        PrintSettingKind.Number => value.Number >= Minimum && value.Number <= Maximum,
        PrintSettingKind.Choice => Choices.Contains( value.Text, StringComparer.Ordinal ) || ( OpenChoices && IsName( value.Text ) ),
        PrintSettingKind.Toggle => true,
        PrintSettingKind.Paper => PaperCatalog.Resolve( value.Text ) is not null,
        PrintSettingKind.Device => DeviceProfileCatalog.Find( value.Text ) is not null,
        _ => value.Text.Length <= MaximumTextLength
    };

    /// <summary>A name an open choice accepts besides its choices: one line of bounded length that is not only white space.</summary>
    private static bool IsName( string text ) => text.Trim().Length > 0 && text.Length <= MaximumNameLength && !text.Any( char.IsControl );
}

/// <summary>
/// Where a resolved setting's value comes from, strongest first except where a profile toggle hands the decision over.
/// The document is the book: the style rules and the <c>@page</c> rule of its author CSS and, for the binding edge, the page
/// progression of its package (#618; <see cref="PrintAuthorStyle"/>).
/// </summary>
public enum PrintSettingOrigin
{
    Profile, Document, Device, Default
}

public readonly record struct ResolvedPrintSetting( PrintSettingValue Value, PrintSettingOrigin Origin );

/// <summary>
/// Decides one setting's effective value. A value the profile states wins, including an explicit zero or empty text;
/// a setting the profile does not state inherits from the book's CSS where the setting can come from there, then from
/// the output device, then from the application default. A setting that names a hand-over toggle lets the document or
/// the device win over the profile while that toggle is on. The same inputs always give the same answer.
/// </summary>
public static class PrintSettingResolver
{
    /// <summary>Resolves a setting with what the book's author CSS states for it, from a style rule or the <c>@page</c> rule.</summary>
    public static ResolvedPrintSetting Resolve( PrintProfile profile, PrintSettingDefinition definition, PrintAuthorStyle author, PrintSettingValue? device = null ) =>
        Resolve( profile, definition, author.Value( definition.Key ), device );

    public static ResolvedPrintSetting Resolve( PrintProfile profile, PrintSettingDefinition definition, PrintSettingValue? document = null, PrintSettingValue? device = null )
    {
        var fromDocument = definition.DocumentCanSupply && document is { } stated && definition.Accepts( stated ) ? stated : ( PrintSettingValue? ) null;
        var fromDevice = device is { } offered && definition.Accepts( offered ) ? offered : ( PrintSettingValue? ) null;
        if ( fromDocument is { } documentFirst && HandsOver( profile, definition.YieldsToDocumentWhen ) )
            return new( documentFirst, PrintSettingOrigin.Document );
        if ( fromDevice is { } deviceFirst && HandsOver( profile, definition.YieldsToDeviceWhen ) )
            return new( deviceFirst, PrintSettingOrigin.Device );
        if ( profile.Values.TryGetValue( definition.Key, out var explicitValue ) )
            return new( explicitValue, PrintSettingOrigin.Profile );
        if ( fromDocument is { } inherited )
            return new( inherited, PrintSettingOrigin.Document );
        return fromDevice is { } fallback ? new( fallback, PrintSettingOrigin.Device ) : new( definition.Default, PrintSettingOrigin.Default );
    }

    private static bool HandsOver( PrintProfile profile, string? toggle ) => toggle is not null && PrintProfiles.Value( profile, toggle ).Flag;
}
