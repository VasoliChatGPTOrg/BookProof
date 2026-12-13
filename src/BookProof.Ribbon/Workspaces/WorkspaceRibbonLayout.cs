using Vipl.BookProof.Core;

namespace Vipl.BookProof.Ribbon.Workspaces;

/// <summary>Resolve an imported layout against this edition without changing its portable definition.</summary>
public sealed record WorkspaceRibbonLayout( WorkspaceDescriptor Descriptor, string? CustomTabId )
{
    public static WorkspaceRibbonLayout Restore( WorkspaceDescriptor basis, CustomWorkspace saved, IEnumerable<RibbonPage> pages )
    {
        var installed = pages.Select( page => page.Tab ).ToHashSet();
        var visible = saved.Tabs.Where( installed.Contains ).ToArray();
        var optional = saved.Optional.Where( installed.Contains ).ToArray();
        if ( visible.Length == 0 && optional.Length == 0 && saved.Ribbons.IsEmpty )
            return new( basis, null );

        var custom = saved.Ribbons.FirstOrDefault( ribbon => ribbon.Id == saved.InitialTab );
        var first = visible.FirstOrDefault( optional.FirstOrDefault( basis.First ) );
        // Keep the established View fallback. A layout that excludes View uses its own order.
        if ( Enum.TryParse<StudioRibbonTab>( saved.InitialTab, out var initial ) && visible.Contains( initial ) )
        {
            first = initial;
        }
        else if ( custom is null && ( visible.Contains( StudioRibbonTab.View ) || optional.Contains( StudioRibbonTab.View ) ) )
        {
            first = StudioRibbonTab.View;
        }
        else if ( visible.Length == 0 )
        {
            custom ??= saved.Ribbons.FirstOrDefault();
        }

        return new( basis with
        {
            Tabs = saved.Tabs,
            Optional = saved.Optional,
            First = first
        }, custom?.Id );
    }
}
