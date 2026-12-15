using Vipl.BookProof.Formatting.Localization;

namespace Vipl.BookProof.App.Dialogs.Source;

internal sealed class ScopedSourcePreviewDialog : StudioDialog
{
    internal ScopedSourcePreviewDialog( string title, string scope, IReadOnlyList<SourceFileTransformation> files, string? report = null )
    {
        Title = title;
        Classes.Add( StudioClasses.PresentationDialog );
        var affected = new ListBox
        {
            ItemsSource = files.Select( file => UiText.Format( UiText.SourceScopeEditsInFile, file.Path, file.Stages.Sum( stage => stage.Changes.Count ) ) ).ToArray(),
            MaxHeight = StudioLayout.Number( "TypographyDialog.RulesHeight" )
        };
        Describe( affected, FormattingText.OptimizationAffectedFiles );
        var apply = PrimaryButton( ControlsText.Apply, () => true );
        apply.IsEnabled = files.Count > 0;
        var headings = new List<Control> { DialogTitle( title ), WrappedText( scope ) };
        if ( report is not null )
        {
            headings.Add( WrappedText( report ) );
        }
        headings.Add( Text( FormattingText.OptimizationAffectedFiles ) );
        Content = ScrollingForm( headings, apply, affected );
    }
}
