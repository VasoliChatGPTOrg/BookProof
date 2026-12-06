using System.Runtime.CompilerServices;
using Vipl.BookProof.App.Dialogs.Notes;

namespace Vipl.BookProof.App;

/// <summary>
/// The reader's annotations: highlights, underlines and notes on source ranges, owned by the project and never written into the
/// book. Each change is one Undo step; Design and Code draw them, the annotations tool lists, filters and opens them, and notes
/// can stand in the margins beside the reading text.
/// </summary>
public sealed partial class StudioWindow
{
    private const string AnnotationsPane = "annotations";

    /// <summary>How far one margin command widens or narrows the note margins.</summary>
    private const double AnnotationMarginStep = 40;

    private readonly ConditionalWeakTable<RenderedDesignDocument, AnnotationSpan[]> _annotationSpans = [];
    private ListBox? _annotationList;
    private TextBox? _annotationFilter;

    private ReadingAnnotation? SelectedAnnotation => ( _annotationList?.SelectedItem as ViewChoice<ReadingAnnotation> )?.Value;

    private void RegisterAnnotationCommands()
    {
        _commandRouter.Register( "annotate-highlight", () => AnnotateAsync( AnnotationKind.Highlight ), AnnotationSourceUnavailable );
        _commandRouter.Register( "annotate-underline", () => AnnotateAsync( AnnotationKind.Underline ), AnnotationSourceUnavailable );
        _commandRouter.Register( "annotate-note", () => AnnotateAsync( AnnotationKind.Note ), AnnotationSourceUnavailable );
        _commandRouter.Register( "annotation-edit", EditSelectedAnnotationAsync, SelectedAnnotationUnavailable );
        _commandRouter.Register( "annotation-remove", RemoveSelectedAnnotationAsync, SelectedAnnotationUnavailable );
        _commandRouter.Register( "annotation-go", GoToSelectedAnnotationAsync, SelectedAnnotationUnavailable );
        _commandRouter.Register( "annotations-show", () => ChangeAnnotationDisplayAsync( display => display with
        {
            Shown = !display.Shown
        } ) );
        foreach ( var margin in Enum.GetValues<AnnotationMargin>() )
        {
            _commandRouter.Register( "annotation-margin-" + margin.ToString().ToLowerInvariant(), () => ChangeAnnotationDisplayAsync( display => display with
            {
                Margin = margin
            } ) );
        }

        _commandRouter.Register( "annotation-margin-wider", () => ChangeAnnotationDisplayAsync( display => display with
        {
            MarginWidth = Math.Min( AnnotationDisplay.MaximumMarginWidth, display.MarginWidth + AnnotationMarginStep )
        } ) );
        _commandRouter.Register( "annotation-margin-narrower", () => ChangeAnnotationDisplayAsync( display => display with
        {
            MarginWidth = Math.Max( AnnotationDisplay.MinimumMarginWidth, display.MarginWidth - AnnotationMarginStep )
        } ) );
    }

    private string? AnnotationSourceUnavailable() => ActiveBuffer is null ? UiText.SelectTextToAnnotate : null;

    private string? SelectedAnnotationUnavailable() => SelectedAnnotation is null ? UiText.SelectAnAnnotation : null;

    /// <summary>Marks the selected text of the active resource; a note first asks for its text and color, and cancelling adds nothing.</summary>
    private async Task AnnotateAsync( AnnotationKind kind )
    {
        var input = PeekContentSelection();
        var buffer = input.Source.Buffer;
        var expected = State.Annotations;
        var annotation = ReadingAnnotations.Create( kind,
            kind == AnnotationKind.Underline ? "blue" : "yellow",
            buffer.Side,
            buffer.Path,
            input.Source.Text,
            input.Range.Anchor,
            input.Range.Active,
            null,
            Session.BookFor( buffer.Side )?.Name );
        if ( kind == AnnotationKind.Note )
        {
            if ( await Dialogs.AnnotationNoteAsync( this, annotation.Excerpt, null, annotation.Color ).ConfigureAwait(false) is not { } choice || expected != State.Annotations )
                return;
            annotation = annotation with
            {
                Note = string.IsNullOrWhiteSpace( choice.Note ) ? null : choice.Note.Trim(),
                Color = choice.Color
            };
        }

        await ChangeAnnotationsAsync( expected, expected.Add( annotation ), annotation.Id, UiText.Format( UiText.AnnotationAdded, annotation.Excerpt ) ).ConfigureAwait(false);
    }

    private async Task EditSelectedAnnotationAsync()
    {
        var annotation = SelectedAnnotation!;
        var expected = State.Annotations;
        if ( await Dialogs.AnnotationNoteAsync( this, annotation.Excerpt, annotation.Note, annotation.Color ).ConfigureAwait(false) is not { } choice || expected != State.Annotations )
            return;
        var edited = ReadingAnnotations.Edit( expected,
            annotation.Id,
            item => item with
            {
                Note = choice.Note,
                Color = choice.Color,
                Kind = string.IsNullOrWhiteSpace( choice.Note ) || item.Kind != AnnotationKind.Highlight ? item.Kind : AnnotationKind.Note
            } );
        await ChangeAnnotationsAsync( expected, edited, annotation.Id, UiText.Format( UiText.AnnotationEdited, annotation.Excerpt ) ).ConfigureAwait(false);
    }

    private Task RemoveSelectedAnnotationAsync()
    {
        var annotation = SelectedAnnotation!;
        var expected = State.Annotations;
        return ChangeAnnotationsAsync( expected, [ .. expected.Where( item => item.Id != annotation.Id ) ], null, UiText.Format( UiText.AnnotationRemoved, annotation.Excerpt ) );
    }

