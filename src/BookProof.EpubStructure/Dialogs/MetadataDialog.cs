namespace Vipl.BookProof.EpubStructure;

/// <summary>
/// Edits the revision's package metadata: title, author, language, identifier and the value of every other existing
/// metadata element. Elements without a single value are listed and kept; nothing is removed, and Cancel changes nothing.
/// </summary>
public sealed class MetadataDialog : DialogView
{
    private readonly TextBox _title, _creator, _language, _identifier;
    private readonly ( MetadataEntry Entry, TextBox? Field )[] _others;

    public MetadataDialog( MetadataForm current, MetadataValue first = MetadataValue.Title )
    {
        Classes.Add( StudioClasses.MetadataDialog );
        Title = EpubStructureText.BookMetadata;
        _title = Forms.TextField( "MetadataTitle", current.Title, EpubStructureText.MetadataTitle );
        _creator = Forms.TextField( "MetadataCreator", current.Creator, EpubStructureText.MetadataAuthor );
        _language = Forms.TextField( "MetadataLanguage", current.Language, EpubStructureText.MetadataLanguage );
        _identifier = Forms.TextField( "MetadataIdentifier", current.Identifier, EpubStructureText.MetadataIdentifier );
        _others = [ .. current.Others.Select( entry => ( entry, entry.Editable ? Forms.TextField( "Metadata" + entry.Position, entry.Value, entry.Name ) : null ) ) ];
        var others = new StackPanel
        {
            Classes = { StudioClasses.DialogPanel }
        };
        foreach ( var ( entry, field ) in _others )
        {
            others.Children.Add( Labeled( entry.Name, field ?? ( Control ) WrappedText( ControlsText.Format( EpubStructureText.MetadataKeptUnchanged, entry.Value ) ) ) );
        }

        Content = Forms.ScrollingForm( [
            DialogTitle( Title ),
            WrappedText( EpubStructureText.MetadataExplanation ),
            Labeled( EpubStructureText.MetadataTitle, _title ),
            Pair( EpubStructureText.MetadataAuthor, _creator, EpubStructureText.MetadataLanguage, _language ),
            Labeled( EpubStructureText.MetadataIdentifier, _identifier ),
            Text( EpubStructureText.OtherMetadata, StudioClasses.Muted ) ],
            Forms.PrimaryButton( EpubStructureText.ApplyMetadata, Candidate ),
            others );
        Opened += ( _, _ ) => FieldOf( first ).Focus();
    }

    private TextBox FieldOf( MetadataValue value ) => value switch
    {
        MetadataValue.Language => _language,
        MetadataValue.Identifier => _identifier,
        _ => _title
    };

    /// <summary>
    /// The metadata the dialog describes; the Core edit validates it and writes only the changed values. Every member of the
    /// form comes from a field, so the form is constructed, and a member added to it must be given here.
    /// </summary>
    public MetadataForm Candidate() => new( Title: _title.Text ?? "",
        Creator: _creator.Text ?? "",
        Language: _language.Text ?? "",
        Identifier: _identifier.Text ?? "",
        Others: [ .. _others.Select( other => other.Field is { } field ? other.Entry with
        {
            Value = field.Text ?? ""
        } : other.Entry ) ] );
}
