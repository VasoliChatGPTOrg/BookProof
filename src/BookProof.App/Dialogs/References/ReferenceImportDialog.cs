namespace Vipl.BookProof.App.Dialogs.References;

internal sealed class ReferenceImportDialog : StudioDialog
{
    internal ReferenceImportDialog( string filename, ReferenceImportPreview local, ReferenceImportPreview? project )
    {
        Title = UiText.ImportBibliographicLibrary;
        Classes.Add( StudioClasses.PresentationDialog );
        var localOption = new DialogOption<ReferenceImportScope?>( ReferenceImportScope.Local, ReferenceUiText.ReferenceImportLocal );
        var choose = new DialogOption<ReferenceImportScope?>( null, ReferenceUiText.ReferenceImportChooseDestination );
        var destination = ChoiceField<ReferenceImportScope?>( "ReferenceImportDestination", project is null ? [ choose, localOption ] :
            [ choose, new( ReferenceImportScope.Project, ReferenceUiText.ReferenceImportProject ), localOption ], null, ReferenceUiText.ReferenceImportDestination );
        var summary = WrappedText( "" );
        var titles = WrappedText( "" );
        var import = PrimaryButton( UiText.RibbonImport, () => Scope() );
        Content = ScrollingForm( [ DialogTitle( Title ), WrappedText( filename ) ], import,
            new StackPanel
            {
                Classes = { StudioClasses.DialogForm },
                Children = { destination, summary, titles }
            } );
        destination.SelectionChanged += ( _, _ ) => Update();
        Update();
        return;

        ReferenceImportScope? Scope() => ( destination.SelectedItem as DialogOption<ReferenceImportScope?> )?.Value;

        void Update()
        {
            var preview = Scope() switch
            {
                ReferenceImportScope.Project => project,
                ReferenceImportScope.Local => local,
                _ => null
            };
            import.IsEnabled = preview is { CanImport: true };
            summary.IsVisible = preview is not null;
            titles.IsVisible = import.IsEnabled;
            if ( preview is null )
                return;
            summary.Text = preview.Summary;
            titles.Text = preview.Titles;
        }
    }
}
