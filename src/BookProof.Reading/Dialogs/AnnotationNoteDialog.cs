namespace Vipl.BookProof.Reading;

/// <summary>Writes or edits an annotation's note and chooses its color; the annotated text is shown read-only.</summary>
public sealed class AnnotationNoteDialog : DialogView
{
    public AnnotationNoteDialog( string excerpt, string? note, string color )
    {
        Title = ReadingText.RibbonAnnotationNote;
        Classes.Add( StudioClasses.PresentationDialog );
        var text = Forms.TextField( "AnnotationNoteText", note ?? "", ReadingText.AnnotationNoteText );
        text.AcceptsReturn = true;
        text.TextWrapping = TextWrapping.Wrap;
        DialogOption<string>[] colors = [ .. ReadingAnnotations.Colors.Select( name => new DialogOption<string>( name, AnnotationColorLabel( name ) ) ) ];
        var choice = Forms.ChoiceField( "AnnotationNoteColor", colors, color, ReadingText.AnnotationColor );
        var save = Forms.Register( "AnnotationNoteSave", Forms.PrimaryButton( ControlsText.Save, () => new AnnotationNoteChoice( text.Text, ( ( DialogOption<string> ) choice.SelectedItem! ).Value ) ) );
        Content = Forms.ScrollingForm( [ DialogTitle( Title ), WrappedText( ControlsText.Format( ReadingText.AnnotationNoteExcerpt, excerpt ) ) ], save, FormFields( text, choice ) );
    }

    public static string AnnotationColorLabel( string color ) => color switch
    {
        "green" => ReadingText.AnnotationColorGreen,
        "blue" => ReadingText.AnnotationColorBlue,
        "pink" => ReadingText.AnnotationColorPink,
        _ => ReadingText.AnnotationColorYellow
    };
}
