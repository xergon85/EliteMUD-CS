using EliteMud.Server;

namespace EliteMud.Tests.Server;

/// <summary>The count of who waits for a character's lock, which <see cref="OneSessionTests"/> goes by.</summary>
public sealed class OneSessionLocksTests
{
    private const int Thor = 1;
    private const int Loki = 2;

    [Fact]
    public async Task OnlyThoseWhoWait_AreCounted_UntilTheyGetInOrGiveUp()
    {
        var locks = new CharacterLocks();
        using var givesUp = new CancellationTokenSource();
        Assert.Equal(0, locks.Waiting(Thor));

        var holder = await locks.EnterAsync(Thor, CancellationToken.None);
        Assert.Equal(0, locks.Waiting(Thor));

        var next = locks.EnterAsync(Thor, CancellationToken.None);
        var cancelled = locks.EnterAsync(Thor, givesUp.Token);
        Assert.Equal(2, locks.Waiting(Thor));
        Assert.Equal(0, locks.Waiting(Loki));

        givesUp.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => cancelled);
        Assert.Equal(1, locks.Waiting(Thor));

        holder.Dispose();
        using (await next)
        {
            Assert.Equal(0, locks.Waiting(Thor));
        }
    }
}
