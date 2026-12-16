using System.Collections;

namespace EliteMud.Application.Affects;

/// <summary>
/// How a recast renews an affect that is on: from the hours it has left and a fresh one's, the hours it has now. It
/// decides time only, once per successful recast; what the affect gives is the fresh one's.
/// </summary>
public interface IRenewalPolicy
{
    int Renew(int left, int fresh);
}

/// <summary>
/// Halfway between the hours left and a fresh one's, rounded down (legacy affect_join with avg_dur, handler.c:421, as
/// magic.c:526–544 asks for armor and bless), worked out once for the whole affect.
/// </summary>
public sealed class AverageRenewal : IRenewalPolicy
{
    public int Renew(int left, int fresh) => (int)Math.Floor(((long)left + fresh) / 2.0);
}

/// <summary>The renewal policies content can name, each by its name.</summary>
public sealed class RenewalPolicies : IEnumerable<KeyValuePair<string, IRenewalPolicy>>
{
    private readonly Dictionary<string, IRenewalPolicy> _policies = new(StringComparer.Ordinal);

    /// <exception cref="InvalidOperationException">If the name is added twice</exception>
    public RenewalPolicies Add(string name, IRenewalPolicy policy)
    {
        if (!_policies.TryAdd(name, policy))
        {
            throw new InvalidOperationException($"Renewal policy '{name}' is added twice.");
        }

        return this;
    }

    public IEnumerator<KeyValuePair<string, IRenewalPolicy>> GetEnumerator() => _policies.GetEnumerator();

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
}
