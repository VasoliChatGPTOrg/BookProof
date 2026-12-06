namespace Vipl.BookProof.App.Dialogs.Images;

/// <summary>The image chosen as the cover, or a request to import a new image file for it.</summary>
internal sealed record BookCoverChoice( string? Path, bool Import );

/// <summary>Chooses the cover among the book's images, or asks to import an image file; Cancel keeps the current cover.</summary>
internal sealed class BookCoverDialog : StudioDialog
{
    internal BookCoverDialog( BookCoverState state )
    {
        Title = UiText.RibbonBookCover;
        Classes.Add( "studio-book-cover-dialog" );
        var options = state.Candidates.Select( path => new DialogOption<string>( path, path ) ).ToArray();
        var images = ChoiceField( "BookCoverImage", options, state.Path ?? state.Candidates.FirstOrDefault() ?? "", UiText.BookCoverImage );
        var apply = PrimaryButton( UiText.UseAsCover, () => images.SelectedItem is DialogOption<string> option ? new BookCoverChoice( option.Value, false ) : null );
        Register( "BookCoverApply", apply );
        apply.IsEnabled = options.Length > 0;
        var import = ActionButton( "BookCoverImport", UiText.ImportCoverImage, () => Close( new BookCoverChoice( null, true ) ) );
        var current = StudioControls.WrappedText( state.Path is null ? UiText.BookHasNoCover : UiText.Format( UiText.CurrentBookCover, state.Path ) );
        Content = ScrollingForm( [ DialogTitle( Title ), current, StudioControls.WrappedText( UiText.BookCoverHelp ) ], apply, StudioControls.Row( images, import ) );
    }
}
