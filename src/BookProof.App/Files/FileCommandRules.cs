namespace Vipl.BookProof.App.Files;

/// <summary>
/// Why Apply drafts, Save, Export or the validation report cannot run now. Apply, Save and Export commit the same
/// drafts: every modified buffer, whether its document tab is active, inactive or a stylesheet. A running write
/// blocks every file command, an invalid draft anywhere blocks all three by name, and only committed validation
/// results can block an export.
/// </summary>
internal static class FileCommandRules
{
    internal const string Apply = "apply-drafts";
    internal const string Save = "save";
    internal const string Export = "export";

    internal static string? Unavailable( string command, FileWrite? active, EditingSession session, ValidationCheck validation )
    {
        if ( WriteInProgress( active ) is { } writing )
            return writing;
        var project = session.Project;
        if ( command == Apply && !session.HasDrafts )
            return UiText.ThereAreNoModifiedDrafts;
        if ( command is Apply or Export && project.After is not { IsEpub: true } )
            return UiText.OpenARevisionEPUBFirst;
        if ( command == Save && project.Before is null && project.After is null && project.PdfContent.IsDefault )
            return UiText.OpenABookOrSourcePDFBeforeSavingA;
        if ( session.Buffers.FirstOrDefault( b => b is { Modified: true, Error: not null } ) is { } invalid )
        {
            return UiText.Format( UiText.FixOrDiscardTheInvalidDraftInBefore, invalid.Path, command switch
            {
                Save => UiText.BeforeSavingFragment,
                Export => UiText.BeforeExportingFragment,
                _ => UiText.BeforeApplyingFragment
            } );
        }

        if ( command == Export && !session.HasDrafts && validation.Failure is not null )
            return UiText.Format( UiText.ValidationExportRetryRequired, validation.Failure );
        if ( command == Export && !session.HasDrafts && validation.BlocksExport( project.Profile ) )
            return UiText.ValidationExportBlocked;
        return null;
    }

    /// <summary>The Save or Export block that error navigation can show: a source diagnostic first, then committed validation errors.</summary>
    internal static string? BlockingIssue( FileWrite? active, EditingSession session, ValidationCheck validation )
    {
        if ( session.Buffers.Any( buffer => buffer is { Modified: true, Diagnostic: not null } ) )
            return Unavailable( Save, active, session, validation );
        return session.Project.After is not null && !session.HasDrafts && validation.BlocksExport( session.Project.Profile ) ? Unavailable( Export, active, session, validation ) : null;
    }

    internal static string? ReportUnavailable( FileWrite? active, ValidationCheck validation ) => active is not null ? UiText.WaitForTheCurrentFileWriteToFinish
        : validation.Report is null ? UiText.OpenARevisionAndRunValidationBeforeExportingIts : null;

    private static string? WriteInProgress( FileWrite? active ) => active switch
    {
        FileWrite.Project => UiText.WaitForTheProjectSaveToFinish,
        FileWrite.Revision => UiText.WaitForTheEPUBExportToFinish,
        FileWrite.Report => UiText.WaitForTheReportExportToFinish,
        FileWrite.StyleLibrary => UiText.WaitForTheStyleLibraryExportToFinish,
        _ => null
    };
}
