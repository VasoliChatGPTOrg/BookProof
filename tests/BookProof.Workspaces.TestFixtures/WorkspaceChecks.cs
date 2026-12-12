using Microsoft.Extensions.DependencyInjection;
using Vipl.BookProof.Core;
using Vipl.BookProof.Modules;

namespace Vipl.BookProof.Workspaces.TestFixtures;

/// <summary>Checks the layout supplied by a single package against the saved project contract, without Studio or a second workspace.</summary>
public static class WorkspaceChecks
{
    // #647 and #412: each built-in layout preserves the full edition and its persisted tab selections when packaged.
    public static int Run( IBookProofModule module, WorkspaceDescriptor expected )
    {
        using var enabled = ModuleComposition.Build( new ServiceCollection(), [ module ] );
        var layout = enabled.GetServices<WorkspaceDescriptor>().Single();
        var kind = expected.Kind;
        if ( layout.Kind != kind || layout.Arrangement != expected.Arrangement || layout.Mode != expected.Mode ||
            WorkspaceCatalog.Ribbon( layout, null ) != expected.First || layout.First != expected.First || !layout.Tabs.SequenceEqual( expected.Tabs ) || !layout.Optional.SequenceEqual( expected.Optional ) )
            return Fail( "The packaged layout changed the built-in workspace" );
        Console.WriteLine( $"PASS {kind} preserves the built-in layout and tab order" );

        // #430 and #470: check the original shell invariants even when only this package is built.
        var validates = kind is WorkspaceKind.Structure or WorkspaceKind.Review or WorkspaceKind.Publishing or WorkspaceKind.Accessibility or WorkspaceKind.Automation;
        var offersValidation = kind is WorkspaceKind.Print or WorkspaceKind.Compare;
        if ( !layout.Tabs.Contains( layout.First ) || !layout.Tabs.Contains( StudioRibbonTab.View ) ||
            layout.Tabs.Concat( layout.Optional ).Distinct().Count() != layout.Tabs.Length + layout.Optional.Length ||
            layout.Mode != WorkspaceCatalog.ModeFor( kind ) || layout.Offers( StudioRibbonTab.Compare ) != ( layout.Mode == WorkMode.Compare ) ||
            layout.Tabs.Contains( StudioRibbonTab.Validation ) != validates || layout.Optional.Contains( StudioRibbonTab.Validation ) != offersValidation )
            return Fail( "The workspace violates the shared ribbon contract" );
        Console.WriteLine( $"PASS {kind} satisfies shared ribbon and validation rules" );

        foreach ( var tab in Enum.GetValues<StudioRibbonTab>() )
        {
            var normalized = WorkspaceTabs.NormalizeRibbon( tab );
            var restored = expected.Offers( normalized ) ? normalized : expected.First;
            if ( WorkspaceCatalog.Ribbon( layout, tab ) != restored )
                return Fail( $"The workspace restored an unexpected tab for {tab}" );
        }
        Console.WriteLine( $"PASS {kind} restores offered tabs and falls back to its initial tab" );

        // #647: a reduced composition cannot retain this package's contribution or change another host.
        using var disabled = ModuleComposition.Build( new ServiceCollection(), [ module ], disabled: new HashSet<ModuleId> { module.Descriptor.Id } );
        if ( disabled.GetServices<WorkspaceDescriptor>().Any() || !ReferenceEquals( layout, enabled.GetRequiredService<WorkspaceDescriptor>() ) )
            return Fail( "Workspace registration escaped its composition" );
        Console.WriteLine( $"PASS {kind} is independently removable" );
        Console.WriteLine( "4 passed; 0 failed." );
        return 0;
    }

    private static int Fail( string message )
    {
        Console.Error.WriteLine( $"FAIL {message}" );
        return 1;
    }
}
