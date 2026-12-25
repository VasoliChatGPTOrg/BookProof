using System.Text.Json;
using Vipl.BookProof.Projects.Localization;

namespace Vipl.BookProof.Projects;

public sealed partial class ReviewProject
{
    private static void RestoreWorkspace( ReviewProject project, string path, JsonElement? workspaceJson )
    {
        WorkspaceState? saved = null;
        switch ( workspaceJson )
        {
            case { ValueKind: JsonValueKind.Object } settings:
                try
                {
                    // A workspace that gives null for a member its annotation excludes is invalid as a whole; a single
                    // unreadable bookmark, annotation or proofing entry is dropped by its entry list.
                    saved = settings.Deserialize( ProjectReadOptions.GetTypeInfo<WorkspaceState>() );
                    if ( saved?.Version != WorkspaceState.CurrentVersion )
                    {
                        project.LoadWarnings.Add( ProjectsErrors.UnsupportedWorkspaceSettings );
                    }
                    else if ( saved.Docking is { } docking && ( docking.Version != WorkspaceDockingState.CurrentVersion || docking.Panes.Any( pane => !WorkspaceDockingState.KnownPane( pane.Key ) ) ) )
                    {
                        project.LoadWarnings.Add( ProjectsErrors.UnsupportedDockingSettings );
                    }
                    else if ( saved.LayoutPresets.Any( item => !Enum.IsDefined( item.Key ) || item.Value is null || item.Value.Version != WorkspaceLayoutPreset.CurrentVersion || item.Value.Docking is { } layoutDocking && layoutDocking.Version != WorkspaceDockingState.CurrentVersion ) )
                    {
                        project.LoadWarnings.Add( ProjectsErrors.UnsupportedSavedLayout );
                    }
                }
                catch ( JsonException )
                {
                    project.LoadWarnings.Add( ProjectsErrors.InvalidWorkspaceSettings );
                }
                break;
            case { ValueKind: not JsonValueKind.Null }:
                project.LoadWarnings.Add( ProjectsErrors.InvalidWorkspaceSettings );
                break;
        }

        project.ReplaceWorkspace( WorkspaceState.Restore( saved, project.Before, project.After, !project.PdfContent.IsDefault ) );
        if ( project.LoadWarnings.Count == 0 )
        {
            // With a warning the original file is protected as a whole.
            if ( saved is not null )
            {
                project.KeepUnreadEntries( workspaceJson!.Value );
            }

            return;
        }

        project.CompatibilitySourcePath = OutputFile.ResolveLinks( Path.GetFullPath( path ) );
        project.LoadWarnings.Add( ProjectsErrors.CompatibilityCopyRequired );
    }
}
