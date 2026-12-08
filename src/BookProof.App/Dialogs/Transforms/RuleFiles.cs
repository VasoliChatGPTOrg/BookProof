namespace Vipl.BookProof.App.Dialogs.Transforms;

/// <summary>
/// The rules files a rule editor imports and exports (#585): the owner's file pickers, its storage and the Core writer, so the
/// editor never touches a path itself. Each kind of rule editor states and reads its own rules file through the bounded codec of
/// that kind; a file of another kind or a damaged file is refused whole.
/// </summary>
/// <param name="Open">Lets the person choose a rules file; its name and text, or null when none was chosen.</param>
/// <param name="Save">Lets the person choose a destination and writes the text there; the file name, or null when none was chosen.</param>
internal sealed record RuleFiles( Func<Task<( string Name, string Text )?>> Open, Func<string, Task<string?>> Save );

/// <summary>
/// The V17 Text, CSS and HTML tab strip of the rule editors (#585): which kind the editor shows, and how the owner keeps the rules
/// shown, as a rules file of that kind, and opens the editor of the chosen kind once this one has closed.
/// </summary>
internal sealed record RuleKindTabs( AutomationStageKind Current, Action<AutomationStageKind, string> Switch );
