namespace Vipl.BookProof.App.Dialogs.Transforms;

/// <summary>
/// The rules files a rule editor imports and exports (#585): the owner's file pickers, its storage and the Core writer, so the
/// editor never touches a path itself. Each kind of rule editor states and reads its own rules file through the bounded codec of
/// that kind; a file of another kind or a damaged file is refused whole.
/// </summary>
/// <param name="Open">Lets the person choose a rules file; its name and text, or null when none was chosen.</param>
/// <param name="Save">Lets the person choose a destination and writes the text there; the file name, or null when none was chosen.</param>
internal sealed record RuleFiles( Func<Task<( string Name, string Text )?>> Open, Func<string, Task<string?>> Save );