    /// <summary>Opens the annotation's resource and selects its text where it is now; text that is gone is reported, not guessed.</summary>
    private async Task GoToSelectedAnnotationAsync()
    {
        var annotation = SelectedAnnotation!;
        var place = ReadingAnnotations.Resolve( annotation, CurrentResourceText( annotation.Side, annotation.Path ) );
        if ( place.State == BookmarkState.Missing )
        {
            GlobalStatus.Text = UiText.Format( UiText.AnnotationTextMissing, annotation.Excerpt, annotation.Path );
            return;
        }

        await RevealSourceRangeAsync( new DocumentLocation( annotation.Side, annotation.Path )
        {
            SourceOffset = place.Offset
        }, place.Length ).ConfigureAwait(false);
        GlobalStatus.Text = place.State == BookmarkState.Ambiguous ? UiText.AnnotationAmbiguous : UiText.Format( UiText.AnnotationOpened, annotation.Excerpt );
    }

    private async Task ChangeAnnotationsAsync( ImmutableArray<ReadingAnnotation> expected, ImmutableArray<ReadingAnnotation> updated, string? select, string status )
    {
        Session.ChangeAnnotations( expected, updated );
        await ShowAnnotationsAsync( select ).ConfigureAwait(false);
        GlobalStatus.Text = status;
    }

    private async Task ChangeAnnotationDisplayAsync( Func<AnnotationDisplay, AnnotationDisplay> change )
    {
        State.AnnotationDisplay = change( State.AnnotationDisplay );
        Session.Touch();
        await ShowAnnotationsAsync( SelectedAnnotation?.Id ).ConfigureAwait(false);
        UpdateAnnotationToggles();
    }

    /// <summary>Redraws the annotations in the open views and refreshes the annotations tool.</summary>
    private async Task ShowAnnotationsAsync( string? select = null )
    {
        _annotationSpans.Clear();
        await RefreshLiveAsync( false ).ConfigureAwait(false);
        foreach ( var editor in SourceAnnotations.Keys )
        {
            editor.TextArea.TextView.InvalidateLayer( SourceAnnotationMarkers.DrawLayer );
        }

        ShowAnnotationList( select );
        UpdateContentCommands();
    }

    private void UpdateAnnotationToggles()
    {
        foreach ( var control in Commands.GetValueOrDefault( "annotations-show" ) ?? [] )
        {
            control.Classes.Set( "studio-panel-shown", State.AnnotationDisplay.Shown );
        }
    }

    private StackPanel AnnotationsPanelContent()
    {
        _annotationFilter = RegisterControl( _names, "StudioAnnotationFilter", new TextBox
        {
            PlaceholderText = UiText.AnnotationFilter
        } );
        StudioControls.Describe( _annotationFilter, UiText.AnnotationFilter );
        _annotationList = RegisterControl( _names, "StudioAnnotations", new ListBox
        {
            MaxHeight = StudioLayout.Number( "TypographyDialog.RulesHeight" )
        } );
        StudioControls.Describe( _annotationList, UiText.RibbonAnnotations );
        _annotationFilter.TextChanged += ( _, _ ) => ShowAnnotationList( SelectedAnnotation?.Id );
        _annotationList.SelectionChanged += ( _, _ ) => UpdateContentCommands();
        _annotationList.DoubleTapped += ( _, _ ) => _ = ExecuteCommandAsync( "annotation-go" );
        ShowAnnotationList();
        return new StackPanel
        {
            Classes = { "studio-dialog-form" },
            Children =
            {
                _annotationFilter,
                _annotationList,
                Cmd( "annotation-go", UiText.RibbonGoToAnnotation, "next" ),
                Cmd( "annotation-edit", UiText.RibbonEditAnnotation, "edit" ),
                Cmd( "annotation-remove", UiText.RibbonRemoveAnnotation, "trash" ),
                Cmd( "annotations-show", UiText.RibbonShowAnnotations, "eye" ),
                InkToolControls()
            }
        };
    }

    /// <summary>The annotations matching the filter in the order they were made, each with its state and note, keeping the selection.</summary>
    private void ShowAnnotationList( string? select = null )
    {
        if ( _annotationList is null )
            return;
        var filter = _annotationFilter?.Text;
        var rows = State.Annotations
            .Where( annotation => ReadingAnnotations.Matches( annotation, filter ) )
            .Take( ReadingAnnotations.MaximumListed )
            .Select( annotation => new ViewChoice<ReadingAnnotation>( annotation, AnnotationCaption( annotation ) ) )
            .ToArray();
        var selected = select ?? SelectedAnnotation?.Id;
        _annotationList.ItemsSource = rows;
        _annotationList.SelectedItem = rows.FirstOrDefault( row => row.Value.Id == selected );
    }

    private string AnnotationCaption( ReadingAnnotation annotation )
    {
        var state = ReadingAnnotations.Resolve( annotation, CurrentResourceText( annotation.Side, annotation.Path ) ).State switch
        {
            BookmarkState.Missing => UiText.BookmarkMissing,
            BookmarkState.Ambiguous => UiText.BookmarkAmbiguous,
            BookmarkState.Moved => UiText.BookmarkMoved,
            _ => null
        };
        string?[] parts = [ AnnotationNoteDialog.AnnotationColorLabel( annotation.Color ), annotation.Excerpt, annotation.Note, annotation.Path, state ];
        return string.Join( " · ", parts.Where( part => !string.IsNullOrWhiteSpace( part ) ) );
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
