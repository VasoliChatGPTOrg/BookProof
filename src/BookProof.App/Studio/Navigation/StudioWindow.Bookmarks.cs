using Vipl.BookProof.Modules;

namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private ReadingTools Reader => field ??= new( new ReadingToolsHost( this ) );

    internal BookBookmark? SelectedBookmark => Reader.SelectedBookmark;

    private void RegisterBookmarkCommands()
    {
        ContentControlsChanged += ShowBookmarks;
        RegisterAnnotationCommands();
        _commandRouter.RegisterContentGroup( RegisterReadingRibbonCommands );
        _commandRouter.RegisterContentGroup( RegisterSourcePages );
        RegisterCleanReading();
        BookmarkCommands commands = new( () => Reader.ActiveBookmarks, () => SelectedBookmark, Reader.HasReadingPosition, UiText.Lookup );
        commands.Register( _commandRouter, Reader.AddBookmark, Reader.RemoveSelectedBookmark, Reader.GoToSelectedBookmarkAsync, Reader.RenameSelectedBookmarkAsync );
    }

    private Control BookmarksPanelContent() => Reader.BookmarksPanelContent();
    private void ShowBookmarks() => Reader.ShowBookmarks();
    private ( SourceBuffer Buffer, int Offset )? ReadingPlace() => Reader.ReadingPlace();

    private sealed class ReadingToolsHost( StudioWindow window ) : IReadingToolsHost
    {
        public EditingSession Session => window.Session;
        public SessionScope<EditingSession>? Scope => window.SessionParticipants;
        public SourceBuffer? ActiveBuffer => window.ActiveBuffer;
        public bool Closed => window._closed;
        public bool UsesCode => window.Selections.UsesCode;
        public INameScope Names => window._names;

        public ReadingSelection Peek()
        {
            var input = window.Selections.Peek();
            return new( input.Source.Buffer, input.Source.Text, input.Range.Anchor, input.Range.Active );
        }

        public bool HasEditor( SourceBuffer buffer ) => window.Views[ buffer.Side ].Editors.ContainsKey( buffer.Path );
        public Button Command( string id, string caption, string icon ) => window.Cmd( id, caption, icon );
        public void StartCommand( string id ) => window.StartCommand( id );
        public void UpdateContentCommands() => window.UpdateContentCommands();
        public void ShowStatus( string message ) => window.GlobalStatus.Text = message;
        public Task<string?> RenameAsync( BookBookmark bookmark ) => window.Dialogs.BookmarkNameAsync( window, bookmark );
        public Task<AnnotationNoteChoice?> PromptForNoteAsync( ReadingAnnotation annotation ) =>
            window.Dialogs.AnnotationNoteAsync( window, annotation.Excerpt, annotation.Note, annotation.Color );

        public Task<bool> RevealSourceRangeAsync( DocumentLocation location, int length, Func<bool> current ) =>
            window.RevealSourceRangeAsync( location, length, current );

        public Task RefreshAnnotationsAsync()
        {
            window._annotationSpans.Clear();
            return window.RefreshAfterDraftEditAsync();
        }

        public void RedrawAnnotations() => window.RedrawSourceAnnotations();
        public void UpdateAnnotationToggles() => window.UpdateAnnotationToggles();
        public Control InkTools() => window.InkToolControls();
    }
}
