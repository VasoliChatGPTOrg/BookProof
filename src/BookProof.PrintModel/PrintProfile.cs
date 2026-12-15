namespace Vipl.BookProof.PrintModel;

public enum PrintRuleKind
{
    Text, Css, Html
}

/// <summary>
/// One ordered transform rule of a profile. A text rule replaces literal text or a regular expression, a CSS rule sets a
/// declaration on a selector, an HTML rule renames the elements a selector matches. Only text rules accept regex.
/// Rules run on the output copy only.
/// Fields a newer application wrote into the rule are kept with it and written back, but have no effect here.
/// </summary>
public sealed record PrintTransformRule( PrintRuleKind Kind, bool Enabled, string Match, string Replacement, bool Regex = false )
{
    /// <summary>The rule's fields this application does not know, by name, each as the JSON it was written with.</summary>
    public ImmutableDictionary<string, string> UnknownFields { get; init; } = PrintProfiles.NoUnknownFields;

    public bool Equals( PrintTransformRule? other ) => other is not null && Kind == other.Kind && Enabled == other.Enabled && Match == other.Match
        && Replacement == other.Replacement && Regex == other.Regex && PrintProfiles.SameEntries( UnknownFields, other.UnknownFields );

    public override int GetHashCode() => HashCode.Combine( Kind, Enabled, Match, Replacement, Regex, UnknownFields.Count );
}

/// <summary>
/// A named set of print and conversion settings. It holds only the values it states: a setting it does not state is
/// inherited, which is different from stating zero or an empty text. What a newer application wrote is kept as it was
/// read: settings the registry does not list, fields of the file beside its settings and rules, and fields of a rule. A
/// known setting whose written value this version does not accept is refused alone: it is kept as written but takes no
/// effect, so the setting inherits as if the profile did not state it. Opening and saving a profile here never drops
/// any of them, and <see cref="PrintProfileFile.Findings"/> reports each one.
/// A profile holds no view state: the previewed page, zoom and page count belong to the workspace.
/// </summary>
public sealed record PrintProfile( string Id, string Name, ImmutableDictionary<string, PrintSettingValue> Values, ImmutableArray<PrintTransformRule> Rules )
{
    /// <summary>The portable replacement image when the profile does not explicitly state a local cover path.</summary>
    public PrintProfileCoverAsset? EmbeddedCover { get; internal init; }

    /// <summary>The cover the profile supplies after giving precedence to a stated local-file field.</summary>
    public PrintProfileCoverAsset? EffectiveEmbeddedCover => Values.ContainsKey( PrintFrontMatter.CoverFileKey ) ? null : EmbeddedCover;

    /// <summary>The settings the registry does not list, by key, each as the JSON it was written with.</summary>
    public ImmutableDictionary<string, string> UnknownSettings { get; init; } = PrintProfiles.NoUnknownFields;

    /// <summary>The fields of the file beside its settings and rules that this application does not know, by name, as written.</summary>
    public ImmutableDictionary<string, string> UnknownFields { get; init; } = PrintProfiles.NoUnknownFields;

    /// <summary>
    /// The registry's settings whose written value this version does not accept, by key, each as the JSON it was written
    /// with. Issue #444 (invalid values): such a value is refused alone and the setting inherits, while the rest of the
    /// file loads; stating or resetting the setting replaces it. A key is never both here and among <see cref="Values"/>.
    /// </summary>
    public ImmutableDictionary<string, string> RefusedSettings { get; init; } = PrintProfiles.NoUnknownFields;

    public bool Equals( PrintProfile? other ) => other is not null && Id == other.Id && Name == other.Name && Rules.SequenceEqual( other.Rules )
        && PrintProfiles.SameEntries( Values, other.Values ) && PrintProfiles.SameEntries( UnknownSettings, other.UnknownSettings )
        && PrintProfiles.SameEntries( UnknownFields, other.UnknownFields ) && PrintProfiles.SameEntries( RefusedSettings, other.RefusedSettings )
        && Equals( EmbeddedCover, other.EmbeddedCover );

    public override int GetHashCode() => HashCode.Combine( Id, Name, Values.Count, Rules.Length, UnknownSettings.Count, UnknownFields.Count, RefusedSettings.Count, EmbeddedCover );
}

