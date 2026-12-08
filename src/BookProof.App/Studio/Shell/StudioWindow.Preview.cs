using Avalonia.LogicalTree;

namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    /// <summary>
    /// The --mockup fixture's own entry point. A preview has no book actions, so production availability rules, which read
    /// only the session, leave its commands unavailable; the fixture shows every placed command and gallery card as available
    /// and fills the correction panel with its sample change instead.
    /// </summary>
    private void PresentPreview()
    {
        var galleryCards = this.GetLogicalDescendants().OfType<Button>().Where( button => button.Classes.Contains( StudioClasses.StyleCard ) );
        foreach ( var control in Commands.Values.SelectMany( controls => controls ).Concat( galleryCards ) )
        {
            control.IsEnabled = true;
        }

        _correction.Caption.Text = UiText.Change1Of24OCRCorrection;
        _correction.Before.Text = Preview.OriginalSnippet;
        _correction.After.Text = Preview.RevisionSnippet;
    }
}
