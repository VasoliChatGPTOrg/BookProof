using System.Collections.Immutable;
using Vipl.BookProof.Modules;

namespace Vipl.BookProof.Proofing;

/// <summary>The host supplies the editors. The project view owns their availability and the live check state.</summary>
public sealed record ProofingEditors(
    Func<Task> Options,
    Func<Task> Rules,
    Func<Task> Replacements,
    Func<Task> Autocorrect,
    Func<Task> Languages,
    Func<Task> Dictionaries,
    Func<Task> Import,
    Func<Task> Export,
    Func<string, Task> AddTerm,
    Func<Task> Ignores );

public sealed class ProofingSettingsCommands( Func<ProofingSession?> current, Func<bool> writing, Func<string?> selectionUnavailable, Func<string, string> text )
{
    public const string Options = "proof-options";
    public const string Live = "proof-live";
    public const string Rules = "proof-rules";
    public const string Replacements = "autocorrect-list";
    public const string Autocorrect = "autocorrect-options";
    public const string Languages = "manage-languages";
    public const string Dictionaries = "manage-dictionaries";
    public const string Import = "import-dictionary";
    public const string Export = "export-dictionary";
    public const string ProjectWord = "add-project-word";
    public const string PersonalWord = "add-personal-word";
    public const string Ignores = "manage-ignore";

    public static ImmutableArray<( string Id, string TitleKey, string Icon )> Preferences { get; } = [
        ( Options, "RibbonProofingOptions", "settings" ),
        ( Live, "RibbonLiveCheck", "accept" ),
        ( Rules, "RibbonProofingRules", "list" ),
        ( Replacements, "RibbonAutocorrectReplacementLists", "list" ),
        ( Autocorrect, "RibbonAutocorrectOptions", "settings" ),
        ( Languages, "RibbonManageLanguages", "languages" ),
        ( Dictionaries, "RibbonManageDictionaries", "dictionary" )
    ];

    public static ImmutableArray<( string Id, string TitleKey, string Icon )> Files { get; } = [
        ( Import, "RibbonImport", "download" ),
        ( Export, "RibbonExport", "upload" )
    ];

    public static ImmutableArray<( string Id, string TitleKey, string Icon )> Terms { get; } = [
        ( ProjectWord, "RibbonProjectDictionary", "plus" ),
        ( PersonalWord, "RibbonPersonalDictionary", "plus" )
    ];

    public static ImmutableArray<( string Id, string TitleKey, string Icon )> Exceptions { get; } = [
        ( Ignores, "RibbonManageIgnoreList", "skip" )
    ];

    public ImmutableArray<string> Register<T>( CommandRegistry<T> router, ProofingEditors editors, Action clearLiveResults )
        where T : ICommandDeclaration => router.RegisterGroup( () =>
    {
        router.Register( Options, editors.Options, ProjectUnavailable );
        router.Register( Live, () => current()?.ToggleLive( clearLiveResults ), ProjectUnavailable );
        router.Register( Rules, editors.Rules, ProjectUnavailable );
        router.Register( Replacements, editors.Replacements, ProjectUnavailable );
        router.Register( Autocorrect, editors.Autocorrect, ProjectUnavailable );
        router.Register( Languages, editors.Languages, ProjectUnavailable );
        router.Register( Dictionaries, editors.Dictionaries, ProjectUnavailable );
        router.Register( Import, editors.Import, ProjectUnavailable );
        router.Register( Export, editors.Export, ExportUnavailable );
        router.Register( ProjectWord, () => editors.AddTerm( ProjectWord ), TermUnavailable );
        router.Register( PersonalWord, () => editors.AddTerm( PersonalWord ), TermUnavailable );
        router.Register( Ignores, editors.Ignores, ProjectUnavailable );
    } );

    private string? ProjectUnavailable() => ProofingSession.Unavailable( current(), text );

    private string? TermUnavailable() => ProjectUnavailable() ?? selectionUnavailable();

    private string? ExportUnavailable() => writing() ? text( "WaitForTheCurrentFileWriteToFinish" ) : ProjectUnavailable();
}
