namespace Vipl.BookProof.App.Dialogs.References;

internal enum ReferenceImportScope
{
    Project, Local
}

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
            import.IsEnabled = preview is { Added.IsEmpty: false };
            summary.IsVisible = preview is not null;
            titles.IsVisible = import.IsEnabled;
            if ( preview is null )
                return;
            var total = preview.Added.Length + preview.Duplicates + preview.Conflicts + preview.Invalid;
            summary.Text = UiText.Format( ReferenceUiText.ReferenceImportSummary, total, preview.Added.Length, preview.Duplicates, preview.Conflicts,
                preview.Invalid );
            titles.Text = string.Join( Environment.NewLine, preview.Added.Take( 8 ).Select( item => PreviewTitle( item.Metadata.Title ?? item.Key.Item ) ) );
        }
    }

    private static string PreviewTitle( string title )
    {
        const int limit = 160;
        if ( title.Length <= limit )
            return title;
        var length = char.IsHighSurrogate( title[ limit - 2 ] ) ? limit - 2 : limit - 1;
        return title[ .. length ] + "…";
    }
}