/// <summary>
/// The edits and questions a profile supports. Every edit returns a new profile and refuses a value the setting does
/// not accept, so a profile in memory is always one a file may hold.
/// </summary>
public static class PrintProfiles
{
    public const int MaximumNameLength = 60;
    public const int MaximumRules = 256;
    private const int MaximumRuleTextLength = 4096;

    /// <summary>No field kept for a newer application.</summary>
    internal static readonly ImmutableDictionary<string, string> NoUnknownFields = ImmutableDictionary.Create<string, string>( StringComparer.Ordinal );

    public static string NewId() => Guid.NewGuid().ToString( "N" );

    /// <summary>A profile that states nothing: every setting inherits.</summary>
    public static PrintProfile Create( string id, string name ) => new( id, name, ImmutableDictionary.Create<string, PrintSettingValue>( StringComparer.Ordinal ), [] );

    /// <summary>The value the profile states for the setting, or the setting's default. The resolver adds the document and the device.</summary>
    /// <exception cref="ArgumentException">No setting has this key.</exception>
    public static PrintSettingValue Value( PrintProfile profile, string key ) => profile.Values.TryGetValue( key, out var stated ) ? stated : Definition( key ).Default;

    /// <summary>Whether the profile states the setting at all, whatever the value.</summary>
    public static bool States( PrintProfile profile, string key ) => profile.Values.ContainsKey( key );

    /// <summary>Whether the profile states the setting or holds a refused value for it, so that a reset would change the profile.</summary>
    public static bool Holds( PrintProfile profile, string key ) => profile.Values.ContainsKey( key ) || profile.RefusedSettings.ContainsKey( key )
        || key == PrintFrontMatter.CoverFileKey && ( profile.EmbeddedCover is not null || profile.UnknownFields.ContainsKey( PrintProfileFile.EmbeddedCoverField ) );

    /// <summary>Whether the profile states a value other than the default; the inspector marks such a setting as changed.</summary>
    public static bool IsModified( PrintProfile profile, string key ) => profile.Values.TryGetValue( key, out var stated ) && stated != Definition( key ).Default
        || key == PrintFrontMatter.CoverFileKey && profile.EffectiveEmbeddedCover is not null;

    public static IEnumerable<string> Modified( PrintProfile profile ) => PrintSettingRegistry.All.Select( definition => definition.Key ).Where( key => IsModified( profile, key ) );

    /// <summary>
    /// States a value. Stating the default is still stating: it stops the document and the device from deciding. A value
    /// the file held for the setting that this version refused is replaced.
    /// </summary>
    /// <exception cref="InvalidDataException">The setting does not accept the value; the message names the setting.</exception>
    public static PrintProfile Set( PrintProfile profile, string key, PrintSettingValue value )
    {
        if ( !Definition( key ).Accepts( value ) )
        {
            throw new InvalidDataException( ErrorText.Format( PrintModelText.PrintSettingValueNotAccepted, key, value ) );
        }

        return profile with
        {
            Values = profile.Values.SetItem( key, value ),
            RefusedSettings = profile.RefusedSettings.Remove( key )
        };
    }

    /// <summary>
    /// States a value as a person edits it. Issue #443 (contextual dependencies) and #448 (mutually exclusive no-space and
    /// blank-line modes): switching on a toggle that excludes another switches that one off in the same change, so an edit
    /// never asks the print for both. A profile file keeps what it states; the inspector reports such a conflict instead.
    /// </summary>
    /// <exception cref="InvalidDataException">The setting does not accept the value; the message names the setting.</exception>
    public static PrintProfile Edit( PrintProfile profile, string key, PrintSettingValue value )
    {
        var edited = Set( profile, key, value );
        if ( Definition( key ).Excludes is not { } excluded || !value.Flag || !Value( edited, excluded ).Flag )
            return edited;
        return Definition( excluded ).Default.Flag ? Set( edited, excluded, PrintSettingValue.Of( false ) ) : Reset( edited, excluded );
    }

    /// <summary>Keeps a value the file holds for a known setting that the setting does not accept, as written; the setting inherits.</summary>
    internal static PrintProfile Refuse( PrintProfile profile, string key, string writtenValue ) => profile with
    {
        Values = profile.Values.Remove( key ),
        RefusedSettings = profile.RefusedSettings.SetItem( key, writtenValue )
    };

