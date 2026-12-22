namespace Vipl.BookProof.App.Tests;

// #667 and #676. One class per area of the application, so a run can choose the areas it needs with the filter of the standard runner.

/// <summary>The window as a whole: commands, ribbon, docking, layouts, files, language and settings.</summary>
public sealed partial class ShellChecks : GuiSuite;

/// <summary>Editing the text of a book in Design and in Code.</summary>
public sealed partial class EditingChecks : GuiSuite;

/// <summary>Named styles, book design, fonts and contrast.</summary>
public sealed partial class StyleChecks : GuiSuite;

/// <summary>Finding a place in a book: contents, files, bookmarks, search and history.</summary>
public sealed partial class NavigationChecks : GuiSuite;

/// <summary>Reading: columns, annotations, settings and right-to-left books.</summary>
public sealed partial class ReadingChecks : GuiSuite;

/// <summary>Comparing two books and deciding their changes.</summary>
public sealed partial class ReviewChecks : GuiSuite;

/// <summary>Books and scans that follow each other.</summary>
public sealed partial class SynchronizationChecks : GuiSuite;

/// <summary>Findings, validation, spelling and typography.</summary>
public sealed partial class ProofingChecks : GuiSuite;

/// <summary>Preparation of a book for print: rules, detection and reviewed changes.</summary>
public sealed partial class PreparationChecks : GuiSuite;

/// <summary>The print workspace: settings, preview, output and publication.</summary>
public sealed partial class PrintChecks : GuiSuite;

/// <summary>Citations, bibliography, editions, locators and Zotero.</summary>
public sealed partial class ReferenceChecks : GuiSuite;
