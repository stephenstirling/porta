using Porta.Services;
using Xunit;

namespace Porta.Tests;

public sealed class IntegraLaunchTests
{
    [Fact]
    public void Updates_switch_matches_the_one_Integra_and_Arca_use()
    {
        Assert.Equal("--updates", Integra.UpdatesArgument);
    }
}
