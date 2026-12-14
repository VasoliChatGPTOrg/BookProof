using System.Collections.Immutable;
using Vipl.BookProof.Modules;
using ImageEntry = ( string Id, string TitleKey, string Icon );

namespace Vipl.BookProof.RichContent;

public sealed record ImageActions( Func<Task> Edit, Func<Task> Align, Func<Task> Remove );

/// <summary>
/// Inserting needs an editable content position. Alignment also needs the image context of the ribbon,
/// and removal needs an image as the selected document object. The editing state is always reported first.
/// </summary>
public sealed class ImageCommands( Func<string?> editingUnavailable, Func<string?> contextUnavailable, Func<bool> imageSelected, Func<string, string> text )
{
    public const string Edit = "insert-image";
    public const string Align = "image-align";
    public const string Remove = "image-remove";

    public static ImmutableArray<ImageEntry> Editing { get; } = [
        ( Edit, "InsertOrEditImage", "image" )
    ];

    public static ImmutableArray<ImageEntry> Layout { get; } = [
        ( Align, "RibbonImageAlignment", "align-center" )
    ];

    public void Register<T>( CommandRegistry<T> router, ImageActions actions ) where T : ICommandDeclaration
    {
        router.Register( Edit, actions.Edit, editingUnavailable );
        router.Register( Align, actions.Align, () => editingUnavailable() ?? contextUnavailable() );
        router.Register( Remove, actions.Remove, () => editingUnavailable() ?? ( imageSelected() ? null : text( "SelectMatchingDocumentObject" ) ) );
    }
}
