using System.Text.Json.Serialization;
using Vipl.BookProof.Preferences;

namespace Vipl.BookProof.Automation;

[ JsonSerializable( typeof( UserRuleLibrary ) ) ]
internal sealed partial class AutomationPreferenceJson : JsonSerializerContext;

/// <summary>
/// The person's text, CSS and HTML transform rules, kept beside the other preferences so every project can use them (#585,
/// owner decision of 2026-12-10: rule sets persist in the user data settings). A project keeps its own rules as before; a
/// project without rules of a kind starts from these. A missing or damaged file reads as no rules and never prevents startup.
/// </summary>
public sealed class RuleLibraryStore( string settingsPath )
{
    public const string SettingsFileName = "rules.json";

    private readonly PreferenceStore<UserRuleLibrary> _store = new( settingsPath, new(), AutomationPreferenceJson.Default.UserRuleLibrary );

    public string FilePath => _store.FilePath;

    public UserRuleLibrary Read() => _store.Read();

    /// <summary>Replaces the kept rules of one kind; returns whether the file was written.</summary>
    public bool Keep( Func<UserRuleLibrary, UserRuleLibrary> change ) => _store.TryUpdate( library => change( library ) );
}
