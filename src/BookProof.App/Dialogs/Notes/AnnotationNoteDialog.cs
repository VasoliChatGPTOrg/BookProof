namespace Vipl.BookProof.App.Dialogs.Notes;

/// <summary>The note text and color a reader gives an annotation.</summary>
internal sealed record AnnotationNoteChoice( string? Note, string Color );

/// <summary>Writes or edits an annotation's note and chooses its color; the annotated text is shown read-only.</summary>
internal sealed class AnnotationNoteDialog : StudioDialog
{
    internal AnnotationNoteDialog( string excerpt, string? note, string color )
    {
        Title = UiText.RibbonAnnotationNote;
        Classes.Add( "studio-presentation-dialog" );
        var text = TextField( "AnnotationNoteText", note ?? "", UiText.AnnotationNoteText );
        text.AcceptsReturn = true;
        text.TextWrapping = TextWrapping.Wrap;
        DialogOption<string>[] colors = [ .. ReadingAnnotations.Colors.Select( name => new DialogOption<string>( name, AnnotationColorLabel( name ) ) ) ];
        var choice = ChoiceField( "AnnotationNoteColor", colors, color, UiText.AnnotationColor );
        var save = Register( "AnnotationNoteSave", PrimaryButton( UiText.Save, () => new AnnotationNoteChoice( text.Text, ( ( DialogOption<string> ) choice.SelectedItem! ).Value ) ) );
        Content = ScrollingForm( [ DialogTitle( Title ), StudioControls.WrappedText( UiText.Format( UiText.AnnotationNoteExcerpt, excerpt ) ) ], save, FormFields( text, choice ) );
    }

    internal static string AnnotationColorLabel( string color ) => color switch
    {
        "green" => UiText.AnnotationColorGreen,
        "blue" => UiText.AnnotationColorBlue,
        "pink" => UiText.AnnotationColorPink,
        _ => UiText.AnnotationColorYellow
    };
}
