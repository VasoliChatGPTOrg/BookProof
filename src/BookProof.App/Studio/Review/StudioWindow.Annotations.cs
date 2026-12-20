namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private void UpdateAnnotationToggles()
    {
        foreach ( var control in Commands.GetValueOrDefault( AnnotationDisplayCommands.Show ) ?? [] )
        {
            control.Classes.Set( StudioClasses.PanelShown, State.AnnotationDisplay.Shown );
        }
    }

    private IBrush AnnotationBrush( string color ) => DesignTextBlock.AnnotationBrush( this, color );
}
