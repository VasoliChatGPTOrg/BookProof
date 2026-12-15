using System.Collections.Immutable;
using Vipl.BookProof.Modules;
using ContentsEntry = ( string Id, string TitleKey, string Icon );

namespace Vipl.BookProof.EpubStructure;

public sealed record ContentsActions( Func<Task> Edit, Func<Task> Generate, Func<Task> PageList, Func<Task> Overview );

/// <summary>
/// The table of contents and the page list live in the navigation document, so those commands need one.
/// The structure overview reads the package and follows the rule for editable package metadata.
/// </summary>
public sealed class ContentsCommands( Func<string?> navigationUnavailable, Func<string?> packageUnavailable )
{
    private const string Edit = "toc";
    private const string Generate = "generate-toc";
    private const string PageList = "page-list";
    public const string Overview = "structure-overview";

    public static ImmutableArray<ContentsEntry> Pages { get; } = [
        ( PageList, "RibbonPageList", "bookmark" )
    ];

    public static ImmutableArray<ContentsEntry> Editing { get; } = [
        ( Edit, "EditTableOfContents", "outline" )
    ];

    public static ImmutableArray<ContentsEntry> Structure { get; } = [
        ( Overview, "StructureOverviewCommandTitle", "layers" )
    ];

    public static ImmutableArray<ContentsEntry> Generation { get; } = [
        ( Generate, "RibbonGenerateToc", "refresh" )
    ];

    public void Register<T>( CommandRegistry<T> router, ContentsActions actions ) where T : ICommandDeclaration
    {
        router.Register( Edit, actions.Edit, navigationUnavailable );
        router.Register( Generate, actions.Generate, navigationUnavailable );
        router.Register( PageList, actions.PageList, navigationUnavailable );
        router.Register( Overview, actions.Overview, packageUnavailable );
    }
}
