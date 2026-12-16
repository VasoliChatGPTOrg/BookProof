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

    /// <summary>Gives a Design block the marks of the annotations on its text, in display offsets.</summary>
    private void ApplyAnnotationMarks( RenderedDesignDocument document, int index, SelectableTextBlock display )
    {
        if ( display is not DesignTextBlock block )
            return;
        block.Annotations = [ .. AnnotationSpansOf( document )
            .Where( span => span.BlockIndex == index )
            .Select( span =>
            {
                var start = DesignTextSelection.DisplayOffset( display, span.Start );
                return new AnnotationMark( start, DesignTextSelection.DisplayOffset( display, span.End ) - start, span.Annotation.Kind, AnnotationBrush( span.Annotation.Color ) );
            } ) ];
    }

    /// <summary>Places each note of a rendered document beside the first block of its text and sizes the note margins.</summary>
    private void AddAnnotationNotes( DocumentFlowPanel flow, RenderedDesignDocument document )
    {
        var display = State.AnnotationDisplay;
        foreach ( var span in AnnotationSpansOf( document ).Where( span => !string.IsNullOrWhiteSpace( span.Annotation.Note ) ).DistinctBy( span => span.Annotation.Id ) )
        {
            if ( document.Blocks.GetValueOrDefault( span.BlockIndex ) is { } block )
            {
                flow.MarginNotes.Add( new( block, span.Annotation.Note!, AnnotationBrush( span.Annotation.Color ) ) );
            }
        }

        flow.NoteMargin = ( display.Shown ? display.Margin : AnnotationMargin.None, display.MarginWidth );
    }
}
