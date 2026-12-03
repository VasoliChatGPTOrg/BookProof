using System.Text.Json;

namespace Vipl.BookProof.Core;

public sealed partial class ReviewProject
{
    private static void RestoreWorkspace( ReviewProject project, string path, JsonElement? workspaceJson )
    {
        WorkspaceState? saved = null;
        if ( workspaceJson is { ValueKind: JsonValueKind.Object } settings )
        {
            try
            {
                saved = settings.Deserialize<WorkspaceState>( ProjectReadOptions );
                if ( saved?.Version != WorkspaceState.CurrentVersion )
                {
                    project.LoadWarnings.Add( ErrorText.UnsupportedWorkspaceSettings );
                }
                else if ( saved.Docking is { } docking && ( docking.Version != WorkspaceDockingState.CurrentVersion || docking.Panes?.Any( pane => !WorkspaceDockingState.KnownPane( pane.Key ) ) == true ) )
                {
                    project.LoadWarnings.Add( ErrorText.UnsupportedDockingSettings );
                }
                else if ( saved.LayoutPresets?.Any( item => !Enum.IsDefined( item.Key ) || item.Value is null || item.Value.Version != WorkspaceLayoutPreset.CurrentVersion || item.Value.Docking is { } layoutDocking && layoutDocking.Version != WorkspaceDockingState.CurrentVersion ) == true )
                {
                    project.LoadWarnings.Add( ErrorText.UnsupportedSavedLayout );
                }
            }
            catch ( JsonException )
            {
                project.LoadWarnings.Add( ErrorText.InvalidWorkspaceSettings );
            }
        }
        else if ( workspaceJson is { ValueKind: not JsonValueKind.Null } )
        {
            project.LoadWarnings.Add( ErrorText.InvalidWorkspaceSettings );
        }

        project.ReplaceWorkspace( WorkspaceState.Restore( saved, project.Before, project.After, !project.PdfContent.IsDefault ) );
        if ( project.LoadWarnings.Count > 0 )
        {
            project.CompatibilitySourcePath = OutputFile.ResolveLinks( Path.GetFullPath( path ) );
            project.LoadWarnings.Add( ErrorText.CompatibilityCopyRequired );
        }
    }
}
