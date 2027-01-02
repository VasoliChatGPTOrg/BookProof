namespace Vipl.BookProof.Reading;

/// <summary>
/// The reader's annotations: highlights, underlines and notes on source ranges, owned by the project and never written into the
/// book. Each change is one Undo step; Design and Code draw them, the annotations tool lists, filters and opens them, and notes
/// can stand in the margins beside the reading text. The list also has a row for the ink of every block (#439), which is where ink
/// whose text has changed can still be seen and removed.
/// </summary>
public sealed partial class ReadingTools
{
    private ListBox? _annotationList;
    private TextBox? _annotationFilter;

    /// <summary>What the list shows: the marks, and the text of every resource that has some.</summary>
    private ( ImmutableArray<ReadingAnnotation> Annotations, ImmutableArray<InkStroke> Ink, ImmutableArray<string?> Sources ) _listed;

    private ReadingAnnotation? SelectedAnnotation => ( _annotationList?.SelectedItem as ViewChoice<ReadingAnnotation> )?.Value;

    private BlockInk? SelectedInk => ( _annotationList?.SelectedItem as ViewChoice<BlockInk> )?.Value;

    private AnnotationSession? ActiveAnnotations => host.Scope?.Find<AnnotationSession>();

    private async Task AnnotateAsync( AnnotationKind kind )
    {
        if ( ActiveAnnotations is not { } view )
            return;
        var source = host.Peek();
        var added = await view.AddAsync( kind, source.Buffer, source.Text, source.Anchor, source.Active, host.PromptForNoteAsync );
        if ( added is not null && view.Owns( added ) )
        {
            await ReportAnnotationChangeAsync( added.Id, ControlsText.Format( ReadingText.AnnotationAdded, added.Text ) );
        }
    }

    private async Task EditSelectedAnnotationAsync()
    {
        if ( ActiveAnnotations is not { } view || SelectedAnnotation is not { } selected )
            return;
        var edited = await view.EditAsync( selected, host.PromptForNoteAsync );
        if ( edited is not null && view.Owns( edited ) )
        {
            await ReportAnnotationChangeAsync( edited.Id, ControlsText.Format( ReadingText.AnnotationEdited, edited.Text ) );
        }
    }

    private async Task RemoveSelectedMarkAsync()
    {
        if ( SelectedAnnotation is { } selected && ActiveAnnotations?.Remove( selected ) == true )
        {
            await ReportAnnotationChangeAsync( null, ControlsText.Format( ReadingText.AnnotationRemoved, selected.Text ) );
        }
        else if ( SelectedInk is { } ink && ActiveAnnotations?.Remove( ink ) == true )
        {
            await ReportAnnotationChangeAsync( null, ControlsText.Format( ReadingText.InkRemoved, Named( ink ) ) );
        }
    }

    private Task GoToSelectedMarkAsync()
    {
        if ( ActiveAnnotations is not { } view )
            return Task.CompletedTask;
        if ( SelectedInk is { } ink )
            return GoToMarkAsync( ink.Side, ink.Path, PlaceOf( ink ), Named( ink ), ReadingText.InkOpened, () => view.Owns( ink ) );
        return SelectedAnnotation is { } annotation
            ? GoToMarkAsync( annotation.Side, annotation.Path, PlaceOf( annotation ), annotation.Text, ReadingText.AnnotationOpened, () => view.Owns( annotation ) )
            : Task.CompletedTask;
    }

