using System.Globalization;
using System.Resources;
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
    public FileCommandRules() : this( Lookup, ControlsText.Format )
    {
    }

    private static string Lookup( string key ) => ShellText.Resources.GetString( key, CultureInfo.CurrentUICulture )
        ?? ControlsText.Resources.GetString( key, CultureInfo.CurrentUICulture )
        ?? throw new MissingManifestResourceException( key );

    public const string Apply = DraftCommands.Apply;
    public const string Save = ProjectFileCommands.Save;
    public const string Export = ProjectFileCommands.Export;

    internal string Absent => text( nameof( ShellText.WorkspaceNotIncluded ) );

    internal string NoBlock => text( nameof( ShellText.NoBlockingSourceOrValidationErrorIsAvailable ) );

    internal string? RemovalUnavailable( BookSide side, FileWrite? active, EditingSession session )
    {
        if ( session.BookFor( side ) is null )
            return text( nameof( ControlsText.NoBookSelected ) );
        if ( active is not null )
            return text( nameof( ShellText.WaitForTheCurrentFileWriteToFinish ) );
        return side == BookSide.Original && session.Buffers.Any( buffer => buffer.Side == side && buffer.Modified )
            ? text( nameof( ShellText.ApplyOrDiscardTheBookDraftsBeforeRemovingIt ) ) : null;
    }

    public string? Unavailable( string command, FileWrite? active, EditingSession session, ValidationCheck validation )
    {
        if ( WriteInProgress( active ) is { } writing )
            return writing;
        var project = session.Project;
        switch ( command )
        {
            case Apply when !session.HasDrafts:
                return text( nameof( ShellText.ThereAreNoModifiedDrafts ) );
            case Apply or Export when project.After is not { IsEpub: true }:
                return text( nameof( ControlsText.OpenARevisionEPUBFirst ) );
            case Save when project.Before is null && project.After is null && project.PdfContent.IsDefault:
                return text( nameof( ShellText.OpenABookOrSourcePDFBeforeSavingA ) );
        }
        if ( session.Buffers.FirstOrDefault( b => b is { Modified: true, Error: not null } ) is { } invalid )
        {
            return format( text( nameof( ShellText.FixOrDiscardTheInvalidDraftInBefore ) ),
                [ invalid.Path,
                    command switch
            {
                Save => text( nameof( ShellText.BeforeSavingFragment ) ),
                Export => text( nameof( ShellText.BeforeExportingFragment ) ),
                _ => text( nameof( ShellText.BeforeApplyingFragment ) )
            } ] );
        }

        return command switch
        {
            Export when !session.HasDrafts && validation.Failure is not null => format( text( nameof( ShellText.ValidationExportRetryRequired ) ), [ validation.Failure ] ),
            Export when !session.HasDrafts && validation.BlocksExport( project.Profile ) => text( nameof( ShellText.ValidationExportBlocked ) ),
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

    public string? ReportUnavailable( FileWrite? active, ValidationCheck validation ) => active is not null ? text( nameof( ShellText.WaitForTheCurrentFileWriteToFinish ) )
        : validation.Report is null ? text( nameof( ShellText.OpenARevisionAndRunValidationBeforeExportingIts ) ) : null;

    internal string? WriteInProgress( FileWrite? active ) => active switch
    {
        FileWrite.Project => text( nameof( ShellText.WaitForTheProjectSaveToFinish ) ),
        FileWrite.Revision => text( nameof( ShellText.WaitForTheEPUBExportToFinish ) ),
        FileWrite.Report => text( nameof( ShellText.WaitForTheReportExportToFinish ) ),
        FileWrite.StyleLibrary => text( nameof( ShellText.WaitForTheStyleLibraryExportToFinish ) ),
        null => null,
        _ => text( nameof( ShellText.WaitForTheCurrentFileWriteToFinish ) )
    };
}
