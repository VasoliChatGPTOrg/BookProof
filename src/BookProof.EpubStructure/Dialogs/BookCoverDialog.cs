using Vipl.BookProof.EpubNavigation;

namespace Vipl.BookProof.EpubStructure;

/// <summary>The image chosen as the cover, or a request to import a new image file for it.</summary>
public sealed record BookCoverChoice( string? Path, bool Import );

/// <summary>Chooses the cover among the book's images, or asks to import an image file; Cancel keeps the current cover.</summary>
public sealed class BookCoverDialog : DialogView
{
    public BookCoverDialog( BookCoverState state )
    {
        Title = EpubStructureText.RibbonBookCover;
        Classes.Add( StudioClasses.FileNameDialog );
        var options = state.Candidates.Select( path => new DialogOption<string>( path, path ) ).ToArray();
        var images = Forms.ChoiceField( "BookCoverImage", options, state.Path ?? state.Candidates.FirstOrDefault() ?? "", EpubStructureText.BookCoverImage );
        var apply = Forms.PrimaryButton( EpubStructureText.UseAsCover, () => images.SelectedItem is DialogOption<string> option ? new BookCoverChoice( option.Value, false ) : null );
        Forms.Register( "BookCoverApply", apply );
        apply.IsEnabled = options.Length > 0;
        var import = Forms.ActionButton( "BookCoverImport", EpubStructureText.ImportCoverImage, () => Close( new BookCoverChoice( null, true ) ) );
        var current = WrappedText( state.Path is null ? EpubStructureText.BookHasNoCover : ControlsText.Format( EpubStructureText.CurrentBookCover, state.Path ) );
        var fields = new StackPanel
        {
            Classes = { StudioClasses.DialogForm },
            Children = { InColumns( "BookCover.Columns", StudioClasses.InlineRow, images, import ) }
        };
        Content = Forms.ScrollingForm( [ DialogTitle( Title ), current, WrappedText( EpubStructureText.BookCoverHelp ) ], apply, fields );
    }
}
