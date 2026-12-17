namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private void RegisterAnnotationCommands()
    {
        AnnotationCommands commands = new( () => Reader.ActiveAnnotations, () => Reader.SelectedAnnotation, () => ActiveBuffer is not null, UiText.Lookup );
        commands.Register( _commandRouter, Reader.AnnotateAsync, Reader.EditSelectedAnnotationAsync, Reader.RemoveSelectedAnnotationAsync, Reader.GoToSelectedAnnotationAsync );
        AnnotationDisplayCommands display = new( () => Reader.ActiveAnnotations, UiText.Lookup );
        display.Register( _commandRouter, Reader.RefreshAnnotationDisplayAsync );
    }

    private StackPanel AnnotationsPanelContent() => Reader.AnnotationsPanelContent();

    private Task ChangeAnnotationDisplayAsync( Func<AnnotationDisplay, AnnotationDisplay> change ) =>
        Reader.ChangeAnnotationDisplayAsync( change );

    private void RedrawSourceAnnotations()
    {
        foreach ( var editor in SourceAnnotations.Keys )
        {
            editor.TextArea.TextView.InvalidateLayer( SourceAnnotationMarkers.DrawLayer );
        }
    }

    private void UpdateAnnotationToggles()
    {
        foreach ( var control in Commands.GetValueOrDefault( AnnotationDisplayCommands.Show ) ?? [] )
        {
            control.Classes.Set( StudioClasses.PanelShown, State.AnnotationDisplay.Shown );
        }
    }

    private IBrush AnnotationBrush( string color ) => DesignTextBlock.AnnotationBrush( this, color );
}
