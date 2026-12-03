namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private string? OperationFailure( Exception error, string operation, string? expectedContext = null )
        => _runtime.Failures.Describe( error, operation, expectedContext );

    private void ShowOperationFailure( Exception error, string operation, string? expectedContext = null )
    {
        if ( OperationFailure( error, operation, expectedContext ) is { } message )
        {
            GlobalStatus.Text = message;
        }
    }

    private static string CommandTitle( string id ) => StudioCommandCatalog.Definitions.FirstOrDefault( definition => definition.Id == id )?.Title ?? id switch
    {
        _ when id.StartsWith( FontFamilyCommandPrefix, StringComparison.Ordinal ) => UiText.Font,
        _ when id.StartsWith( FontSizeCommandPrefix, StringComparison.Ordinal ) => UiText.FontSize,
        _ when id.StartsWith( UpdateStylePrefix, StringComparison.Ordinal ) => UiText.UpdateStyleFromSelection,
        _ when id.StartsWith( SelectStylePrefix, StringComparison.Ordinal ) => UiText.Styles,
        _ => id
    };
}
