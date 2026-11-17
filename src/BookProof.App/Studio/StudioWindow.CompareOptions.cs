using Avalonia.Controls;
using Avalonia.Layout;
using BookProof.Core;

namespace BookProof.App;

public sealed partial class StudioWindow
{
    private Menu CompareOptionsMenu( )
    {
        var root = Named( "StudioComparisonOptions", new MenuItem
        {
            Header = "Options ▾"
        } );
        var scope = new MenuItem
        {
            Header = "Text content"
        };
        foreach ( var ( label, id ) in new[ ]
        {
            ( "Main text", "compare-main" ),
            ( "Footnotes/endnotes", "compare-notes" ),
            ( "Main text + footnotes", "compare-all" )
        } )
        {
            var item = new MenuItem
            {
                Header = label,
                Tag = id,
                ToggleType = MenuItemToggleType.Radio,
                IsChecked = id == "compare-main"
            };
            scope.Items.Add( item );
            Track( id, item );
        }
        root.Items.Add( scope );
        var grouping = new MenuItem
        {
            Header = "Group changes by file",
            ToggleType = MenuItemToggleType.CheckBox
        };
        Track( "group-changes-file", grouping );
        root.Items.Add( grouping );
        foreach ( var ( label, id ) in new[ ]
        {
            ( "Semantic text", "semantic" ),
            ( "Source diff", "source-diff" )
        } )
        {
            var item = new MenuItem
            {
                Header = label,
                Tag = id
            };
            root.Items.Add( item );
            Track( id, item );
        }
        root.Items.Add( new Separator( ) );
        foreach ( var ( label, id, help ) in new[ ]
        {
            ( "Ignore whitespace", "ignore-whitespace", "Compare semantic text tokens without whitespace tokens. Word boundaries, case, punctuation and numbers remain significant. Book text and exported whitespace do not change." ),
            ( "Ignore soft hyphens", "ignore-soft-hyphens", "Ignore U+00AD discretionary hyphens when comparing text. Ordinary hyphens remain significant. Source soft hyphens are preserved." ),
            ( "Include hidden text", "include-hidden", "Include text hidden by supported CSS and HTML visibility rules. Scripts and style code remain excluded; resources are never executed or fetched." )
        } )
        {
            var item = new MenuItem
            {
                Header = label,
                Tag = id,
                ToggleType = MenuItemToggleType.CheckBox
            };
            Explain( item, help );
            root.Items.Add( item );
            Track( id, item );
        }
        return new Menu
        {
            Items =
            {
                root
            },
            VerticalAlignment = VerticalAlignment.Center
        };
    }

    private static string ContentScopeLabel( TextScope scope )=>scope switch
    {
        TextScope.Footnotes=>"Footnotes",
        TextScope.All=>"Main text + footnotes",
        _=>"Main text"
    };

    private void UpdateCompareScopeControls( )
    {
        var options = Session.Project.Options;
        var scope = options.Scope;
        foreach ( var ( id, value ) in new[ ]
        {
            ( "compare-main", TextScope.MainText ),
            ( "compare-notes", TextScope.Footnotes ),
            ( "compare-all", TextScope.All )
        } )
        {
            foreach ( var item in ( Commands.GetValueOrDefault( id ) ?? [ ] ).OfType<MenuItem>( ) )
            {
                item.IsChecked = scope == value;
            }
        }

        var parent = this.FindControl<MenuItem>( "StudioComparisonOptions" ) !;
        var caption = scope == TextScope.MainText ? "Options":scope == TextScope.Footnotes ? "Options · Notes":"Options · All text";
        parent.Header = caption + ( ! options.IgnoreWhitespace || ! options.IgnoreSoftHyphens || options.IncludeHidden ? " · Custom ▾":" ▾" );
        foreach ( var id in new[ ]
        {
            "compare-main",
            "compare-notes",
            "compare-all",
            "ignore-whitespace",
            "ignore-soft-hyphens",
            "include-hidden"
        } )
        {
            foreach ( var item in ( Commands.GetValueOrDefault( id ) ?? [ ] ).OfType<MenuItem>( ) )
            {
                item.IsEnabled = CommandUnavailable( id ) == null;
            }
        }

        foreach ( var ( id, value ) in new[ ]
        {
            ( "ignore-whitespace", options.IgnoreWhitespace ),
            ( "ignore-soft-hyphens", options.IgnoreSoftHyphens ),
            ( "include-hidden", options.IncludeHidden )
        } )
        {
            foreach ( var item in ( Commands.GetValueOrDefault( id ) ?? [ ] ).OfType<MenuItem>( ) )
            {
                item.IsChecked = value;
            }
        }

        var summary = $"Comparison content: {ContentScopeLabel( scope )}. Ignore whitespace: {( options.IgnoreWhitespace ? "On":"Off" )}. Ignore soft hyphens: {( options.IgnoreSoftHyphens ? "On":"Off" )}. Hidden text: {( options.IncludeHidden ? "Included":"Excluded" )}. Committed sources; pending drafts are not compared. Current HTML / Entire EPUB only controls the document view.";
        Describe( parent, "Comparison options", summary );
    }

    private async Task SetComparisonContentAsync( TextScope scope )
    {
        if ( CommandUnavailable( "compare-main" ) is { } reason )
        {
            GlobalStatus.Text = reason;
            return;
        }
        Session.Project.Options = Session.Project.Options with
        {
            Scope = scope
        };
        Session.Touch( );
        await RefreshLiveAsync( );
        GlobalStatus.Text = "Comparison content: " + ContentScopeLabel( scope ) + " · committed sources";
    }
    private async Task ToggleComparisonOptionAsync( string command )
    {
        if ( CommandUnavailable( command ) is { } reason )
        {
            GlobalStatus.Text = reason;
            return;
        }
        var options = Session.Project.Options;
        var updated = command switch
        {
            "ignore-whitespace"=>options with
            {
                IgnoreWhitespace = ! options.IgnoreWhitespace
            },
            "ignore-soft-hyphens"=>options with
            {
                IgnoreSoftHyphens = ! options.IgnoreSoftHyphens
            },
            "include-hidden"=>options with
            {
                IncludeHidden = ! options.IncludeHidden
            },
            _=>throw new ArgumentOutOfRangeException( nameof( command ) )
        };
        Session.Project.Options = updated;
        Session.Touch( );
        await RefreshLiveAsync( );
        GlobalStatus.Text = "Comparison options updated · committed sources · drafts retained";
    }
}
