namespace Vipl.BookProof.SourceEditing;

public sealed class ScopedSourcePreviewDialog : DialogView
{
    public ScopedSourcePreviewDialog( string title, string scope, IReadOnlyList<SourceFileTransformation> files, string? report = null )
    {
        Title = title;
        Classes.Add( StudioClasses.PresentationDialog );
        var affected = new ListBox
        {
            ItemsSource = files.Select( file => ControlsText.Format( SourceEditingText.SourceScopeEditsInFile, file.Path, file.Stages.Sum( stage => stage.Changes.Count ) ) ).ToArray(),
            MaxHeight = StudioLayout.Number( "TypographyDialog.RulesHeight" )
        };
        Describe( affected, ControlsText.OptimizationAffectedFiles );
        var apply = Forms.PrimaryButton( ControlsText.Apply, () => true );
        apply.IsEnabled = files.Count > 0;
        var headings = new List<Control> { DialogTitle( title ), WrappedText( scope ) };
        if ( report is not null )
        {
            headings.Add( WrappedText( report ) );
        }
        headings.Add( Text( ControlsText.OptimizationAffectedFiles ) );
        Content = Forms.ScrollingForm( headings, apply, affected );
    }
}
