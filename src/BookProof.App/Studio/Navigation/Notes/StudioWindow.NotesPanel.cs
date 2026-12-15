using Avalonia.Automation;

namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private const string NotesPane = "notes";

    /// <summary>Which notes the panel lists.</summary>
    private enum NotesFilter
    {
        All, Footnotes, Endnotes, Problems
    }

    private readonly ListBox _notesList = new()
    {
        Classes = { StudioClasses.ContentsList }
    };
    private readonly TextBox _notesSearch = new();
    private readonly ComboBox _notesFilter = new()
    {
        Classes = { StudioClasses.Choice }
    };
    private readonly TextBlock _notesSummary = WrappedText( "" );
    private Button? _goToNoteReference, _goToNoteBody;

    private NoteEntry? SelectedNote => ( _notesList.SelectedItem as ListBoxItem )?.Tag as NoteEntry;

    private BookSide NotesSide => Session.BookFor( State.ActiveSide ) is not null ? State.ActiveSide : Session.Project.After is not null ? BookSide.Revision : BookSide.Original;

    /// <summary>
    /// The notes panel: every note reference of the book being read with its note, searchable and filtered by kind, and
    /// the notes with a problem. It lists and navigates only; notes are edited in the EPUB through the note commands.
    /// </summary>
    private StackPanel NotesPanelContent()
    {
        Named( "StudioNotesList", _notesList );
        Named( "StudioNotesSearch", _notesSearch );
        Named( "StudioNotesFilter", _notesFilter );
        Named( "StudioNotesSummary", _notesSummary );
        AutomationProperties.SetName( _notesList, UiText.RibbonNotes );
        AutomationProperties.SetName( _notesSearch, UiText.SearchNotes );
        AutomationProperties.SetName( _notesFilter, UiText.NotesFilter );
        _notesSearch.PlaceholderText = UiText.SearchNotes;
        _notesFilter.ItemsSource = new ViewChoice<NotesFilter>[]
        {
            new( NotesFilter.All, UiText.AllNotes ),
            new( NotesFilter.Footnotes, ControlsText.Footnotes ),
            new( NotesFilter.Endnotes, UiText.RibbonEndnotes ),
            new( NotesFilter.Problems, UiText.NotesWithProblems )
        };
        _notesFilter.SelectedIndex = 0;
        _goToNoteReference = Named( "StudioNoteGoToReference", NoteAction( UiText.GoToNoteReference, "previous", note => ( note.ReferencePath, note.ReferenceId ) ) );
        _goToNoteBody = Named( "StudioNoteGoToBody", NoteAction( UiText.GoToNoteText, "next", note => ( note.NotePath, note.NoteId ) ) );
        _notesSearch.TextChanged += ( _, _ ) => RefreshNotesPanel();
        _notesFilter.SelectionChanged += ( _, _ ) => RefreshNotesPanel();
        _notesList.SelectionChanged += ( _, _ ) => UpdateNoteActions();
        _notesList.DoubleTapped += ( _, _ ) => Events.Start( async () =>
        {
            if ( SelectedNote is { } note )
            {
                await OpenNotePlaceAsync( note.ReferenceId is not null ? ( note.ReferencePath, note.ReferenceId ) : ( note.NotePath, note.NoteId ) );
            }
        } );
        UpdateNoteActions();
        return new StackPanel
        {
            Classes = { StudioClasses.DialogForm },
            Children =
            {
                _notesSearch, _notesFilter, _notesSummary, _notesList, Row( _goToNoteReference, _goToNoteBody )
            }
        };
    }

    private Button NoteAction( string title, string icon, Func<NoteEntry, ( string? Path, string? Id )> place )
    {
        var button = new Button
        {
            Content = Row( Glyph( icon ), Text( title ) ),
            Classes = { StudioClasses.Command }
        };
        Describe( button, title );
        button.Click += ( _, _ ) => Events.Start( async () =>
        {
            if ( SelectedNote is { } note )
            {
                await OpenNotePlaceAsync( place( note ) );
            }
        } );
        return button;
    }

    private void UpdateNoteActions()
    {
        _goToNoteReference?.IsEnabled = SelectedNote is { ReferencePath: not null, ReferenceId: not null };
        _goToNoteBody?.IsEnabled = SelectedNote is { NotePath: not null, NoteId: not null };
    }

    /// <summary>Opens a reference or a note by its identifier; it changes neither a draft nor the history.</summary>
    private async Task OpenNotePlaceAsync( ( string? Path, string? Id ) place )
    {
        if ( place is not ( { } path, { } id ) || Session.BookFor( NotesSide ) is null )
            return;
        try
        {
            await OpenExplorerLocationAsync( new DocumentLocation( NotesSide, path, id ) );
        }
        catch ( Exception ex )
        {
            ShowOperationFailure( ex, UiText.RibbonNotes, UiText.CouldNotOpenResourceMessage );
        }
    }

    private static bool NoteShown( NoteEntry note, NotesFilter filter, string query ) =>
        filter switch
        {
            NotesFilter.Footnotes => note.Kind == NoteKind.Footnote,
            NotesFilter.Endnotes => note.Kind == NoteKind.Endnote,
            NotesFilter.Problems => note.Problem != NoteProblem.None,
            _ => true
        } && ( query.Length == 0 || new[]
        {
            note.Label, note.Text, note.ReferencePath, note.NotePath
        }.Any( part => part?.Contains( query, StringComparison.CurrentCultureIgnoreCase ) == true ) );

    private static string NoteProblemText( NoteProblem problem ) => problem switch
    {
        NoteProblem.MissingNote => UiText.NoteProblemMissing,
        NoteProblem.UnidentifiedReference => UiText.NoteProblemUnidentified,
        NoteProblem.Unreferenced => UiText.NoteProblemUnreferenced,
        _ => ""
    };

    /// <summary>Lists the notes of the committed book; unapplied drafts are named as not listed rather than guessed at.</summary>
    private void RefreshNotesPanel()
    {
        if ( _goToNoteReference is null )
            return;
        var side = NotesSide;
        var book = Session.BookFor( side );
        var keep = SelectedNote;
        _notesList.Items.Clear();
        if ( book is null )
        {
            _notesSummary.Text = UiText.NoBookSelected;
            UpdateNoteActions();
            return;
        }

        var notes = BookNotes.Read( book );
        var filter = ( _notesFilter.SelectedItem as ViewChoice<NotesFilter> )?.Value ?? NotesFilter.All;
        var query = _notesSearch.Text?.Trim() ?? "";
        foreach ( var note in notes.Where( note => NoteShown( note, filter, query ) ) )
        {
            var heading = note.Label.Length > 0 ? UiText.Format( ControlsText.TwoPartDetail, note.Label, note.ReferencePath ) : UiText.Format( ControlsText.TwoPartDetail, UiText.NoteWithoutReference, note.NotePath );
            var detail = note.Problem == NoteProblem.None ? note.Text : note.Text.Length > 0 ? UiText.Format( ControlsText.TwoPartDetail, NoteProblemText( note.Problem ), note.Text ) : NoteProblemText( note.Problem );
            var item = new ListBoxItem
            {
                Tag = note,
                Content = new StackPanel
                {
                    Children =
                    {
                        ChromeText( heading, StudioClasses.Strong ), ChromeText( detail, StudioClasses.Muted )
                    }
                }
            };
            item.Classes.Set( StudioClasses.Markers.NoteProblem, note.Problem != NoteProblem.None );
            AutomationProperties.SetName( item, UiText.Format( ControlsText.TwoPartDetail, heading, detail ) );
            ToolTip.SetTip( item, detail );
            _notesList.Items.Add( item );
            if ( note == keep )
            {
                _notesList.SelectedItem = item;
            }
        }

        var summary = UiText.Format( UiText.NotesSummary, _notesList.ItemCount, notes.Length, notes.Count( note => note.Problem != NoteProblem.None ) );
        _notesSummary.Text = Session.Buffers.Any( buffer => buffer.Side == side && buffer.Modified ) ? UiText.Format( ControlsText.TwoPartDetail, summary, UiText.NotesDraftsNotListed ) : summary;
        UpdateNoteActions();
    }

    private void RegisterNotesPanel() => _commandRouter.Register( "show-notes",
        async () =>
    {
        await FocusToolAsync( NotesPane );
        RefreshNotesPanel();
        _notesSearch.Focus();
    }, () => PanelUnavailable( NotesPane ) );
}
