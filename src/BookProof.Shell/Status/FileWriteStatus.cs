using Vipl.BookProof.Core;

namespace Vipl.BookProof.Shell.Status;

/// <summary>The status label and the save and export commands share the active write and its last failure.</summary>
public sealed class FileWriteStatus( FileWriteState writes, IReadOnlyDictionary<string, List<Control>> commands, Func<string, string?> unavailable )
{
    public ( string Label, string Help, bool Failed ) ProjectStatus( EditingSession session, bool hasPath )
    {
        var failure = writes.FailureFor( FileWrite.Project );
        var dirty = session.Dirty || session.HasDrafts;
        var copy = session.Project.RequiresCompatibilityCopy;
        var label = writes.Active == FileWrite.Project ? ShellText.Saving : failure is not null ? ShellText.SaveFailed
            : dirty ? ShellText.Unsaved : copy && !hasPath ? ShellText.CompatibilityCopy : ShellText.Saved;
        var changes = session.CaptureChanges();
        var help = failure ?? ( copy ? string.Join( " ", session.Project.LoadWarnings )
            : changes.Drafts.Length > 0 ? ControlsText.Format( ShellText.ProjectHasPendingDraftsHelp, changes.Drafts.Length, changes.InvalidDrafts )
            : dirty ? ShellText.ProjectUnsavedHelp : ShellText.ProjectSavedHelp );
        return ( label, help, failure is not null );
    }

    public void Refresh( EditingSession session, bool hasPath, TextBlock saveLabel, StatusAnnouncer announcer )
    {
        var status = ProjectStatus( session, hasPath );
        saveLabel.Text = status.Label;
        saveLabel.Classes.Set( StudioClasses.FileError, status.Failed );
        Explain( saveLabel, status.Help );
        if ( status.Failed )
        {
            announcer.Announce( AnnouncementTopic.Save, ShellText.SaveFailed );
        }

        var compatibilityCopy = session.Project.RequiresCompatibilityCopy;
        UpdateWriteButtons( "save", FileWrite.Project,
            ControlsText.Save, ShellText.Saving, ShellText.RetryProjectSave,
            compatibilityCopy ? ShellText.CompatibilitySaveHelp : ShellText.ProjectSaveHelp );
        UpdateWriteButtons( "export", FileWrite.Revision, ControlsText.ExportEPUB, ShellText.ExportingEPUB, ShellText.RetryEpubExport, ShellText.EpubExportHelp );
    }

    private void UpdateWriteButtons( string id, FileWrite kind, string ready, string writing, string retry, string instructions )
    {
        var reason = unavailable( id );
        var error = writes.FailureFor( kind );
        var busy = writes.Active == kind;
        var label = busy ? writing : error is not null ? retry : ready;
        var help = reason ?? ( error is not null ? ControlsText.Format( ShellText.FileWriteRetryHelp, error ) : instructions );
        var name = kind == FileWrite.Project ? ControlsText.Format( ShellText.ProjectSaveCommandName, label ) : label;
        foreach ( var control in commands.GetValueOrDefault( id ) ?? [] )
        {
            control.IsEnabled = reason is null;
            control.Classes.Set( StudioClasses.FileError, error is not null && !busy );
            Describe( control, name, help );
            var caption = ( control as Button )?.Content switch
            {
                TextBlock text => text,
                StackPanel row => row.Children.OfType<TextBlock>().LastOrDefault(),
                // A menu row keeps its icon and name beside the shortcut.
                Grid row => row.Children.OfType<StackPanel>().FirstOrDefault()?.Children.OfType<TextBlock>().LastOrDefault(),
                _ => null
            };
            caption?.Text = label;
        }
    }
}
