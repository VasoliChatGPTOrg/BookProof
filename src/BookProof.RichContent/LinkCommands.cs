using System.Collections.Immutable;
using Vipl.BookProof.Modules;
using LinkEntry = ( string Id, string TitleKey, string Icon );

namespace Vipl.BookProof.RichContent;

/// <summary>A link and a cross-reference are both written at an editable content position.</summary>
public sealed class LinkCommands( Func<string?> editingUnavailable )
{
    public const string Link = "insert-link";
    public const string CrossReference = "insert-cross-reference";

    public static ImmutableArray<LinkEntry> Editing { get; } = [
        ( Link, "InsertOrEditLink", "link" )
    ];

    public static ImmutableArray<LinkEntry> References { get; } = [
        ( CrossReference, "RibbonCrossReference", "link" )
    ];

    public void Register<T>( CommandRegistry<T> router, Func<Task> link, Func<Task> crossReference ) where T : ICommandDeclaration
    {
        router.Register( Link, link, editingUnavailable );
        router.Register( CrossReference, crossReference, editingUnavailable );
    }
}
