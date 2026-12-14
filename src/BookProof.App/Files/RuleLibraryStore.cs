namespace Vipl.BookProof.App.Files;

/// <summary>The rule editors' last kept rules of each kind, as rules file texts; a kind never kept is null.</summary>
internal sealed record UserRuleLibrary( string? Text = null, string? Css = null, string? Html = null );

/// <summary>
/// The person's text, CSS and HTML transform rules, kept beside the other preferences so every project can use them (#585,
/// owner decision of 2026-12-10: rule sets persist in the user data settings). A project keeps its own rules as before; a
/// project without rules of a kind starts from these. A missing or damaged file reads as no rules and never prevents startup.
/// </summary>
internal sealed class RuleLibraryStore( string settingsPath )
{
    internal const string SettingsFileName = "rules.json";

    private readonly PreferenceStore<UserRuleLibrary> _store = new( settingsPath, new(), PreferenceJson.Default.UserRuleLibrary );

    internal string FilePath => _store.FilePath;

    internal UserRuleLibrary Read() => _store.Read();

    /// <summary>Replaces the kept rules of one kind; returns whether the file was written.</summary>
    internal bool Keep( Func<UserRuleLibrary, UserRuleLibrary> change ) => _store.TryUpdate( library => change( library ) );
}
