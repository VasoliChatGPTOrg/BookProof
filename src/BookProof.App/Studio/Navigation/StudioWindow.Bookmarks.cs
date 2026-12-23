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

    /// <summary>
    /// Goes to a marked range in the view that is being read (#414). Design shows its line at the top of the page and selects its text there. A resource that has no pages, and a draft that
    /// cannot be shown as one, open in Code.
    /// </summary>
    private async Task<bool> OpenRangeAsync( DocumentLocation location, int length, Func<bool> current )
    {
        var buffer = Session.Open( location.Side, location.Path );
        if ( Selections.UsesCode || buffer.Error is not null || Session.BookFor( location.Side )?.FindDocument( location.Path ) is null )
            return await Navigator.RevealAsync( location, length, current );
        if ( !await BookLocations.OpenAsync( location, current, goes: true ) )
            return false;
        if ( length <= 0 || location.SourceOffset is not { } start )
            return true;

        // The caret stands at the beginning of the text, where the reader goes on.
        ContentEdits.SelectRange( Math.Min( start + length, buffer.Draft.Length ), start );
        if ( !Selections.UsesCode )
        {
            Linked.SelectOnPage( buffer );
        }

        return true;
    }

    private sealed class ReadingToolsHost( StudioWindow window ) : FeatureHost( window ), IReadingToolsHost
    {
        public SessionScope<EditingSession>? Scope => Window.SessionParticipants;

        public SourceBuffer? ActiveBuffer => Window.ActiveBuffer;

        public bool UsesCode => Window.Selections.UsesCode;

        public INameScope Names => Window._names;

        public ( SourceBuffer Buffer, int Offset )? Place => Window.Positions.PlaceRead();

        public bool ShowsEnd => Window.Positions.ShowsEnd();

        public ReadingSelection Peek()
        {
            var input = Window.Selections.Peek();
            return new( input.Source.Buffer, input.Source.Text, input.Range.Anchor, input.Range.Active );
        }

        public bool Shows( ReadingSelection marked ) =>
            Linked.ShowsMark( marked.Buffer, Math.Min( marked.Anchor, marked.Active ), Math.Max( marked.Anchor, marked.Active ), UsesCode );

        public bool HasEditor( SourceBuffer buffer ) => Window.Views[ buffer.Side ].Editors.ContainsKey( buffer.Path );

        public Task<string?> RenameAsync( BookBookmark bookmark ) => Window.Dialogs.BookmarkNameAsync( Window, bookmark );

        public Task<AnnotationNoteChoice?> PromptForNoteAsync( ReadingAnnotation annotation ) =>
            Window.Dialogs.AnnotationNoteAsync( Window, annotation.Text, annotation.Note, annotation.Color );

        public Task<bool> RevealSourceRangeAsync( DocumentLocation location, int length, Func<bool> current ) =>
            Window.Places.RecordAsync( location, () => Window.OpenRangeAsync( location, length, current ) );

        public Task RefreshAnnotationsAsync() => Window.RefreshAfterDraftEditAsync();

        public void RedrawAnnotations() => Window.CodeView.RedrawAnnotations();

        public void UpdateAnnotationToggles() => Window.UpdateAnnotationToggles();

        public Control InkTools() => Window.InkToolControls();
    }
}
