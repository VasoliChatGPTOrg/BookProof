using Avalonia.Layout;
using Vipl.BookProof.BlockEditing;

namespace Vipl.BookProof.SourceEditing;

/// <summary>The attributes dialog's input: the element at the selection and the attribute names the active profile permits.</summary>
public sealed record AttributeDialogRequest( AttributeTarget Target, ImmutableArray<string> Permitted );

/// <summary>
/// Edits the attributes of one element: each written attribute can be changed or removed, and one permitted attribute
/// can be added. The edit validates IDs and references when applied; Cancel changes nothing.
/// </summary>
public sealed class AttributesDialog : DialogView
{
    private readonly ( ElementAttribute Attribute, TextBox Value, CheckBox Remove )[] _written;
    private readonly ComboBox _newName;
    private readonly TextBox _newValue;

    public AttributesDialog( AttributeDialogRequest request )
    {
        Classes.Add( StudioClasses.AttributesDialog );
        Title = SourceEditingText.ElementAttributesTitle;
        _written = [ .. request.Target.Attributes.Select( ( attribute, index ) => ( attribute,
            Forms.TextField( "AttributeValue" + index, attribute.Value, attribute.Name ),
            Forms.Register( "AttributeRemove" + index, new CheckBox
            {
                Content = SourceEditingText.RemoveAttribute
            }, ControlsText.Format( SourceEditingText.RemoveNamedAttribute, attribute.Name ) ) ) ) ];
        _newName = Forms.Register( "AttributeNewName",
            new ComboBox
            {
                ItemsSource = request.Permitted.Where( name => request.Target.Attributes.All( attribute => attribute.Name != name ) ).Order( StringComparer.Ordinal ).ToArray(),
                PlaceholderText = SourceEditingText.AddAttribute,
                HorizontalAlignment = HorizontalAlignment.Stretch
            },
            SourceEditingText.AddAttribute );
        _newValue = Forms.TextField( "AttributeNewValue", "", SourceEditingText.NewAttributeValue );
        var fields = new StackPanel
        {
            Classes = { StudioClasses.DialogPanel }
        };
        foreach ( var ( attribute, value, remove ) in _written )
        {
            fields.Children.Add( Labeled( attribute.Name, Row( value, remove ) ) );
        }

        fields.Children.Add( Pair( SourceEditingText.AddAttribute, _newName, SourceEditingText.NewAttributeValue, _newValue ) );
        Content = Forms.ScrollingForm( [ DialogTitle( ControlsText.Format( SourceEditingText.AttributesOfElement, request.Target.Element ) ), WrappedText( SourceEditingText.AttributesExplanation ) ],
            Forms.PrimaryButton( SourceEditingText.ApplyAttributes, () => Candidate() ),
            fields );
    }

    /// <summary>The attributes the element should have: kept ones with their edited values, then the added one.</summary>
    public ImmutableArray<ElementAttribute> Candidate()
    {
        var kept = _written.Where( written => written.Remove.IsChecked != true ).Select( written => written.Attribute with
        {
            Value = written.Value.Text ?? ""
        } );
        return _newName.SelectedItem is string name ? [ .. kept, new( name, _newValue.Text ?? "" ) ] : [ .. kept ];
    }
}
