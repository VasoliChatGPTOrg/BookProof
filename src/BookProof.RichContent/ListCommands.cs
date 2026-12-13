using System.Collections.Immutable;
using Vipl.BookProof.Core;
using Vipl.BookProof.Core.Localization;
using Vipl.BookProof.Core.Markup;
using Vipl.BookProof.Modules;

namespace Vipl.BookProof.RichContent;

public sealed record ListTransform( ListEdit Operation, Func<bool> IsCurrent )
{
    public SourceStructureResult Apply( string source, int anchor, int active, CancellationToken cancellation ) =>
        SourceLists.Apply( source, anchor, active, Operation, cancellation );
}

public sealed class ListCommands( Func<RichContentSession?> current, Func<string?> editingUnavailable, Func<bool> itemsSelected,
    Func<string[], string?> elementsUnavailable, Func<string, string> text )
{
    public const string Bulleted = "list";
    public const string Numbered = "ordered-list";
    public const string Indent = "indent-list";
    public const string Outdent = "outdent-list";

    public static ImmutableArray<( string Id, string TitleKey, string Icon )> Definitions { get; } = [
        ( Bulleted, "BulletedList", "list" ),
        ( Numbered, "NumberedList", "ordered-list" ),
        ( Indent, "IndentListItems", "indent" ),
        ( Outdent, "OutdentListItems", "outdent" )
    ];

    public ImmutableArray<string> Register<T>( CommandRegistry<T> router, Func<ListTransform, Task> transform )
        where T : ICommandDeclaration => router.RegisterGroup( () =>
    {
        router.Register( Bulleted, () => Execute( ListEdit.Unordered ), () => CreationUnavailable( HtmlTags.UnorderedList ) );
        router.Register( Numbered, () => Execute( ListEdit.Ordered ), () => CreationUnavailable( HtmlTags.OrderedList ) );
        router.Register( Indent, () => Execute( ListEdit.Indent ), NestingUnavailable );
        router.Register( Outdent, () => Execute( ListEdit.Outdent ), NestingUnavailable );
        return;

        Task Execute( ListEdit edit ) => current()?.Prepare( edit ) is { } request ? transform( request ) : Task.CompletedTask;
    } );

    private string? Unavailable() => current() is null ? text( "WorkspaceNotIncluded" ) : editingUnavailable();

    private string? CreationUnavailable( string tag ) => Unavailable() ?? elementsUnavailable( [ tag, HtmlTags.ListItem ] );

    private string? NestingUnavailable() => Unavailable() ?? ( itemsSelected() ? null : ErrorText.SelectListItemsToChangeNesting );
}
