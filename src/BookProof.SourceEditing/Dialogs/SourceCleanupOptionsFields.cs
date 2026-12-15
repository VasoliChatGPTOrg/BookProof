namespace Vipl.BookProof.SourceEditing;

public sealed class SourceCleanupOptionsFields : WrapPanel
{
    private readonly CheckBox _empty = new()
    {
        Content = SourceEditingText.RemoveEmptyClassAttributes,
        IsChecked = true
    };
    private readonly CheckBox _duplicate = new()
    {
        Content = SourceEditingText.RemoveRepeatedClassTokens
    };
    private readonly CheckBox _emphasis = new()
    {
        Content = SourceEditingText.ConvertBIToSemanticStrongEm
    };

    public event EventHandler? Changed;

    public SourceCleanupOptionsFields()
    {
        Children.AddRange( [ _empty, _duplicate, _emphasis ] );
        foreach ( var field in Children.OfType<CheckBox>() )
        {
            field.IsCheckedChanged += ( _, _ ) => Changed?.Invoke( this, EventArgs.Empty );
        }
    }

    public SourceCleanupOptions Options => new( _empty.IsChecked == true, _duplicate.IsChecked == true, _emphasis.IsChecked == true );
}
