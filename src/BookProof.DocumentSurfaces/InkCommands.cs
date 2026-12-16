using InkMode = Vipl.BookProof.DocumentSurfaces.DesignInkController.InkMode;

namespace Vipl.BookProof.DocumentSurfaces;

/// <summary>All surfaces share one active drawing tool. Toggling that tool returns to text selection.</summary>
public sealed class InkCommands( DesignInkController input )
{
    private const string Pen = "ink-pen";
    private const string Pencil = "ink-pencil";
    private const string Marker = "ink-marker";
    private const string Eraser = "ink-eraser";

    public static ImmutableArray<( string Id, string TitleKey, string Icon )> Definitions { get; } = [
        ( Pen, "InkPenCommandTitle", "edit" ),
        ( Pencil, "InkPencilCommandTitle", "edit" ),
        ( Marker, "InkMarkerCommandTitle", "text-color" ),
        ( Eraser, "InkEraserCommandTitle", "trash" )
    ];

    public void Register<T>( CommandRegistry<T> router, Func<string?> unavailable ) where T : ICommandDeclaration
    {
        router.Register( Pen, () => input.ToggleInkMode( InkMode.Pen ), unavailable );
        router.Register( Pencil, () => input.ToggleInkMode( InkMode.Pencil ), unavailable );
        router.Register( Marker, () => input.ToggleInkMode( InkMode.Marker ), unavailable );
        router.Register( Eraser, () => input.ToggleInkMode( InkMode.Eraser ), unavailable );
    }

    public static string? Active( InkMode? mode ) => mode switch
    {
        null => null,
        InkMode.Pen => Pen,
        InkMode.Pencil => Pencil,
        InkMode.Marker => Marker,
        InkMode.Eraser => Eraser,
        _ => throw new ArgumentOutOfRangeException( nameof( mode ) )
    };
}
