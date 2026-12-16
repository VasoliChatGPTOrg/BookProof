namespace Vipl.BookProof.Publishing;

/// <summary>
/// The existing command that settles each check of the publication dashboard (#465). The host resolves the IDs against its installed command handlers.
/// </summary>
public static class PublicationCheckCommands
{
    /// <summary>The command that exports the EPUB from the dashboard.</summary>
    public const string Export = "export";

    /// <summary>The command that settles the check, or null where nothing can be done from the dashboard.</summary>
    public static string? For( PublicationCheck check ) => check.Kind switch
    {
        PublicationCheckKind.Format => null,
        PublicationCheckKind.Drafts => check.Finding switch
        {
            PublicationFinding.PendingDrafts => "apply-drafts",
            PublicationFinding.InvalidDrafts => "drafts",
            _ => null
        },
        PublicationCheckKind.Cover => "book-cover",
        PublicationCheckKind.Contents => "toc",
        PublicationCheckKind.Validation => check.Finding == PublicationFinding.ValidationAwaitsDrafts ? "apply-drafts" : "validation",
        _ => "metadata"
    };
}