    /// <summary>Opens the resource of a mark and selects its text where it is now; text that is gone is reported, not guessed.</summary>
    private async Task GoToMarkAsync( BookSide side, string path, BookmarkPlace place, string text, string opened, Func<bool> owned )
    {
        if ( !owned() )
            return;
        if ( place.State == BookmarkState.Missing )
        {
            host.ShowStatus( ControlsText.Format( ReadingText.AnnotationTextMissing, text, path ) );
            return;
        }

        if ( await host.RevealSourceRangeAsync( new DocumentLocation( side, path )
        {
            SourceOffset = place.Offset
        }, place.Length, owned ) )
        {
            host.ShowStatus( place.State == BookmarkState.Ambiguous ? ReadingText.AnnotationAmbiguous : ControlsText.Format( opened, text ) );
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

    /// <summary>Follows the marks and the text they stand on, so a mark that has lost its text says so at once.</summary>
    internal void RefreshAnnotations( WorkspaceState state )
    {
        if ( state.Annotations != _listed.Annotations || state.Ink != _listed.Ink || !MarkedSources( state ).SequenceEqual( _listed.Sources ) )
        {
            ShowAnnotationList();
        }
    }

    private ImmutableArray<string?> MarkedSources( WorkspaceState state ) =>
    [
        .. state.Annotations
            .Select( mark => ( mark.Side, mark.Path ) )
            .Concat( state.Ink.Select( stroke => ( stroke.Side, stroke.Path ) ) )
            .Distinct()
            .Select( resource => CurrentResourceText( resource.Side, resource.Path ) )
    ];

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
        TextBlock.SetTextTrimming( _annotationList, TextTrimming.CharacterEllipsis );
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
                host.Command( AnnotationCommands.Note, ReadingText.RibbonAnnotationNote, "plus" ),
                host.Command( "annotation-go", ReadingText.RibbonGoToAnnotation, "next" ),
                host.Command( "annotation-edit", ReadingText.RibbonEditAnnotation, "edit" ),
                host.Command( "annotation-remove", ReadingText.RibbonRemoveAnnotation, "trash" ),
                host.Command( AnnotationDisplayCommands.Show, ReadingText.RibbonShowAnnotations, "eye" ),
                host.InkTools()
            }
        };
    }

    /// <summary>The marks matching the filter in the order they were made, annotations before ink, each with its state, keeping the selection.</summary>
    private void ShowAnnotationList( string? select = null )
    {
        if ( _annotationList is null )
            return;
        var filter = _annotationFilter?.Text;
        var ( former, current ) = ( _listed, SelectedAnnotation?.Id ?? SelectedInk?.Strokes[ 0 ].Id );
        // Updating ItemsSource can raise SelectionChanged and synchronously request another refresh.
        _listed = ( State.Annotations, State.Ink, MarkedSources( State ) );
        var annotations = _listed.Annotations
            .Where( annotation => ReadingAnnotations.Matches( annotation, filter ) )
            .Take( ReadingAnnotations.MaximumListed )
            .Select( annotation => ( Key: annotation.Id, Row: ( object ) new ViewChoice<ReadingAnnotation>( annotation, AnnotationCaption( annotation ) ) ) );
        var ink = BlockInk.Read( _listed.Ink, CurrentResourceText )
            .Select( block => new ViewChoice<BlockInk>( block, InkCaption( block ) ) )
            .Where( row => string.IsNullOrWhiteSpace( filter ) || row.Caption.Contains( filter.Trim(), StringComparison.CurrentCultureIgnoreCase ) )
            .Take( ReadingAnnotations.MaximumListed )
            .Select( row => ( Key: row.Value.Strokes[ 0 ].Id, Row: ( object ) row ) );
        ImmutableArray<( string Key, object Row )> rows = [ .. annotations, .. ink ];
        var selected = select ?? current;
        // Typing in a chapter with marks changes a row only when its mark is lost or found again. Until then the list stays where it was scrolled to.
        if ( selected == current && _listed.Annotations == former.Annotations && _listed.Ink == former.Ink &&
             rows.Select( row => row.Row.ToString() ).SequenceEqual( _annotationList.Items.Select( row => row!.ToString() ) ) )
            return;
        using ListFocus keyboard = new( _annotationList );
        _annotationList.ItemsSource = rows.Select( row => row.Row ).ToArray();
        _annotationList.SelectedItem = rows.FirstOrDefault( row => row.Key == selected ).Row;
    }

    private BookmarkPlace PlaceOf( ReadingAnnotation annotation ) => ReadingAnnotations.Resolve( annotation, CurrentResourceText( annotation.Side, annotation.Path ) );

    private BookmarkPlace PlaceOf( BlockInk ink ) => ReadingInk.Resolve( ink.Strokes[ 0 ], CurrentResourceText( ink.Side, ink.Path ) );

    private string AnnotationCaption( ReadingAnnotation annotation ) => Caption( PlaceOf( annotation ),
        AnnotationNoteDialog.AnnotationColorLabel( annotation.Color ),
        annotation.Text,
        annotation.Note,
        annotation.Path );

    private static string InkCaption( BlockInk ink ) => Caption( ink.Place, ControlsText.Format( ReadingText.InkListEntry, ink.Strokes.Length ), Named( ink ), ink.Path );

    private static string Named( BlockInk ink ) => string.IsNullOrWhiteSpace( ink.Text ) ? ReadingText.InkOnPicture : ink.Text;

    /// <summary>One row of the list: what the mark is, and how surely its text is found.</summary>
    private static string Caption( BookmarkPlace place, params string?[] parts )
    {
        var state = place.State switch
        {
            BookmarkState.Missing => ReadingText.BookmarkMissing,
            BookmarkState.Ambiguous => ReadingText.BookmarkAmbiguous,
            BookmarkState.Moved => ReadingText.BookmarkMoved,
            _ => null
        };
        return string.Join( " · ", parts.Append( state ).Where( part => !string.IsNullOrWhiteSpace( part ) ) );
    }
}
