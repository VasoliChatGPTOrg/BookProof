using Vipl.BookProof.Shell;

namespace Vipl.BookProof.App;

/// <summary>
/// The existing command that settles each check of the publication dashboard (#465). The checks concern several
/// modules, so the application names their commands for the dashboard dialog and the publication panel.
/// </summary>
internal static class PublicationCheckCommands
{
    /// <summary>The command that exports the EPUB from the dashboard.</summary>
    internal const string Export = FileCommandRules.Export;

    /// <summary>The command that settles the check, or null where nothing can be done from the dashboard.</summary>
    internal static string? For( PublicationCheck check ) => check.Kind switch
    {
        PublicationCheckKind.Format => null,
        PublicationCheckKind.Drafts => check.Finding switch
        {
            PublicationFinding.PendingDrafts => FileCommandRules.Apply,
            PublicationFinding.InvalidDrafts => "drafts",
            _ => null
        },
        PublicationCheckKind.Cover => "book-cover",
        PublicationCheckKind.Contents => "toc",
        PublicationCheckKind.Validation => check.Finding == PublicationFinding.ValidationAwaitsDrafts ? FileCommandRules.Apply : "validation",
        _ => "metadata"
    };
}
