using Vipl.BookProof.Modules;

namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private ReadingTools Reader => field ??= new( new ReadingToolsHost( this ) );

    internal BookBookmark? SelectedBookmark => Reader.SelectedBookmark;

    private void RegisterBookmarkCommands()
    {
        Reader.RegisterCommands( _commandRouter, UiText.Lookup );
        _commandRouter.RegisterContentGroup( RegisterReadingRibbonCommands );
        _commandRouter.RegisterContentGroup( RegisterSourcePages );
        CleanView.Attach();
        // Of two tunnel handlers of one control, the one that was added last sees a key first.
        AttachInkKeys();
    }

    private sealed class ReadingToolsHost( StudioWindow window ) : FeatureHost( window ), IReadingToolsHost
    {
        public SessionScope<EditingSession>? Scope => Window.SessionParticipants;

        public SourceBuffer? ActiveBuffer => Window.ActiveBuffer;

        public bool UsesCode => Window.Selections.UsesCode;

        public INameScope Names => Window._names;

        public ReadingSelection Peek()
        {
            var input = Window.Selections.Peek();
            return new( input.Source.Buffer, input.Source.Text, input.Range.Anchor, input.Range.Active );
        }

        public bool HasEditor( SourceBuffer buffer ) => Window.Views[ buffer.Side ].Editors.ContainsKey( buffer.Path );

        public Task<string?> RenameAsync( BookBookmark bookmark ) => Window.Dialogs.BookmarkNameAsync( Window, bookmark );

        public Task<AnnotationNoteChoice?> PromptForNoteAsync( ReadingAnnotation annotation ) =>
            Window.Dialogs.AnnotationNoteAsync( Window, annotation.Text, annotation.Note, annotation.Color );

        public Task<bool> RevealSourceRangeAsync( DocumentLocation location, int length, Func<bool> current ) =>
            Window.Places.RecordAsync( location, () => Window.Navigator.RevealAsync( location, length, current ) );

        public Task RefreshAnnotationsAsync() => Window.RefreshAfterDraftEditAsync();

        public void RedrawAnnotations() => Window.CodeView.RedrawAnnotations();

        public void UpdateAnnotationToggles() => Window.UpdateAnnotationToggles();

        public Control InkTools() => Window.InkToolControls();
    }
}
