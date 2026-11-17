using Avalonia.Controls;
using Avalonia.Automation;
using Avalonia;
using Avalonia.Controls.Templates;
using Avalonia.Media;
using BookProof.Core;

namespace BookProof.App;

public sealed partial class StudioWindow
{
    private void SetWorkMode( WorkMode mode )
    {
        State.Mode = mode;
        Ribbon.SelectedIndex = mode == WorkMode.Edit ? 1:3;
        if ( mode == WorkMode.Edit && Session.Project.After is { } revision )
        {
            State.ActiveSide = BookSide.Revision;
            State.PdfFocused = false;
            State.ActivePath = State.ActiveResources.GetValueOrDefault( BookSide.Revision );
            State.ActivePath = State.ResourceFor( BookSide.Revision, revision );
        }
        SelectNavigatorTool( mode == WorkMode.Edit ? 1:0 );
        SelectBottomTool( mode == WorkMode.Edit ? 1:0 );
        UpdateWorkModeControls( );
    }
    private void UpdateWorkModeControls( )
    {
        this.FindControl<TabItem>( "StudioCorrectionTab" ) !.IsVisible = State.Mode == WorkMode.Compare;
        var tools = this.FindControl<TabControl>( "StudioToolTabs" ) !;
        if ( State.Mode == WorkMode.Edit && ( ToolDock?.IsSelected( "correction" ) ?? tools.SelectedIndex == 0 ) )
        {
            SelectBottomTool( 1 );
        }
    }
    private readonly Dictionary<TextChange, string> _changeGroupHeaders = [ ];
    private string ChangeFile( TextChange change )
    {
        var before = _liveComparison?.Before.BlockAt( change.BeforeStart )?.Document;
        var after = _liveComparison?.After.BlockAt( change.AfterStart )?.Document;
        return change.Kind == "Removed" ? "Original · " + ( before ?? "Unknown resource" ):"Revision · " + ( after ?? before ?? "Unknown resource" );
    }
    private void FilterLiveChanges( bool selectFirst = true )
    {
        var list = this.FindControl<ListBox>( "StudioChanges" ) !;
        list.ItemTemplate ??= new FuncDataTemplate<TextChange>( ( change, _ )=>
        {
            if ( change == null )
                return new TextBlock( );
            var block = change.Kind == "Removed" ? _liveComparison?.Before.BlockAt( change.BeforeStart ):_liveComparison?.After.BlockAt( change.AfterStart ) ?? _liveComparison?.Before.BlockAt( change.BeforeStart );
            var title = $"{change.Number:00}  {change.Kind}";
            var groupLabel = ChangeFile( change );
            var row = new StackPanel
            {
                Spacing = 4
            };
            if ( _changeGroupHeaders.TryGetValue( change, out var heading ) )
            {
                row.Children.Add( new TextBlock
                {
                    Text = heading,
                    FontWeight = FontWeight.SemiBold,
                    TextWrapping = TextWrapping.Wrap,
                    Classes =
                    {
                        "studio-change-group"
                    }
                } );
            }

            var text = change.Kind == "Added" ? change.AfterText:change.Kind == "Removed" ? change.BeforeText:change.BeforeText + " → " + change.AfterText;
            var border = new Border
            {
                Padding = new Thickness( 4, 8 ),
                BorderThickness = new Thickness( 0, 0, 0, 1 ),
                BorderBrush = this.FindResource( "Studio.Border" ) as IBrush,
                Child = Row( Glyph( change.Kind == "Added" ? "plus":change.Kind == "Removed" ? "reject":"edit" ),
new StackPanel
{
    Spacing = 4,
    Children =
    {
        Text( title, "strong" ),
        Text( System.IO.Path.GetFileName( block?.Document ?? "" ) + " · " + ( string.IsNullOrEmpty( block?.Label ) ? block?.Kind ?? "Text":block.Label ),
"muted" ),
        new TextBlock
                        {
                            Text = text,
            TextWrapping = TextWrapping.Wrap,
            MaxWidth = 192,
            MaxLines = 3,
            TextTrimming = TextTrimming.CharacterEllipsis
                        }
    }
} )
            };
            AutomationProperties.SetName( border, groupLabel + " · " + title + " · " + text );
            ToolTip.SetTip( border, groupLabel );
            row.Children.Add( border );
            return row;
        } );
        var filter = this.FindControl<ComboBox>( "StudioReviewFilter" ) !.SelectedIndex;
        var query = this.FindControl<TextBox>( "StudioChangeSearch" ) !.Text ?? "";
        var all = _liveComparison?.Changes ?? [ ];
        var visible = all.Where( c=>filter == 0 || ( filter == 1 ? ! Session.Project.Reviewed.Contains( c.Fingerprint ):Session.Project.Reviewed.Contains( c.Fingerprint ) ) )
            .Where( c=>( c.BeforeText + " " + c.AfterText + " " + c.Kind + " " + ChangeFile( c ) + " " + _liveComparison?.Before.BlockAt( c.BeforeStart )?.Document + " " + _liveComparison?.After.BlockAt( c.AfterStart )?.Document ).Contains( query, StringComparison.OrdinalIgnoreCase ) ).ToList( );
        _changeGroupHeaders.Clear( );
        if ( State.GroupChangesByFile )
        {
            visible = visible.OrderBy( ChangeFile, StringComparer.Ordinal ).ThenBy( c=>c.Number ).ToList( );
            foreach ( var group in visible.GroupBy( ChangeFile ) )
            {
                _changeGroupHeaders[ group.First( ) ] = group.Key + " · " + group.Count( ) + ( group.Count( ) == 1 ? " change":" changes" );
            }
        }
        foreach ( var menu in ( Commands.GetValueOrDefault( "group-changes-file" ) ?? [ ] ).OfType<MenuItem>( ) )
        {
            menu.IsChecked = State.GroupChangesByFile;
        }

        var wasRendering = _rendering;
        _rendering = true;
        try
        {
            list.ItemsSource = null;
            list.Items.Clear( );
            list.ItemsSource = visible;
            _liveChange = visible.FirstOrDefault( c=>c.Fingerprint == _liveChange?.Fingerprint ) ?? ( selectFirst ? visible.FirstOrDefault( ):null );
            list.SelectedItem = _liveChange;
            this.FindControl<TextBlock>( "StudioChangeCount" ) !.Text = $"{visible.Count} of {all.Count} changes";
            var reviewed = all.Count( c=>Session.Project.Reviewed.Contains( c.Fingerprint ) );
            this.FindControl<TextBlock>( "StudioReviewedCount" ) !.Text = $"{reviewed} reviewed";
            this.FindControl<TextBlock>( "StudioReviewProgressLabel" ) !.Text = $"{reviewed} of {all.Count} reviewed";
            this.FindControl<ProgressBar>( "StudioReviewProgress" ) !.Value = all.Count == 0 ? 0:100d * reviewed / all.Count;
        }
        finally
        {
            _rendering = wasRendering;
        }
        UpdateComparisonFreshness( );
        if ( ! wasRendering )
        {
            UpdateLiveCorrection( );
        }
    }
    private void UpdateComparisonFreshness( )
    {
        var label = this.FindControl<TextBlock>( "StudioChangeCount" ) !;
        var count = this.FindControl<ListBox>( "StudioChanges" ) !.ItemCount;
        var total = _liveComparison?.Changes.Count ?? 0;
        var draft = Session.Buffers.Any( b=>b.Side == BookSide.Revision && b.Modified );
        var stale = _liveComparison != null && ! _analysis.IsComparisonCurrent( Session.Project );
        label.Text = $"{count} of {total} changes" + ( draft ? " · committed / drafts pending":stale ? " · stale":"" );
        var help = draft ? "Comparison describes committed sources; revision drafts are pending and have not been compared.":stale ? "The committed source changed. Comparison will update on refresh.":"Comparison describes the current committed sources.";
        Describe( label, label.Text, help );
    }
    private void UpdateLiveCorrection( )
    {
        UpdateSelectedChangeDetails( );
        this.FindControl<TextBox>( "StudioBeforeChange" ) !.Text = _liveChange?.BeforeText ?? "";
        this.FindControl<TextBox>( "StudioAfterChange" ) !.Text = _liveChange?.AfterText ?? "";
        this.FindControl<TextBlock>( "StudioCorrectionCaption" ) !.Text = _liveChange == null ? "No selected change":$"Change {_liveChange.Number} of {_liveComparison?.Changes.Count ?? 0} · {_liveChange.Kind} · {( Session.Project.Reviewed.Contains( _liveChange.Fingerprint ) ? "Reviewed":"Pending" )} · {ContentScopeLabel( Session.Project.Options.Scope )}";
        foreach ( var button in ( Commands.GetValueOrDefault( "reviewed" ) ?? [ ] ).OfType<Button>( ) )
        {
            var label = _liveChange != null && Session.Project.Reviewed.Contains( _liveChange.Fingerprint ) ? "Mark pending":"Mark reviewed";
            button.Content = Row( Glyph( "reviewed" ), Text( label ) );
            Describe( button, label );
        }
        foreach ( var id in new[ ]
        {
            "accept",
            "reviewed",
            "restore",
            "apply-next"
        } )
        {
            foreach ( var control in Commands.GetValueOrDefault( id ) ?? [ ] )
            {
                control.IsEnabled = _liveChange != null;
            }
        }

        var list = this.FindControl<ListBox>( "StudioChanges" ) !;
        foreach ( var id in new[ ]
        {
            "previous",
            "next"
        } )
        {
            foreach ( var control in Commands.GetValueOrDefault( id ) ?? [ ] )
            {
                control.IsEnabled = list.ItemCount > 0;
                ToolTip.SetTip( control, id == "previous" ? "Previous visible change (Alt+Up)":"Next visible change (Alt+Down)" );
            }
        }
    }
    private void UpdateEditorContext( )
    {
        foreach ( var item in ( Commands.GetValueOrDefault( "paper-theme" ) ?? [ ] ).OfType<MenuItem>( ) )
        {
            item.ToggleType = MenuItemToggleType.CheckBox;
            item.IsChecked = State.DarkPaper;
            ToolTip.SetTip( item, "Display dark document paper without changing book colors or the PDF scan." );
        }
        foreach ( var id in new[ ]
        {
            "language",
            "element-language",
            "document-language",
            "format-source",
            "clean-html",
            "source-view-preferences",
            "document-view-preferences",
            "reset-document-view"
        } )
        {
            foreach ( var control in Commands.GetValueOrDefault( id ) ?? [ ] )
            {
                control.IsEnabled = CommandUnavailable( id ) == null;
            }
        }

        var code = State.Editor == EditorView.Code;
        foreach ( var item in ( Commands.GetValueOrDefault( "ruler" ) ?? [ ] ).OfType<MenuItem>( ) )
        {
            item.ToggleType = MenuItemToggleType.CheckBox;
            item.IsChecked = State.ShowRuler;
        }
        var content = Session.BookFor( State.ActiveSide )?.AllDocuments.Any( d=>d.Path == State.ActivePath ) == true;
        foreach ( var control in Commands.GetValueOrDefault( "view-code" ) ?? [ ] )
        {
            control.IsEnabled = State.ActivePath != null && ! _pdfFocused;
        }

        foreach ( var id in new[ ]
        {
            "view-split",
            "view-design"
        } )
        {
            foreach ( var control in Commands.GetValueOrDefault( id ) ?? [ ] )
            {
                control.IsEnabled = content && ! _pdfFocused;
            }
        }

        foreach ( var id in new[ ]
        {
            "pages",
            "ruler"
        } )
        {
            foreach ( var control in Commands.GetValueOrDefault( id ) ?? [ ] )
            {
                control.IsEnabled = content && ! code && ! _pdfFocused;
                ToolTip.SetTip( control, code ? "Available in Design or Split view; source code is continuous.":id == "pages" ? "Show document pages":"Show the optional ruler" );
            }
        }

        foreach ( var id in new[ ]
        {
            "current-html",
            "entire-epub",
            "continuous"
        } )
        {
            foreach ( var control in Commands.GetValueOrDefault( id ) ?? [ ] )
            {
                control.IsEnabled = ! _pdfFocused;
            }
        }

        foreach ( var id in new[ ]
        {
            "view-code",
            "view-split",
            "view-design"
        } )
        {
            foreach ( var control in Commands.GetValueOrDefault( id ) ?? [ ] )
            {
                control.IsVisible = ! _pdfFocused;
            }
        }

        foreach ( var ( id, view ) in new[ ]
        {
            ( "view-code", EditorView.Code ),
            ( "view-split", EditorView.Split ),
            ( "view-design", EditorView.Design )
        } )
        {
            foreach ( var control in Commands.GetValueOrDefault( id ) ?? [ ] )
            {
                var active = ! _pdfFocused && State.ActivePath is { } path && Session.BookFor( State.ActiveSide )?.Resources.ContainsKey( path ) == true && State.Editor == view;
                control.Classes.Set( "studio-editor-active", active );
                AutomationProperties.SetName( control, view + " view" + ( active ? " (active)":"" ) );
                var description = view switch
                {
                    EditorView.Code=>"Show the current resource as source code.",
                    EditorView.Split=>"Show linked Code and Design for the current HTML.",
                    _=>"Show the current HTML in Design."
                };
                AutomationProperties.SetHelpText( control, ( active ? "Active view. ":"" ) + description + " View changes preserve drafts." + ( control.IsEnabled ? "":" Select an HTML resource first." ) );
            }
        }
    }
    private async Task MoveLiveChangeAsync( int delta )
    {
        var list = this.FindControl<ListBox>( "StudioChanges" ) !;
        if ( list.ItemCount == 0 )
        {
            GlobalStatus.Text = "No changes match the current filters.";
            return;
        }
        var next = list.SelectedIndex < 0 ? ( delta < 0 ? list.ItemCount - 1:0 ):Math.Clamp( list.SelectedIndex + delta, 0, list.ItemCount - 1 );
        if ( next == list.SelectedIndex )
        {
            GlobalStatus.Text = delta < 0 ? "First visible change":"Last visible change";
            return;
        }
        list.SelectedIndex = next;
        if ( list.SelectedItem != null )
        {
            list.ScrollIntoView( list.SelectedItem );
        }

        await SelectedChangeTask;
    }
}
