using System.Runtime.CompilerServices;

namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private const string AnnotationsPane = "annotations";

    private readonly ConditionalWeakTable<RenderedDesignDocument, AnnotationSpan[]> _annotationSpans = [];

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

    private IBrush AnnotationBrush( string color ) =>
        this.FindResource( ActualThemeVariant, "Studio.Annotation." + char.ToUpperInvariant( color[ 0 ] ) + color[ 1 .. ] ) as IBrush ?? Brushes.Yellow;

    /// <summary>The annotations shown in a rendered document, by block, once per rendering.</summary>
    private AnnotationSpan[] AnnotationSpansOf( RenderedDesignDocument document ) => _annotationSpans.GetValue( document,
        rendered =>
    {
        if ( !State.AnnotationDisplay.Shown )
            return [];
        var buffer = rendered.Buffer;
        var annotations = ReadingAnnotations.In( State.Annotations, buffer.Side, buffer.Path, Session.BookFor( buffer.Side )?.Name ).ToArray();
        return annotations.Length == 0 ? [] : [ .. ReadingAnnotations.Spans( rendered.Model, buffer.Side, buffer.Path, annotations ) ];
    } );

    private void ApplyAnnotationMarks( RenderedDesignDocument document, int index, SelectableTextBlock display )
    {
        if ( display is DesignTextBlock block )
        {
            block.ShowAnnotations( index, AnnotationSpansOf( document ), AnnotationBrush );
        }
    }

    private void AddAnnotationNotes( DocumentFlowPanel flow, RenderedDesignDocument document ) =>
        flow.AddNotes( document, AnnotationSpansOf( document ), State.AnnotationDisplay, AnnotationBrush );
}
