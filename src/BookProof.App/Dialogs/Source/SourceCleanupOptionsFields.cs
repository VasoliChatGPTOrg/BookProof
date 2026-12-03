namespace Vipl.BookProof.App.Dialogs.Source;

internal sealed class SourceCleanupOptionsFields : WrapPanel
{
    private readonly CheckBox _empty = new()
    {
        Content = UiText.RemoveEmptyClassAttributes,
        IsChecked = true
    };
    private readonly CheckBox _duplicate = new()
    {
        Content = UiText.RemoveRepeatedClassTokens
    };
    private readonly CheckBox _emphasis = new()
    {
        Content = UiText.ConvertBIToSemanticStrongEm
    };

    internal event EventHandler? Changed;

    internal SourceCleanupOptionsFields()
    {
        Children.AddRange( [ _empty, _duplicate, _emphasis ] );
        foreach ( var field in Children.OfType<CheckBox>() )
        {
            field.IsCheckedChanged += ( _, _ ) => Changed?.Invoke( this, EventArgs.Empty );
        }
    }

    internal SourceCleanupOptions Options => new( _empty.IsChecked == true, _duplicate.IsChecked == true, _emphasis.IsChecked == true );
}