    /// <summary>Stops stating the setting, so it inherits again; a refused value the file held for it goes too.</summary>
    public static PrintProfile Reset( PrintProfile profile, string key ) => profile with
    {
        Values = profile.Values.Remove( key ),
        RefusedSettings = profile.RefusedSettings.Remove( key ),
        EmbeddedCover = key == PrintFrontMatter.CoverFileKey ? null : profile.EmbeddedCover,
        UnknownFields = key == PrintFrontMatter.CoverFileKey ? profile.UnknownFields.Remove( PrintProfileFile.EmbeddedCoverField ) : profile.UnknownFields
    };

    /// <summary>Resets every setting of a category, with the refused values the file held for them; resetting the rule category removes the rules.</summary>
    public static PrintProfile Reset( PrintProfile profile, PrintSettingCategory category )
    {
        return category switch
        {
            PrintSettingCategory.TransformRules => profile with
            {
                Rules = []
            },
            PrintSettingCategory.CoverAndMetadata => ClearSettings( Reset( profile, PrintFrontMatter.CoverFileKey ) ),
            _ => ClearSettings( profile )
        };

        PrintProfile ClearSettings( PrintProfile current )
        {
            string[] keys = [ .. PrintSettingRegistry.In( category ).Select( definition => definition.Key ) ];
            return current with
            {
                Values = current.Values.RemoveRange( keys ),
                RefusedSettings = current.RefusedSettings.RemoveRange( keys )
            };
        }
    }

    /// <summary>
    /// Resets every category of a group, so its settings inherit again; resetting preparation also removes the rules. What a
    /// newer application wrote stays, because this application cannot tell which group it belongs to.
    /// </summary>
    public static PrintProfile Reset( PrintProfile profile, PrintSettingGroup group ) => PrintSettingGroups.Categories( group ).Aggregate( profile, Reset );

    /// <summary>Attaches a portable cover and returns to the inherited local-file setting.</summary>
    /// <exception cref="InvalidDataException">The label or image is not accepted as a profile cover.</exception>
    public static PrintProfile WithEmbeddedCover( PrintProfile profile, string name, ImmutableArray<byte> bytes ) =>
        Reset( profile, PrintFrontMatter.CoverFileKey ) with
        {
            EmbeddedCover = PrintProfileCoverAsset.Read( name, bytes ) ?? throw new InvalidDataException( PrintModelText.PrintProfileEmbeddedCoverNotValid )
        };

    /// <summary>Replaces the ordered rules.</summary>
    /// <exception cref="InvalidDataException">There are too many rules, or one is too long or of an unknown kind.</exception>
    public static PrintProfile WithRules( PrintProfile profile, ImmutableArray<PrintTransformRule> rules )
    {
        if ( rules.IsDefault || rules.Length > MaximumRules
            || rules.Any( rule => rule is not { Match.Length: <= MaximumRuleTextLength, Replacement.Length: <= MaximumRuleTextLength } || !Enum.IsDefined( rule.Kind ) ) )
        {
            throw new InvalidDataException( PrintModelText.ThePrintProfileRulesAreNotValid );
        }

        return profile with
        {
            Rules = rules
        };
    }

    /// <summary>The name as kept: trimmed and bounded.</summary>
    /// <exception cref="InvalidDataException">The name is empty or too long.</exception>
    public static string ValidName( string? name )
    {
        var trimmed = name?.Trim() ?? "";
        if ( trimmed.Length is 0 or > MaximumNameLength || trimmed.Any( char.IsControl ) )
        {
            throw new InvalidDataException( ErrorText.Format( PrintModelText.ThePrintProfileNameIsNotValid, MaximumNameLength ) );
        }

        return trimmed;
    }

    /// <summary>Whether two keyed collections hold the same values under the same keys, whatever their order.</summary>
    internal static bool SameEntries<T>( ImmutableDictionary<string, T> left, ImmutableDictionary<string, T> right ) where T : IEquatable<T> =>
        left.Count == right.Count && left.All( entry => right.TryGetValue( entry.Key, out var value ) && value.Equals( entry.Value ) );

    private static PrintSettingDefinition Definition( string key ) => PrintSettingRegistry.Find( key ) ?? throw new ArgumentException( ErrorText.Format( PrintModelText.PrintSettingUnknown, key ), nameof( key ) );
}
