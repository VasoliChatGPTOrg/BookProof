using Vipl.BookProof.Formatting.Localization;

namespace Vipl.BookProof.App.Dialogs;

/// <summary>The surviving style and the styles merged into it.</summary>
internal sealed record StyleMergeChoice( string SurvivorId, ImmutableArray<string> MergedIds );

/// <summary>
/// Chooses a surviving style and the styles to merge into it. Styles that define the survivor's tag with its properties
/// start checked; any other style, such as a heading or quotation that only looks alike, is merged only when checked. The
/// preview counts the moved references and the definitions that leave the catalog.
/// </summary>
internal sealed class StyleMergeDialog : StyleCatalogDialog
{
    private StyleMergeChoice? _choice;

    internal StyleMergeDialog( StyleCatalogRequest catalog, ImmutableArray<ImmutableArray<NamedStyle>> candidates, Func<string, IReadOnlyCollection<string>, StyleMergePreview> preview )
    {
        var styles = catalog.Styles;
        Title = FormattingText.RibbonMergeSimilarStyles;
        Classes.Add( StudioClasses.StyleMergeDialog );
        var options = StyleOptions( catalog );
        var initial = styles.FirstOrDefault( style => style.Id == catalog.SelectedStyleId && candidates.Any( group => group.Any( member => member.Id == style.Id ) ) )
            ?? candidates.FirstOrDefault().FirstOrDefault() ?? styles[ 0 ];
        var survivor = ChoiceField( "StyleMergeSurvivor", options, initial, FormattingText.StyleMergeSurvivor );
        var merged = new StackPanel
        {
            Classes = { StudioClasses.DialogForm }
        };
        var status = Register( "StyleMergeStatus", WrappedText( "" ) );
        var merge = PrimaryButton( FormattingText.StyleMergeAction, () => _choice );
        Register( "StyleMergeMerge", merge );
        CheckBox[] boxes;

        survivor.SelectionChanged += ( _, _ ) => Rebuild();
        Rebuild();
        Content = ScrollingForm( [ DialogTitle( Title ), WrappedText( FormattingText.StyleMergeHelp ), Text( FormattingText.StyleMergeSurvivor ), survivor ],
            merge,
            new StackPanel
            {
                Classes = { StudioClasses.DialogForm },
                Children = { Text( FormattingText.StyleMergeMembers ), merged, status }
            } );
        return;

        void Refresh()
        {
            _choice = null;
            var keep = ( ( DialogOption<NamedStyle> ) survivor.SelectedItem! ).Value;
            string[] ids = [ .. boxes.Where( box => box.IsChecked == true && ( string ) box.Tag! != keep.Id ).Select( box => ( string ) box.Tag! ) ];
            try
            {
                var result = preview( keep.Id, ids );
                status.Text = PreviewStatus( result.DraftConflicts, UiText.Format( FormattingText.StyleMergeSummary, result.Replaced, result.Removed.Length ) );
                if ( result.DraftConflicts.IsEmpty && ( result.Replaced > 0 || !result.Removed.IsEmpty ) )
                {
                    _choice = new( keep.Id, [ .. ids ] );
                }
            }
            catch ( BookOperationRefusedException refused )
            {
                status.Text = refused.Message;
            }

            merge.IsEnabled = _choice is not null;
        }

        void Rebuild()
        {
            var keep = ( ( DialogOption<NamedStyle> ) survivor.SelectedItem! ).Value;
            var group = candidates.FirstOrDefault( candidate => candidate.Any( member => member.Id == keep.Id ) );
            boxes = [ .. styles.Where( style => style.Id != keep.Id ).Select( style => new CheckBox
            {
                Content = BookStyles.DisplayName( style ),
                Tag = style.Id,
                IsChecked = !group.IsDefault && group.Any( member => member.Id == style.Id )
            } ) ];
            merged.Children.Clear();
            merged.Children.AddRange( boxes );
            foreach ( var box in boxes )
            {
                box.IsCheckedChanged += ( _, _ ) => Refresh();
            }

            Refresh();
        }
    }
}
