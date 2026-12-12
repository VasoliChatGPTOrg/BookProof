using Microsoft.Extensions.DependencyInjection;
using Vipl.BookProof.Core;
using Vipl.BookProof.Modules;
using Vipl.BookProof.Workspaces.Accessibility;

// #647 and #470: Accessibility starts on Validation and restores only the tabs it offers, independently of the shell.
var module = new AccessibilityWorkspaceModule();

using var enabled = ModuleComposition.Build( new ServiceCollection(), [ module ] );

var workspace = enabled.GetServices<WorkspaceDescriptor>().Single();

if ( workspace.Kind != WorkspaceKind.Accessibility || workspace.Mode != WorkMode.Edit || workspace.Arrangement != EditingArrangement.Validation ||
    !workspace.Tabs.SequenceEqual( [ StudioRibbonTab.Validation, StudioRibbonTab.Proofing, StudioRibbonTab.Epub, StudioRibbonTab.View ] ) ||
    !workspace.Optional.IsEmpty || WorkspaceCatalog.Ribbon( workspace, null ) != StudioRibbonTab.Validation ||
    WorkspaceCatalog.Ribbon( workspace, StudioRibbonTab.Compare ) != StudioRibbonTab.Validation ||
    WorkspaceCatalog.Ribbon( workspace, StudioRibbonTab.Proofing ) != StudioRibbonTab.Proofing )
    return 1;

Console.WriteLine( "PASS Accessibility opens on Validation and restores only its own tabs" );

// #647: omitting the workspace must remove the contribution from the next composition without affecting another window.
using var disabled = ModuleComposition.Build( new ServiceCollection(), [ module ], disabled: new HashSet<ModuleId> { module.Descriptor.Id } );

if ( disabled.GetServices<WorkspaceDescriptor>().Any() || !ReferenceEquals( workspace, enabled.GetRequiredService<WorkspaceDescriptor>() ) )
    return 1;

Console.WriteLine( "PASS Disabling Accessibility is local to one composition" );

Console.WriteLine( "2 passed; 0 failed." );

return 0;
