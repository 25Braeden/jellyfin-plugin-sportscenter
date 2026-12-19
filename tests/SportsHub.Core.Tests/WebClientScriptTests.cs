using System;
using Xunit;

namespace SportsHub.Core.Tests;

public class WebClientScriptTests
{
    private const string Page = "<!doctype html><html><head><title>Jellyfin</title></head><body><div id=\"reactRoot\"></div></body></html>";
    private const string Url = "../SportsHub/Web/client.js?v=abc";

    [Fact]
    public void Adds_one_script_tag_at_the_end_of_the_head()
    {
        var page = WebClientScript.Add(Page, Url);
        Assert.Contains("<script defer src=\"" + Url + "\"></script><!--/SportsHub--></head>", page, StringComparison.Ordinal);
    }

    [Fact]
    public void Adding_twice_leaves_one_tag_with_the_newest_url()
    {
        var page = WebClientScript.Add(WebClientScript.Add(Page, Url), Url + "2");
        Assert.Equal(WebClientScript.Add(Page, Url + "2"), page);
    }

    [Fact]
    public void Removing_restores_the_original_page()
        => Assert.Equal(Page, WebClientScript.Remove(WebClientScript.Add(Page, Url)));

    [Fact]
    public void A_page_without_a_head_is_left_alone()
        => Assert.Equal("<p>Error</p>", WebClientScript.Add("<p>Error</p>", Url));

    [Fact]
    public void The_url_cannot_break_out_of_the_tag()
        => Assert.DoesNotContain("\"><b>", WebClientScript.Add(Page, "x\"><b>"), StringComparison.Ordinal);
}
