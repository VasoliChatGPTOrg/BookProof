namespace Vipl.BookProof.App.Dialogs.Publication;

/// <summary>
/// Edits the revision's package metadata: title, author, language, identifier and the value of every other existing
/// metadata element. Elements without a single value are listed and kept; nothing is removed, and Cancel changes nothing.
/// </summary>
internal sealed class MetadataDialog : StudioDialog
{
    private readonly TextBox _title, _creator, _language, _identifier;
    private readonly ( MetadataEntry Entry, TextBox? Field )[] _others;

    internal MetadataDialog( MetadataForm current )
    {
        Classes.Add( "studio-metadata-dialog" );
        Title = UiText.BookMetadata;
        _title = TextField( "MetadataTitle", current.Title, UiText.MetadataTitle );
        _creator = TextField( "MetadataCreator", current.Creator, UiText.MetadataAuthor );
        _language = TextField( "MetadataLanguage", current.Language, UiText.MetadataLanguage );
        _identifier = TextField( "MetadataIdentifier", current.Identifier, UiText.MetadataIdentifier );
        _others = [ .. current.Others.Select( entry => ( entry, entry.Editable ? TextField( "Metadata" + entry.Position, entry.Value, entry.Name ) : null ) ) ];
        var others = new StackPanel
        {
            Classes = { "studio-dialog-panel" }
        };
        foreach ( var ( entry, field ) in _others )
        {
            others.Children.Add( StudioControls.Labeled( entry.Name, field ?? ( Control ) WrappedText( UiText.Format( UiText.MetadataKeptUnchanged, entry.Value ) ) ) );
        }

        Content = ScrollingForm( [
            DialogTitle( Title ),
            WrappedText( UiText.MetadataExplanation ),
            StudioControls.Labeled( UiText.MetadataTitle, _title ),
            Pair( UiText.MetadataAuthor, _creator, UiText.MetadataLanguage, _language ),
            StudioControls.Labeled( UiText.MetadataIdentifier, _identifier ),
            StudioControls.Text( UiText.OtherMetadata, "muted" ) ],
            PrimaryButton( UiText.ApplyMetadata, () => Candidate() ),
            others );
    }

    /// <summary>
    /// The metadata the dialog describes; the Core edit validates it and writes only the changed values. Every member of the
    /// form comes from a field, so the form is constructed, and a member added to it must be given here.
    /// </summary>
    internal MetadataForm Candidate() => new( Title: _title.Text ?? "",
        Creator: _creator.Text ?? "",
        Language: _language.Text ?? "",
        Identifier: _identifier.Text ?? "",
        Others: [ .. _others.Select( other => other.Field is { } field ? other.Entry with
        {
            Value = field.Text ?? ""
        } : other.Entry ) ] );
}
