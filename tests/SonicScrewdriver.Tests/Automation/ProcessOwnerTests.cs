using SonicScrewdriver.Automation;
using Xunit;

namespace SonicScrewdriver.Tests.Automation;

public class ProcessOwnerTests
{
    private static Dictionary<int, (int Parent, string Exe)> Tree(params (int Pid, int Parent, string Exe)[] items) =>
        items.ToDictionary(i => i.Pid, i => (i.Parent, i.Exe));

    [Fact]
    public void A_web_view_belongs_to_the_program_that_started_it()
    {
        var tree = Tree((10, 1, "game.exe"), (20, 10, "msedgewebview2.exe"), (30, 20, "msedgewebview2.exe"));
        Assert.Equal((10, "game.exe"), ProcessNames.Owner(tree, 30, ProcessNames.WebView2));
    }

    [Fact]
    public void The_exe_name_is_compared_without_case()
    {
        var tree = Tree((10, 1, "Game.exe"), (20, 10, "MSEdgeWebView2.exe"));
        Assert.Equal((10, "Game.exe"), ProcessNames.Owner(tree, 20, ProcessNames.WebView2));
    }

    [Fact]
    public void A_missing_parent_gives_no_owner()
    {
        var tree = Tree((20, 99, "msedgewebview2.exe"));
        Assert.Null(ProcessNames.Owner(tree, 20, ProcessNames.WebView2));
    }

    [Fact]
    public void A_loop_ends_without_an_owner()
    {
        var tree = Tree((20, 30, "msedgewebview2.exe"), (30, 20, "msedgewebview2.exe"));
        Assert.Null(ProcessNames.Owner(tree, 20, ProcessNames.WebView2));
    }

    [Fact]
    public void The_real_process_list_gives_a_parent_for_the_test_host()
    {
        // Not a web view: the first process of the chain is already an owner of itself.
        var self = Environment.ProcessId;
        Assert.NotNull(ProcessNames.OwnerOf(self, "msedgewebview2.exe"));
    }
}
