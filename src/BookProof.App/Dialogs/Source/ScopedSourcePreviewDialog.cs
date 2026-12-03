namespace Vipl.BookProof.App.Dialogs.Source;

internal sealed class ScopedSourcePreviewDialog : StudioDialog
{
    internal ScopedSourcePreviewDialog( string title, string scope, IReadOnlyList<SourceFileTransformation> files, string? report = null )
    {
        Title = title;
        Classes.Add( "studio-presentation-dialog" );
        var affected = new ListBox
        {
            ItemsSource = files.Select( file => UiText.Format( UiText.SourceScopeEditsInFile, file.Path, file.Stages.Sum( stage => stage.Changes.Count ) ) ).ToArray(),
            MaxHeight = StudioLayout.Number( "TypographyDialog.RulesHeight" )
        };
        StudioControls.Describe( affected, UiText.OptimizationAffectedFiles );
        var apply = PrimaryButton( UiText.Apply, () => true );
        apply.IsEnabled = files.Count > 0;
        var headings = new List<Control> { DialogTitle( title ), StudioControls.WrappedText( scope ) };
        if ( report is not null )
        {
            headings.Add( StudioControls.WrappedText( report ) );
        }
        headings.Add( StudioControls.Text( UiText.OptimizationAffectedFiles ) );
        Content = ScrollingForm( headings, apply, affected );
    }
}
