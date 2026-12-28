namespace EliteMud.Game;

/// <summary>
/// A skill that may take the place of a blow when an attack is due, without anyone typing it. Legacy: hit(),
/// "Skills that replace attacks", fight.c:1171
/// </summary>
public sealed record Trigger(SkillId Skill, TriggerChance Chance)
{
    /// <param name="percent">How many of 100 rolls at an attack succeed</param>
    public Trigger(SkillId skill, int percent) : this(skill, new TriggerChance.Percent(percent))
    {
    }
}

/// <summary>How often a trigger succeeds. These are all the kinds there are.</summary>
public abstract record TriggerChance
{
    private TriggerChance()
    {
    }

    /// <summary>A body's own number, whatever its proficiency: 30 is 30 of 100 rolls, and 0 is never.</summary>
    public sealed record Percent(int Of100) : TriggerChance;

    /// <summary>The skill's own, true when it succeeds, which can depend on how well the attacker knows it.</summary>
    /// <param name="Name">What errors call it, such as "tail lash.trigger.chance"</param>
    public sealed record Formula(string Name, string Text) : TriggerChance;
}
