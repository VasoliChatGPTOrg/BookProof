namespace Vipl.BookProof.DocumentSurfaces;

/// <summary>What a pane header and the status bar call the edit state of the source a document view shows.</summary>
public static class DocumentEditState
{
    public static string Caption( bool readOnly, bool modified, bool invalid ) => ( readOnly, modified, invalid ) switch
    {
        ( true, _, true ) => DocumentSurfacesText.ReadOnlyInvalidSource,
        ( false, true, true ) => DocumentSurfacesText.InvalidDraft,
        ( false, false, true ) => DocumentSurfacesText.InvalidSource,
        ( _, true, false ) => ControlsText.Draft,
        ( true, false, false ) => ControlsText.ReadOnly,
        _ => ControlsText.Editable
    };
}
