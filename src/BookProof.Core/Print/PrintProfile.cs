namespace Vipl.BookProof.Core;

public enum PrintRuleKind
{
    Text, Css, Html
}

/// <summary>
/// One ordered transform rule of a profile. A text rule replaces literal text or a regular expression, a CSS rule sets a
/// declaration on a selector, an HTML rule renames the elements a selector matches. Rules run on the output copy only.
/// </summary>
public sealed record PrintTransformRule( PrintRuleKind Kind, bool Enabled, string Match, string Replacement, bool Regex = false );

/// <summary>
/// A named set of print and conversion settings. It holds only the values it states: a setting it does not state is
/// inherited, which is different from stating zero or an empty text. Settings of a newer application are kept as they
/// were read, so opening and saving a profile here never drops them. A profile holds no view state: the previewed page,
/// zoom and page count belong to the workspace.
/// </summary>
public sealed record PrintProfile( string Id,
    string Name,
    ImmutableDictionary<string, PrintSettingValue> Values,
    ImmutableArray<PrintTransformRule> Rules,
    ImmutableDictionary<string, string> Unknown )
{
    public bool Equals( PrintProfile? other ) => other is not null && Id == other.Id && Name == other.Name && Rules.SequenceEqual( other.Rules )
        && Same( Values, other.Values ) && Same( Unknown, other.Unknown );

    public override int GetHashCode() => HashCode.Combine( Id, Name, Values.Count, Rules.Length, Unknown.Count );

    private static bool Same<T>( ImmutableDictionary<string, T> left, ImmutableDictionary<string, T> right ) where T : IEquatable<T> =>
        left.Count == right.Count && left.All( entry => right.TryGetValue( entry.Key, out var value ) && value.Equals( entry.Value ) );
}

/// <summary>
/// The edits and questions a profile supports. Every edit returns a new profile and refuses a value the setting does
/// not accept, so a profile in memory is always one a file may hold.
/// </summary>
public static class PrintProfiles
{
    public const int MaximumNameLength = 60;
    public const int MaximumRules = 256;
    public const int MaximumRuleTextLength = 4096;

    public static string NewId() => Guid.NewGuid().ToString( "N" );

    /// <summary>A profile that states nothing: every setting inherits.</summary>
    public static PrintProfile Create( string id, string name ) =>
        new( id, name, ImmutableDictionary.Create<string, PrintSettingValue>( StringComparer.Ordinal ), [], ImmutableDictionary.Create<string, string>( StringComparer.Ordinal ) );

    /// <summary>The value the profile states for the setting, or the setting's default. The resolver adds the document and the device.</summary>
    /// <exception cref="ArgumentException">No setting has this key.</exception>
    public static PrintSettingValue Value( PrintProfile profile, string key ) => profile.Values.TryGetValue( key, out var stated ) ? stated : Definition( key ).Default;

    /// <summary>Whether the profile states the setting at all, whatever the value.</summary>
    public static bool States( PrintProfile profile, string key ) => profile.Values.ContainsKey( key );

    /// <summary>Whether the profile states a value other than the default; the inspector marks such a setting as changed.</summary>
    public static bool IsModified( PrintProfile profile, string key ) => profile.Values.TryGetValue( key, out var stated ) && stated != Definition( key ).Default;

    public static IEnumerable<string> Modified( PrintProfile profile ) => PrintSettingRegistry.All.Select( definition => definition.Key ).Where( key => IsModified( profile, key ) );

    /// <summary>States a value. Stating the default is still stating: it stops the document and the device from deciding.</summary>
    /// <exception cref="InvalidDataException">The setting does not accept the value; the message names the setting.</exception>
    public static PrintProfile Set( PrintProfile profile, string key, PrintSettingValue value )
    {
        if ( !Definition( key ).Accepts( value ) )
        {
            throw new InvalidDataException( ErrorText.Format( ErrorText.PrintSettingValueNotAccepted, key, value ) );
        }

        return profile with
        {
            Values = profile.Values.SetItem( key, value )
        };
    }

    /// <summary>Stops stating the setting, so it inherits again.</summary>
    public static PrintProfile Reset( PrintProfile profile, string key ) => profile with
    {
        Values = profile.Values.Remove( key )
    };

    /// <summary>Resets every setting of a category; resetting the rule category removes the rules.</summary>
    public static PrintProfile Reset( PrintProfile profile, PrintSettingCategory category ) => category == PrintSettingCategory.TransformRules
        ? profile with
        {
            Rules = []
        }
        : profile with
        {
            Values = profile.Values.RemoveRange( PrintSettingRegistry.In( category ).Select( definition => definition.Key ) )
        };

    /// <summary>Replaces the ordered rules.</summary>
    /// <exception cref="InvalidDataException">There are too many rules, or one is too long or of an unknown kind.</exception>
    public static PrintProfile WithRules( PrintProfile profile, ImmutableArray<PrintTransformRule> rules )
    {
        if ( rules.IsDefault || rules.Length > MaximumRules
            || rules.Any( rule => rule is null || !Enum.IsDefined( rule.Kind ) || rule.Match is null || rule.Replacement is null || rule.Match.Length > MaximumRuleTextLength
                || rule.Replacement.Length > MaximumRuleTextLength ) )
        {
            throw new InvalidDataException( ErrorText.ThePrintProfileRulesAreNotValid );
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
            throw new InvalidDataException( ErrorText.Format( ErrorText.ThePrintProfileNameIsNotValid, MaximumNameLength ) );
        }

        return trimmed;
    }

    private static PrintSettingDefinition Definition( string key ) => PrintSettingRegistry.Find( key ) ?? throw new ArgumentException( "Unknown print setting: " + key, nameof( key ) );
}
