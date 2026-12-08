namespace Vipl.BookProof.App.Dialogs.Notes;

internal sealed class FootnoteDialog : StudioDialog
{
    internal FootnoteDialog( SourceFootnoteTarget target, bool canSet )
    {
        Classes.Add( StudioClasses.FootnoteDialog );
        Title = UiText.InsertOrEditFootnote;
        SizeToContent = SizeToContent.Height;
        var label = TextField( "FootnoteLabel", target.Label, UiText.FootnoteReferenceLabel );
        var text = TextField( "FootnoteText", target.Text, UiText.FootnoteBodyText );
        text.AcceptsReturn = true;
        text.TextWrapping = TextWrapping.Wrap;
        text.Classes.Add( StudioClasses.NoteBody );
        var backlink = TextField( "FootnoteBacklink", target.Backlink, UiText.FootnoteBacklinkLabel );
        var apply = new Button
        {
            Content = UiText.ApplyFootnote,
            IsDefault = true,
            IsEnabled = canSet,
            Classes = { StudioClasses.Primary }
        };
        apply.Click += ( _, _ ) => Close( new FootnoteEdit( label.Text ?? "", text.Text ?? "", backlink.Text ?? "" ) );
        Content = ScrollingForm( [
            DialogTitle( Title ),
            WrappedText( canSet ? UiText.FootnoteEditingHelp : UiText.ProfileDisallowsFootnoteHelp ),
            WrappedText( UiText.Format( UiText.FootnoteTargetContext, target.ReferencePath, target.NotePath, target.References ) )
            ],
            apply,
            FormFields( Text( UiText.FootnoteReferenceLabel ), label, Text( UiText.FootnoteBodyText ), text,
                Text( UiText.FootnoteBacklinkLabel ), backlink ) );
    }
}
