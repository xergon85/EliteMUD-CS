namespace EliteMud.Tests.Spells;

/// <summary>
/// Dice that show the numbers given for a range, in order, and then the highest, so a spell isn't resisted or saved
/// against unless a test says so; concentration always holds. Every roll is kept, so a test can tell which were made.
/// </summary>
internal sealed class ScriptedDice : Random
{
    private readonly Dictionary<(int Min, int Max), Queue<int>> _script = new();
    private readonly List<(int Min, int Max)> _rolls = [];

    /// <summary>The next rolls from <paramref name="min"/> to <paramref name="max"/>, both included.</summary>
    public ScriptedDice Then(int min, int max, params int[] shown)
    {
        var queue = _script.TryGetValue((min, max), out var known) ? known : _script[(min, max)] = new Queue<int>();
        foreach (var number in shown)
        {
            queue.Enqueue(number);
        }

        return this;
    }

    /// <summary>How many rolls from min to max were made, both included.</summary>
    public int Rolls(int min, int max) => _rolls.Count(roll => roll == (min, max));

    public void Forget() => _rolls.Clear();

    public override int Next(int minValue, int maxValue)
    {
        var range = (minValue, maxValue - 1);
        _rolls.Add(range);
        return _script.TryGetValue(range, out var queue) && queue.TryDequeue(out var shown) ? shown
            : range == (1, 101) ? 1
            : maxValue - 1;
    }

    public override int Next(int maxValue) => maxValue - 1;

    public override double NextDouble() => 0;
}
