using Avalonia.Automation;
using Vipl.BookProof.EpubNavigation;

namespace Vipl.BookProof.Navigation;

/// <summary>Lists references, note bodies and broken links for the active side without editing drafts.</summary>
public sealed class NotesPanel( IBookNavigationHost host, ReadingHistory history )
{
    private EditingSession Session => host.Session;

    private WorkspaceState State => Session.Workspace;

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

    // Reading the notes walks every document, and a refresh follows each change of the view (#62). The committed book does not change with the view.
    private ( BookRevision Book, ImmutableArray<NoteEntry> Notes )? _read;
    private ImmutableArray<NoteEntry> _shown = [];

    private NoteEntry? SelectedNote => ( _notesList.SelectedItem as ListBoxItem )?.Tag as NoteEntry;

    private BookSide NotesSide => Session.BookFor( State.ActiveSide ) is not null ? State.ActiveSide : Session.Project.After is not null ? BookSide.Revision : BookSide.Original;

    /// <summary>
    /// The notes panel: every note reference of the book being read with its note, searchable and filtered by kind, and
    /// the notes with a problem. It lists and navigates only; notes are edited in the EPUB through the note commands.
    /// </summary>
    public StackPanel Build()
    {
        host.Named( "StudioNotesList", _notesList );
        host.Named( "StudioNotesSearch", _notesSearch );
        host.Named( "StudioNotesFilter", _notesFilter );
        host.Named( "StudioNotesSummary", _notesSummary );
        AutomationProperties.SetName( _notesList, NavigationText.RibbonNotes );
        AutomationProperties.SetName( _notesSearch, NavigationText.SearchNotes );
        AutomationProperties.SetName( _notesFilter, NavigationText.NotesFilter );
        _notesSearch.PlaceholderText = NavigationText.SearchNotes;
        _notesFilter.ItemsSource = new ViewChoice<NotesFilter>[]
        {
            new( NotesFilter.All, NavigationText.AllNotes ),
            new( NotesFilter.Footnotes, ControlsText.Footnotes ),
            new( NotesFilter.Endnotes, NavigationText.RibbonEndnotes ),
            new( NotesFilter.Problems, NavigationText.NotesWithProblems )
        };
        _notesFilter.SelectedIndex = 0;
        _goToNoteReference = host.Named( "StudioNoteGoToReference", NoteAction( NavigationText.GoToNoteReference, "previous", note => ( note.ReferencePath, note.ReferenceId ) ) );
        _goToNoteBody = host.Named( "StudioNoteGoToBody", NoteAction( NavigationText.GoToNoteText, "next", note => ( note.NotePath, note.NoteId ) ) );
        _notesSearch.TextChanged += ( _, _ ) => Refresh();
        _notesFilter.SelectionChanged += ( _, _ ) => Refresh();
        _notesList.SelectionChanged += ( _, _ ) => UpdateNoteActions();
        _notesList.DoubleTapped += ( _, _ ) => host.Events.Start( async () =>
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
                _notesSearch, _notesFilter, _notesSummary, _notesList, WrappingRow( _goToNoteReference, _goToNoteBody )
            }
        };
    }

    private Button NoteAction( string title, string icon, Func<NoteEntry, ( string? Path, string? Id )> place )
    {
        var button = new Button
        {
            Content = IconLabel( Glyph( icon ), Text( title ) ),
            Classes = { StudioClasses.Command }
        };
        Describe( button, title );
        button.Click += ( _, _ ) => host.Events.Start( async () =>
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
            await history.GoAsync( new DocumentLocation( NotesSide, path, id ), goes: false );
        }
        catch ( Exception ex )
        {
            host.Report( ex, NavigationText.RibbonNotes );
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
        NoteProblem.MissingNote => NavigationText.NoteProblemMissing,
        NoteProblem.UnidentifiedReference => NavigationText.NoteProblemUnidentified,
        NoteProblem.Unreferenced => NavigationText.NoteProblemUnreferenced,
        _ => ""
    };

    /// <summary>Lists the notes of the committed book; unapplied drafts are named as not listed rather than guessed at.</summary>
    public void Refresh()
    {
        if ( _goToNoteReference is null )
            return;
        var side = NotesSide;
        var book = Session.BookFor( side );
        if ( book is null )
        {
            _read = null;
            Show( [] );
            _notesSummary.Text = ControlsText.NoBookSelected;
            UpdateNoteActions();
            return;
        }

        if ( _read is not { } read || !read.Book.MatchesCurrent( book ) )
        {
            _read = read = ( BookRevision.Capture( book ), BookNotes.Read( book ) );
        }

        var notes = read.Notes;
        var filter = ( _notesFilter.SelectedItem as ViewChoice<NotesFilter> )?.Value ?? NotesFilter.All;
        var query = _notesSearch.Text?.Trim() ?? "";
        Show( [ .. notes.Where( note => NoteShown( note, filter, query ) ) ] );
        var summary = ControlsText.Format( NavigationText.NotesSummary, _notesList.ItemCount, notes.Length, notes.Count( note => note.Problem != NoteProblem.None ) );
        _notesSummary.Text = Session.Buffers.Any( buffer => buffer.Side == side && buffer.Modified ) ? ControlsText.Format( ControlsText.TwoPartDetail, summary, NavigationText.NotesDraftsNotListed ) : summary;
        UpdateNoteActions();
    }

    /// <summary>Lists the notes. The rows of a list that stays the same stay as they are, with the scroll position and the selection.</summary>
    private void Show( ImmutableArray<NoteEntry> notes )
    {
        if ( notes.SequenceEqual( _shown ) )
            return;
        var keep = SelectedNote;
        _shown = notes;
        using ListFocus keyboard = new( _notesList );
        _notesList.Items.Clear();
        foreach ( var note in notes )
        {
            var item = NoteRow( note );
            _notesList.Items.Add( item );
            if ( note == keep )
            {
                _notesList.SelectedItem = item;
            }
        }
    }

    private static ListBoxItem NoteRow( NoteEntry note )
    {
        var heading = note.Label.Length > 0 ? ControlsText.Format( ControlsText.TwoPartDetail, note.Label, note.ReferencePath ) : ControlsText.Format( ControlsText.TwoPartDetail, NavigationText.NoteWithoutReference, note.NotePath );
        var detail = note.Problem == NoteProblem.None ? note.Text : note.Text.Length > 0 ? ControlsText.Format( ControlsText.TwoPartDetail, NoteProblemText( note.Problem ), note.Text ) : NoteProblemText( note.Problem );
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
        AutomationProperties.SetName( item, ControlsText.Format( ControlsText.TwoPartDetail, heading, detail ) );
        ToolTip.SetTip( item, detail );
        return item;
    }

    public void FocusSearch()
    {
        Refresh();
        _notesSearch.Focus();
    }
}
