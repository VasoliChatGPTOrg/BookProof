using Vipl.BookProof.Core;
using Vipl.BookProof.PrintModel;
using Vipl.BookProof.Ribbon;

namespace Vipl.BookProof.Workspaces.Print;

/// <summary>The five V17 pages share the Core command layouts and setting categories with the inspector (#442).</summary>
internal static class PrintRibbon
{
    private const int HeaderOrder = 80;
    private const int SectionInterval = 10;

    internal static StudioRibbonTab Tab( PrintSettingGroup group ) => group switch
    {
        PrintSettingGroup.PageLayout => StudioRibbonTab.PageLayout,
        PrintSettingGroup.Typography => StudioRibbonTab.Typesetting,
        PrintSettingGroup.Preparation => StudioRibbonTab.Preparation,
        PrintSettingGroup.BookMatter => StudioRibbonTab.BookMatter,
        PrintSettingGroup.Output => StudioRibbonTab.PrintOutput,
        _ => throw new ArgumentOutOfRangeException( nameof( group ) )
    };

    internal static WorkspaceRibbon Create( PrintRibbonLayout layout, Func<string, string> text )
    {
        var tab = Tab( layout.Group );
        var page = new RibbonPage<PrintRibbonLayout>( tab, HeaderOrder, () => text( "PrintTab" + tab ), layout );
        return new( page, [ .. layout.Sections.Select( Section ) ] );

        RibbonSection Section( PrintRibbonGroupLayout group, int index ) =>
            new( tab, group.Section.ToString(), ( index + 1 ) * SectionInterval, () => Content( group, text ) );
    }

    private static RibbonGroupContent Content( PrintRibbonGroupLayout group, Func<string, string> text )
    {
        var rows = group.Rows.Select( row => new RibbonRow( [ .. row.Select( Control ) ] ) );
        return new( text( "PrintGroup" + group.Section ), group.Priority,
            [ .. group.Large.Select( Control ), new RibbonColumn( [ .. rows ] ) ] );
    }

    private static RibbonControl<PrintRibbonPlacement> Control( PrintRibbonPlacement placement ) => new( placement );
}
