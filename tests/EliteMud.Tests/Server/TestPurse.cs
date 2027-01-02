using EliteMud.Game;

namespace EliteMud.Tests.Server;

internal static class TestPurse
{
    /// <summary>The purse has exactly this many coins, whatever it had.</summary>
    public static void Hold(this Purse purse, int coins)
    {
        purse.Empty();
        purse.Add(coins);
    }
}
