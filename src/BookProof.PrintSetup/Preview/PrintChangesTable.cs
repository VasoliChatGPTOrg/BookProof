using Avalonia.Automation;
using Avalonia.Controls.Documents;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Interactivity;

namespace Vipl.BookProof.PrintSetup;

/// <summary>
/// What preparing a print changed in the book (#427: "before/after inspection"), one row to a change: its kind and page, the
/// blocks of the book and the blocks that were printed, each as an excerpt with what differs marked. The print preview has it
/// below its pages and a dialog on its own. It only reads the print; the book and the profile are never changed here.
/// </summary>
public sealed class PrintChangesTable : DockPanel
{
    private readonly TextBlock _empty = WrappedText( "" );
    private readonly SuppressionScope _showing = new();
    private PrintArtifacts? _print;
    private PrintPosition? _selectedPlace;

    public PrintChangesTable()
    {
        List = new()
        {
            // A recycled container is built once without its item.
            ItemTemplate = new FuncDataTemplate<PrintPreparationChange?>( ( change, _ ) => change is null ? new Grid() : ChangeRow( change ) ),
            [ ScrollViewer.HorizontalScrollBarVisibilityProperty ] = ScrollBarVisibility.Disabled
        };
        AutomationProperties.SetName( List, PrintSetupText.PrintChangesTitle );
        AutomationProperties.SetHelpText( List, PrintSetupText.PrintChangesHelp );
        List.ContainerPrepared += ( _, prepared ) =>
        {
            if ( List.Items[ prepared.Index ] is PrintPreparationChange change )
            {
                AutomationProperties.SetName( prepared.Container, Spoken( change ) );
            }
        };
        List.SelectionChanged += ( _, _ ) =>
        {
            if ( _showing.Suppressed )
                return;
            _selectedPlace = Selected?.Place;
            Act( ChangeSelected );
        };
        List.DoubleTapped += ( _, _ ) => Act( ChangeOpened );
        List.AddHandler( KeyDownEvent, ListKeyDown, RoutingStrategies.Tunnel );
        _empty.Name = "PrintChangesNone";
        _empty.Classes.Add( StudioClasses.Muted );
        Header = TableRow( Text( PrintSetupText.PrintChangesKind, StudioClasses.Strong ),
            Text( PrintSetupText.PrintChangesBefore, StudioClasses.Strong ),
            Text( PrintSetupText.PrintChangesAfter, StudioClasses.Strong ) );
        Header.Name = "PrintChangesHeader";
        Children.Add( Docked( Header, Dock.Top ) );
        Children.Add( Docked( _empty, Dock.Top ) );
        Children.Add( List );
    }

    /// <summary>The names of the columns; hidden while no change is listed.</summary>
    private Grid Header { get; }

    /// <summary>The changes in reading order.</summary>
    public ListBox List { get; }

    /// <summary>What the table says instead of rows, or null while it lists changes.</summary>
    public string? Message => _empty.IsVisible ? _empty.Text : null;

    public PrintPreparationChange? Selected => List.SelectedItem as PrintPreparationChange;

    /// <summary>A change was selected: by the reader, or by <see cref="Select"/>.</summary>
    public event Action<PrintPreparationChange>? ChangeSelected;

    /// <summary>The reader pressed Enter on a change or tapped it twice.</summary>
    public event Action<PrintPreparationChange>? ChangeOpened;

    /// <summary>
    /// Lists what preparing a print changed; a part of a print waits for the whole one. In a later print of the book the change at
    /// the place of the selected one is selected again, so a reader who tries settings keeps the row, and the pages stay where they are.
    /// </summary>
    public void Show( PrintArtifacts print, bool partial = false )
    {
        ArgumentNullException.ThrowIfNull( print );
        var changes = partial ? [] : print.PreparationChanges;
        _empty.Text = partial ? PrintSetupText.PrintChangesPartial : PrintSetupText.PrintChangesNone;
        _empty.IsVisible = changes.IsEmpty;
        Header.IsVisible = List.IsVisible = !changes.IsEmpty;
        if ( ReferenceEquals( _print, print ) && List.ItemCount == changes.Length )
            return;
        _print = print;
        using ( _showing.Enter() )
        {
            using ListFocus keyboard = new( List );
            List.ItemsSource = changes;
            if ( _selectedPlace is not null && changes.FirstOrDefault( change => change.Place == _selectedPlace ) is { } same )
            {
                Select( same );
            }
        }
    }

