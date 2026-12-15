using Vipl.BookProof.Findings.Localization;

namespace Vipl.BookProof.App.Commands;

/// <summary>Localizes the Findings commands for the current catalog and ribbon.</summary>
internal static class ValidationCategoryMenu
{
    /// <summary>The menu choices in family order, each named by its category.</summary>
    internal static ( string Label, string Id )[] Choices() =>
        [ .. ValidationCategoryCommands.Commands.Select( command => ( command.Family is { } family ? FindingCaptions.Caption( family ) : FindingsText.AllCategories, command.Id ) ) ];

    internal static IEnumerable<CommandDefinition> Definitions() => ValidationCategoryCommands.Commands.Select( command => new CommandDefinition( command.Id,
        command.Family is { } family ? UiText.Format( UiText.ListOnlyValidationCategory, family ) : UiText.ListProblemsOfEveryCategory,
        ControlsText.Validation,
        Icon: "filter" ) );
}
