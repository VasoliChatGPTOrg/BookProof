namespace Vipl.BookProof.RichContent;

public sealed class FootnoteDialog : DialogView
{
    public FootnoteDialog( SourceFootnoteTarget target, bool canSet )
    {
        Classes.Add( StudioClasses.FootnoteDialog );
        Title = RichContentText.InsertOrEditFootnote;
        SizeToContent = SizeToContent.Height;
        var label = Forms.TextField( "FootnoteLabel", target.Label, RichContentText.FootnoteReferenceLabel );
        var text = Forms.TextField( "FootnoteText", target.Text, RichContentText.FootnoteBodyText );
        text.AcceptsReturn = true;
        text.TextWrapping = TextWrapping.Wrap;
        text.Classes.Add( StudioClasses.NoteBody );
        var backlink = Forms.TextField( "FootnoteBacklink", target.Backlink, RichContentText.FootnoteBacklinkLabel );
        var apply = new Button
        {
            Content = RichContentText.ApplyFootnote,
            IsDefault = true,
            IsEnabled = canSet,
            Classes = { StudioClasses.Primary }
        };
        apply.Click += ( _, _ ) => Close( new FootnoteEdit( label.Text ?? "", text.Text ?? "", backlink.Text ?? "" ) );
        Content = Forms.ScrollingForm( [
            DialogTitle( Title ),
            WrappedText( canSet ? RichContentText.FootnoteEditingHelp : RichContentText.ProfileDisallowsFootnoteHelp ),
            WrappedText( ControlsText.Format( RichContentText.FootnoteTargetContext, target.ReferencePath, target.NotePath, target.References ) )
            ],
            apply,
            FormFields( Text( RichContentText.FootnoteReferenceLabel ), label, Text( RichContentText.FootnoteBodyText ), text,
                Text( RichContentText.FootnoteBacklinkLabel ), backlink ) );
    }
}
