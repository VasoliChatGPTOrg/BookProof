namespace Vipl.BookProof.Reading;

/// <summary>
/// The reader's annotations: highlights, underlines and notes on source ranges, owned by the project and never written into the
/// book. Each change is one Undo step; Design and Code draw them, the annotations tool lists, filters and opens them, and notes
/// can stand in the margins beside the reading text.
/// </summary>
public sealed partial class ReadingTools
{
    private ListBox? _annotationList;
    private TextBox? _annotationFilter;
    private ImmutableArray<ReadingAnnotation> _listedAnnotations;

    private ReadingAnnotation? SelectedAnnotation => ( _annotationList?.SelectedItem as ViewChoice<ReadingAnnotation> )?.Value;

    private AnnotationSession? ActiveAnnotations => host.Scope?.Find<AnnotationSession>();

    private async Task AnnotateAsync( AnnotationKind kind )
    {
        if ( ActiveAnnotations is not { } view )
            return;
        var source = host.Peek();
        var added = await view.AddAsync( kind, source.Buffer, source.Text, source.Anchor, source.Active, host.PromptForNoteAsync );
        if ( added is not null && view.Owns( added ) )
        {
            await ReportAnnotationChangeAsync( added.Id, ControlsText.Format( ReadingText.AnnotationAdded, added.Excerpt ) );
        }
    }

    private async Task EditSelectedAnnotationAsync()
    {
        if ( ActiveAnnotations is not { } view || SelectedAnnotation is not { } selected )
            return;
        var edited = await view.EditAsync( selected, host.PromptForNoteAsync );
        if ( edited is not null && view.Owns( edited ) )
        {
            await ReportAnnotationChangeAsync( edited.Id, ControlsText.Format( ReadingText.AnnotationEdited, edited.Excerpt ) );
        }
    }

    private async Task RemoveSelectedAnnotationAsync()
    {
        if ( SelectedAnnotation is { } selected && ActiveAnnotations?.Remove( selected ) == true )
        {
            await ReportAnnotationChangeAsync( null, ControlsText.Format( ReadingText.AnnotationRemoved, selected.Excerpt ) );
        }
    }

    /// <summary>Opens the annotation's resource and selects its text where it is now; text that is gone is reported, not guessed.</summary>
    private async Task GoToSelectedAnnotationAsync()
    {
        if ( ActiveAnnotations is not { } view || SelectedAnnotation is not { } annotation || !view.Owns( annotation ) )
            return;
        var place = ReadingAnnotations.Resolve( annotation, CurrentResourceText( annotation.Side, annotation.Path ) );
        if ( place.State == BookmarkState.Missing )
        {
            host.ShowStatus( ControlsText.Format( ReadingText.AnnotationTextMissing, annotation.Excerpt, annotation.Path ) );
            return;
        }

        if ( await host.RevealSourceRangeAsync( new DocumentLocation( annotation.Side, annotation.Path )
        {
            SourceOffset = place.Offset
        }, place.Length, () => view.Owns( annotation ) ) )
        {
            host.ShowStatus( place.State == BookmarkState.Ambiguous ? ReadingText.AnnotationAmbiguous : ControlsText.Format( ReadingText.AnnotationOpened, annotation.Excerpt ) );
        }
    }

    private async Task ReportAnnotationChangeAsync( string? select, string status )
    {
        if ( await ShowAnnotationsAsync( select ) )
        {
            host.ShowStatus( status );
        }
    }

    public Task ChangeAnnotationDisplayAsync( Func<AnnotationDisplay, AnnotationDisplay> change ) =>
        ActiveAnnotations?.ChangeDisplay( change ) == true ? RefreshAnnotationDisplayAsync() : Task.CompletedTask;

    private async Task RefreshAnnotationDisplayAsync()
    {
        if ( await ShowAnnotationsAsync( SelectedAnnotation?.Id ) )
        {
            host.UpdateAnnotationToggles();
        }
    }

    /// <summary>Redraws the annotations in the open views and refreshes the annotations tool.</summary>
    private async Task<bool> ShowAnnotationsAsync( string? select )
    {
        var scope = host.Scope;
        var expected = State.Annotations;
        await host.RefreshAnnotationsAsync();
        if ( host.Closed || !ReferenceEquals( scope, host.Scope ) || expected != State.Annotations )
            return false;
        host.RedrawAnnotations();

        ShowAnnotationList( select );
        host.UpdateContentCommands();
        return true;
    }

    internal void RefreshAnnotations( WorkspaceState state )
    {
        if ( state.Annotations != _listedAnnotations )
        {
            ShowAnnotationList();
        }
    }

    internal StackPanel AnnotationsPanelContent()
    {
        _annotationFilter = RegisterControl( host.Names, "StudioAnnotationFilter", new TextBox
        {
            PlaceholderText = ReadingText.AnnotationFilter
        } );
        Describe( _annotationFilter, ReadingText.AnnotationFilter );
        _annotationList = RegisterControl( host.Names, "StudioAnnotations", new ListBox
        {
            MaxHeight = StudioLayout.Number( "TypographyDialog.RulesHeight" )
        } );
        Describe( _annotationList, ReadingText.RibbonAnnotations );
        _annotationFilter.TextChanged += ( _, _ ) => ShowAnnotationList( SelectedAnnotation?.Id );
        _annotationList.SelectionChanged += ( _, _ ) => host.UpdateContentCommands();
        _annotationList.DoubleTapped += ( _, _ ) => host.StartCommand( AnnotationCommands.Go );
        ShowAnnotationList();
        return new StackPanel
        {
            Classes = { StudioClasses.DialogForm },
            Children =
            {
                _annotationFilter,
                _annotationList,
                host.Command( "annotation-go", ReadingText.RibbonGoToAnnotation, "next" ),
                host.Command( "annotation-edit", ReadingText.RibbonEditAnnotation, "edit" ),
                host.Command( "annotation-remove", ReadingText.RibbonRemoveAnnotation, "trash" ),
                host.Command( AnnotationDisplayCommands.Show, ReadingText.RibbonShowAnnotations, "eye" ),
                host.InkTools()
            }
        };
    }

    /// <summary>The annotations matching the filter in the order they were made, each with its state and note, keeping the selection.</summary>
    private void ShowAnnotationList( string? select = null )
    {
        if ( _annotationList is null )
            return;
        var filter = _annotationFilter?.Text;
        // Updating ItemsSource can raise SelectionChanged and synchronously request another refresh.
        _listedAnnotations = State.Annotations;
        var rows = _listedAnnotations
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
            BookmarkState.Missing => ReadingText.BookmarkMissing,
            BookmarkState.Ambiguous => ReadingText.BookmarkAmbiguous,
            BookmarkState.Moved => ReadingText.BookmarkMoved,
            _ => null
        };
        string?[] parts = [ AnnotationNoteDialog.AnnotationColorLabel( annotation.Color ), annotation.Excerpt, annotation.Note, annotation.Path, state ];
        return string.Join( " · ", parts.Where( part => !string.IsNullOrWhiteSpace( part ) ) );
    }
}
