using Vipl.BookProof.Core;

namespace Vipl.BookProof.Shell;

/// <summary>
/// Why Apply drafts, Save, Export or the validation report cannot run now. Apply, Save and Export commit the same
/// drafts: every modified buffer, whether its document tab is active, inactive or a stylesheet. A running write
/// blocks every file command, an invalid draft anywhere blocks all three by name, and only committed validation
/// results can block an export.
/// </summary>
public sealed class FileCommandRules( Func<string, string> text, Func<string, object?[], string> format )
{
    public const string Apply = DraftCommands.Apply;
    public const string Save = ProjectFileCommands.Save;
    public const string Export = ProjectFileCommands.Export;

    internal string Absent => text( "WorkspaceNotIncluded" );

    internal string NoBlock => text( "NoBlockingSourceOrValidationErrorIsAvailable" );

    internal string? RemovalUnavailable( BookSide side, FileWrite? active, EditingSession session )
    {
        if ( session.BookFor( side ) is null )
            return text( "NoBookSelected" );
        if ( active is not null )
            return text( "WaitForTheCurrentFileWriteToFinish" );
        return side == BookSide.Original && session.Buffers.Any( buffer => buffer.Side == side && buffer.Modified )
            ? text( "ApplyOrDiscardTheBookDraftsBeforeRemovingIt" ) : null;
    }

    public string? Unavailable( string command, FileWrite? active, EditingSession session, ValidationCheck validation )
    {
        if ( WriteInProgress( active ) is { } writing )
            return writing;
        var project = session.Project;
        switch ( command )
        {
            case Apply when !session.HasDrafts:
                return text( "ThereAreNoModifiedDrafts" );
            case Apply or Export when project.After is not { IsEpub: true }:
                return text( "OpenARevisionEPUBFirst" );
            case Save when project.Before is null && project.After is null && project.PdfContent.IsDefault:
                return text( "OpenABookOrSourcePDFBeforeSavingA" );
        }
        if ( session.Buffers.FirstOrDefault( b => b is { Modified: true, Error: not null } ) is { } invalid )
        {
            return format( text( "FixOrDiscardTheInvalidDraftInBefore" ), [ invalid.Path, command switch
            {
                Save => text( "BeforeSavingFragment" ),
                Export => text( "BeforeExportingFragment" ),
                _ => text( "BeforeApplyingFragment" )
            } ] );
        }

        return command switch
        {
            Export when !session.HasDrafts && validation.Failure is not null => format( text( "ValidationExportRetryRequired" ), [ validation.Failure ] ),
            Export when !session.HasDrafts && validation.BlocksExport( project.Profile ) => text( "ValidationExportBlocked" ),
            _ => null
        };
    }

    /// <summary>The Save or Export block that error navigation can show: a source diagnostic first, then committed validation errors.</summary>
    public string? BlockingIssue( FileWrite? active, EditingSession session, ValidationCheck validation )
    {
        if ( session.Buffers.Any( buffer => buffer is { Modified: true, Diagnostic: not null } ) )
            return Unavailable( Save, active, session, validation );
        return session.Project.After is not null && !session.HasDrafts && validation.BlocksExport( session.Project.Profile ) ? Unavailable( Export, active, session, validation ) : null;
    }

    public string? ReportUnavailable( FileWrite? active, ValidationCheck validation ) => active is not null ? text( "WaitForTheCurrentFileWriteToFinish" )
        : validation.Report is null ? text( "OpenARevisionAndRunValidationBeforeExportingIts" ) : null;

    internal string? WriteInProgress( FileWrite? active ) => active switch
    {
        FileWrite.Project => text( "WaitForTheProjectSaveToFinish" ),
        FileWrite.Revision => text( "WaitForTheEPUBExportToFinish" ),
        FileWrite.Report => text( "WaitForTheReportExportToFinish" ),
        FileWrite.StyleLibrary => text( "WaitForTheStyleLibraryExportToFinish" ),
        null => null,
        _ => text( "WaitForTheCurrentFileWriteToFinish" )
    };
}
