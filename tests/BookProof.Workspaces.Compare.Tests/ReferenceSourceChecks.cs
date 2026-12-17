using Vipl.BookProof.Core;
using Xunit;

namespace Vipl.BookProof.Workspaces.Compare.Tests;

// #646 and #433 (8ee06a55). Each test uses an independent host and the same live command sequence.
public sealed class ReferenceSourceTests
{
    private const string Original = ReferenceSourceCommands.Original;
    private const string Pdf = ReferenceSourceCommands.Pdf;
    private ReferenceSourceState _current = new( new(), HasOriginal: true, HasPdf: true );
    private readonly List<ReferenceVisibility> _changes = [];
    private string _language = "en-";
    private readonly ReferenceSourceCommands _commands;

    public ReferenceSourceTests() => _commands = new( () => _current, Apply, key => _language + key );

    private async Task AssertLastSourceAsync( string visible, string missing, string attach )
    {
        Assert.Equal( attach, _commands.Unavailable( missing ) );
        Assert.Equal( "sr-KeepOneReferenceVisible", _commands.Unavailable( visible ) );
        await _commands.ExecuteAsync( visible );
    }

    [ Fact ]
    public async Task SwitchingSourcesUsesTheActiveLanguage()
    {
        Assert.Equal( [ ( "reference-original", "ShowOriginalReference" ), ( "reference-pdf", "ShowPdfReference" ) ],
            ReferenceSourceCommands.Definitions.AsEnumerable() );
        await ExchangeReferencesAsync();
        Assert.True( _current.IsChecked( Original ) );
        Assert.True( _current.IsChecked( Pdf ) );
        Assert.Equal<ReferenceVisibility>( [
            new( true, true, "en-OriginalReferenceHiddenStatus" ),
            new( false, false, "sr-PdfReferenceHiddenStatus" ),
            new( false, true, "sr-PdfReferenceShownStatus" ),
            new( true, true, "sr-OriginalReferenceHiddenStatus" ),
            new( false, true, "sr-OriginalReferenceShownStatus" )
        ],
            _changes );
    }

    // #433. An omitted source must not stay checked after a project or mode change.
    [ Fact ]
    public async Task RefusedCommandsCannotHideTheLastReferenceOrEditTheHost()
    {
        await ExchangeReferencesAsync();
        var before = _changes.ToArray();
        _current = new( new()
        {
            ThreeWay = true
        }, HasOriginal: false, HasPdf: true );
        Assert.False( _current.IsChecked( Original ) );
        Assert.True( _current.IsChecked( Pdf ) );
        await AssertLastSourceAsync( Pdf, Original, "sr-AttachOriginalToShowIt" );
        _current = new( new()
        {
            ThreeWay = true
        }, HasOriginal: true, HasPdf: false );
        Assert.False( _current.IsChecked( Pdf ) );
        await AssertLastSourceAsync( Original, Pdf, "sr-AttachPdfToShowIt" );
        _current = new( new()
        {
            Mode = WorkMode.Edit
        }, HasOriginal: true, HasPdf: true );
        Assert.False( _current.IsChecked( Original ) );
        Assert.False( _current.IsChecked( Pdf ) );
        Assert.Equal( "sr-ReferenceSourcesNeedComparison", _commands.Unavailable( Original ) );
        await _commands.ExecuteAsync( Pdf );
        Assert.Equal( 5, _changes.Count );
        Assert.Equal( before, _changes );
    }

    private async Task ExchangeReferencesAsync()
    {
        Assert.True( _current.IsChecked( Original ) );
        Assert.False( _current.IsChecked( Pdf ) );
        await _commands.ExecuteAsync( Original );
        Assert.False( _current.IsChecked( Original ) );
        Assert.True( _current.IsChecked( Pdf ) );
        _language = "sr-";
        await _commands.ExecuteAsync( Pdf );
        Assert.True( _current.IsChecked( Original ) );
        Assert.False( _current.IsChecked( Pdf ) );
        await _commands.ExecuteAsync( Pdf );
        await _commands.ExecuteAsync( Original );
        await _commands.ExecuteAsync( Original );
    }

    private Task Apply( ReferenceVisibility change )
    {
        _changes.Add( change );
        _current.Workspace.OriginalReferenceHidden = change.HideOriginal;
        _current.Workspace.ThreeWay = change.ShowPdf;
        return Task.CompletedTask;
    }
}
