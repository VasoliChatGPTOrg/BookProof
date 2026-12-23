namespace Vipl.BookProof.Reading;

/// <summary>The color and the width of the reader's ink (#439). A choice applies to the drawing tool in use, or to the one used last.</summary>
public sealed class InkBrushCommands( InkBrushStore store, Func<InkTool> tool, Action changed, Action<string> report )
{
    public const string Settings = "ink-settings";

    /// <summary>The step of the width fields, in pixels.</summary>
    public const decimal WidthStep = .5m;
    public const string WidthIcon = "line-width";

    /// <summary>The colors that the ribbon offers. The settings take any other one.</summary>
    public static ImmutableArray<( string Id, Func<string> Label, string Color )> Colors { get; } =
    [
        ( "ink-color:amber", () => ReadingText.InkColorAmber, "#E9B64D" ),
        ( "ink-color:red", () => ReadingText.InkColorRed, "#E49A9A" ),
        ( "ink-color:blue", () => ReadingText.InkColorBlue, "#83B4FF" ),
        ( "ink-color:green", () => ReadingText.InkColorGreen, "#8DCBAA" )
    ];

    public static ImmutableArray<( string Id, string TitleKey, string Icon )> Definitions { get; } = [ ( Settings, nameof( ReadingText.InkSettings ), "palette" ) ];

    /// <summary>The brush of the tool in use.</summary>
    public InkBrush Current => store.Current.For( tool() );

    public void Register<T>( CommandRegistry<T> router, Func<InkBrushes, InkTool, Task<InkBrushes?>> ask, Func<string?> unavailable ) where T : ICommandDeclaration
    {
        router.Register( Settings,
            async () =>
            {
                if ( await ask( store.Current, tool() ) is { } brushes )
                {
                    Choose( brushes );
                }
            },
            unavailable );
        foreach ( var ( id, _, color ) in Colors )
        {
            router.Register( id, () => Choose( Current with
            {
                Color = color
            } ), unavailable );
        }
    }

    /// <summary>The look of a color on the ribbon and in the settings.</summary>
    internal static Border Swatch( IBrush color ) => new()
    {
        Background = color,
        Classes = { StudioClasses.AnnotationSwatch }
    };

    public void Choose( InkBrush brush ) => Choose( store.Current.With( tool(), brush ) );

    private void Choose( InkBrushes brushes )
    {
        if ( brushes == store.Current )
            return;
        if ( !store.Choose( brushes ) )
        {
            report( ReadingText.InkBrushNotSaved );
        }

        changed();
    }
}
