namespace Vipl.BookProof.App.Dialogs.Publication;

/// <summary>The attributes dialog's input: the element at the selection and the attribute names the active profile permits.</summary>
internal sealed record AttributeDialogRequest( AttributeTarget Target, ImmutableArray<string> Permitted );

/// <summary>
/// Edits the attributes of one element: each written attribute can be changed or removed, and one permitted attribute
/// can be added. The edit validates IDs and references when applied; Cancel changes nothing.
/// </summary>
internal sealed class AttributesDialog : StudioDialog
{
    private readonly ( ElementAttribute Attribute, TextBox Value, CheckBox Remove )[] _written;
    private readonly ComboBox _newName;
    private readonly TextBox _newValue;

    internal AttributesDialog( AttributeDialogRequest request )
    {
        Classes.Add( "studio-attributes-dialog" );
        Title = UiText.ElementAttributesTitle;
        _written = [ .. request.Target.Attributes.Select( ( attribute, index ) => ( attribute,
            TextField( "AttributeValue" + index, attribute.Value, attribute.Name ),
            Register( "AttributeRemove" + index, new CheckBox
            {
                Content = UiText.RemoveAttribute
            }, UiText.Format( UiText.RemoveNamedAttribute, attribute.Name ) ) ) ) ];
        _newName = Register( "AttributeNewName",
            new ComboBox
            {
                ItemsSource = request.Permitted.Where( name => request.Target.Attributes.All( attribute => attribute.Name != name ) ).Order( StringComparer.Ordinal ).ToArray(),
                PlaceholderText = UiText.AddAttribute,
                HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Stretch
            },
            UiText.AddAttribute );
        _newValue = TextField( "AttributeNewValue", "", UiText.NewAttributeValue );
        var fields = new StackPanel
        {
            Classes = { "studio-dialog-panel" }
        };
        foreach ( var ( attribute, value, remove ) in _written )
        {
            fields.Children.Add( StudioControls.Labeled( attribute.Name, StudioControls.Row( value, remove ) ) );
        }

        fields.Children.Add( Pair( UiText.AddAttribute, _newName, UiText.NewAttributeValue, _newValue ) );
        Content = ScrollingForm( [ DialogTitle( UiText.Format( UiText.AttributesOfElement, request.Target.Element ) ), WrappedText( UiText.AttributesExplanation ) ],
            PrimaryButton( UiText.ApplyAttributes, () => Candidate() ),
            fields );
    }

    /// <summary>The attributes the element should have: kept ones with their edited values, then the added one.</summary>
    internal ImmutableArray<ElementAttribute> Candidate()
    {
        var kept = _written.Where( written => written.Remove.IsChecked != true ).Select( written => written.Attribute with
        {
            Value = written.Value.Text ?? ""
        } );
        return _newName.SelectedItem is string name ? [ .. kept, new( name, _newValue.Text ?? "" ) ] : [ .. kept ];
    }
}
