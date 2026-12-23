using Vipl.BookProof.DocumentSurfaces;

namespace Vipl.BookProof.Reading;

/// <summary>Supplies the current reader, active surface and shared command controls for the reading ribbon.</summary>
public interface IReadingFieldHost
{
    WorkspaceState State { get; }
    ReadingPreferences Preferences { get; }
    INameScope Names { get; }

    /// <summary>The brush that the ink fields show and change.</summary>
    InkBrushCommands Ink { get; }

    void RegisterRefresh( Action refresh );

    ScrollViewer? Scroll( BookSide side );

    /// <summary>The reader moves on, so what a jump showed no longer holds the reading place (#414).</summary>
    void EndReveal( BookSide side );

    Task ChooseReadingAsync( ReadingPreferences reading );

    Task ChangeAnnotationDisplayAsync( Func<AnnotationDisplay, AnnotationDisplay> change );

    void ShowCommandToggle( string id, bool active );

    IBrush AnnotationBrush( string color );

    Button ChoiceTrigger( string label, Flyout flyout, Func<string> current );

    Button Cmd( string id, string label, string? icon = null, bool checkable = false );
}
