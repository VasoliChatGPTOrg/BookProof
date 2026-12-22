using Avalonia.LogicalTree;

namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    /// <summary>
    /// The --mockup fixture's own entry point. A preview has no book actions, so production availability rules, which read
    /// only the session, leave its commands unavailable; the fixture fills the window with its sample book and shows every
    /// placed command and gallery card as available instead.
    /// </summary>
    private void PresentPreview( string screen )
    {
        var book = DocumentPreview.Sample;
        Title = UiText.PreviewWindowTitle;
        ProjectLabel.Text = book.Title;
        SaveLabel.Text = ControlsText.Preview;
        GlobalStatus.Text = ShellText.StaticPreviewStatus;
        DocumentStatus.Text = ControlsText.Format( ControlsText.TwoPartDetail, ControlsText.Revision, WorkspacePreview.Resource );
        _navigation.Tree.Items.Add( WorkspacePreview.Resources() );
        _navigation.Changes.ShowSample( book.Excerpts );
        foreach ( var tab in WorkspacePreview.Tabs( IconCommand( "close-tab", DocumentSurfacesText.CloseDocument, "close" ) ) )
        {
            DocumentTabs.Items.Add( tab );
        }
        EditorHost.Content = new WorkspacePreview( Panes, ( id, label, icon ) => Cmd( id, label, icon ) ).Document( screen );
        _correction.Caption.Text = UiText.Change1Of24OCRCorrection;
        _correction.Before.Text = book.OriginalSnippet;
        _correction.After.Text = book.RevisionSnippet;

        var galleryCards = this.GetLogicalDescendants().OfType<Button>().Where( button => button.Classes.Contains( StudioClasses.StyleCard ) );
        foreach ( var control in Commands.Values.SelectMany( controls => controls ).Concat( galleryCards ) )
        {
            control.IsEnabled = true;
        }
    }
}