    /// <summary>Selects a change that is listed and brings its row into view.</summary>
    public void Select( PrintPreparationChange change )
    {
        List.SelectedItem = change;
        if ( List.SelectedIndex >= 0 )
        {
            List.ScrollIntoView( List.SelectedIndex );
        }
    }

    private static string KindText( PrintPreparationChangeKind kind ) => kind switch
    {
        PrintPreparationChangeKind.Text => PrintSetupText.PrintChangesText,
        PrintPreparationChangeKind.Structure => PrintSetupText.PrintChangesStructure,
        _ => PrintSetupText.PrintChangesStyle
    };

    private void Act( Action<PrintPreparationChange>? action )
    {
        if ( Selected is { } change )
        {
            action?.Invoke( change );
        }
    }

    private void ListKeyDown( object? sender, KeyEventArgs e )
    {
        if ( e.Key != Key.Enter || e.KeyModifiers != KeyModifiers.None || Selected is null )
            return;
        e.Handled = true;
        Act( ChangeOpened );
    }

    private Grid ChangeRow( PrintPreparationChange change )
    {
        var ( before, after ) = PrintChangeText.Of( change );
        var kind = new StackPanel
        {
            Children = { Text( KindText( change.Kind ), StudioClasses.Strong ) }
        };
        if ( PageText( change ) is { } page )
        {
            kind.Children.Add( Text( page, StudioClasses.Muted ) );
        }

        return TableRow( kind,
            change.Before.IsEmpty ? NoBlock( PrintSetupText.PrintChangesAdded ) : Marked( before, true ),
            change.After.IsEmpty ? NoBlock( PrintSetupText.PrintChangesLeftOut ) : Marked( after, false ) );
    }

    private string? PageText( PrintPreparationChange change ) => _print?.PageFor( change.Place ) is { } page ? ControlsText.Format( PrintSetupText.PrintChangesPage, page + 1 ) : null;

    /// <summary>What assistive technology reads for a row: its kind and page, then both sides.</summary>
    private string Spoken( PrintPreparationChange change )
    {
        var ( before, after ) = PrintChangeText.Of( change );
        var kind = KindText( change.Kind );
        return ControlsText.Format( PrintSetupText.PrintChangesRow,
            PageText( change ) is { } page ? ControlsText.Format( ControlsText.TwoPartDetail, kind, page ) : kind,
            change.Before.IsEmpty ? PrintSetupText.PrintChangesAdded : before.Text,
            change.After.IsEmpty ? PrintSetupText.PrintChangesLeftOut : after.Text );
    }

    private static Grid TableRow( params Control[] cells )
    {
        var row = new Grid
        {
            ColumnDefinitions = StudioLayout.Columns( "PrintChanges.Columns" ),
            ColumnSpacing = StudioLayout.Number( "PrintChanges.ColumnGap" )
        };
        for ( var column = 0; column < cells.Length; column ++ )
        {
            Place( row, cells[ column ], 0, column );
        }

        return row;
    }

    private static TextBlock NoBlock( string text )
    {
        var said = WrappedText( text );
        said.Classes.Add( StudioClasses.Muted );
        return said;
    }

    /// <summary>An excerpt with the words that differ in the colors that the comparison of two prints has for its sides.</summary>
    private static TextBlock Marked( PrintChangeText side, bool before )
    {
        if ( side.Text.Length == 0 )
            return NoBlock( NoValue );
        var ( ink, ground ) = PrintPreviewUnit.ChangeColors( before );
        var text = WrappedText( "" );
        text.Inlines = [];
        var shown = 0;
        foreach ( var range in side.Changed )
        {
            text.Inlines.Add( new Run( side.Text[ shown .. range.Start.Value ] ) );
            var changed = new Run( side.Text[ range ] );
            changed.Bind( TextElement.ForegroundProperty, text.GetResourceObservable( ink ) );
            changed.Bind( TextElement.BackgroundProperty, text.GetResourceObservable( ground ) );
            text.Inlines.Add( changed );
            shown = range.End.Value;
        }

        text.Inlines.Add( new Run( side.Text[ shown .. ] ) );
        return text;
    }
}
