using System.Text.Json.Nodes;
using EliteMud.Application.Affects;
using EliteMud.Application.Formulas;
using EliteMud.Application.Skills;
using EliteMud.Application.World;
using EliteMud.Game;
using EliteMud.Scripting;

namespace EliteMud.Application.Effects;

/// <summary>Give the victim this affect, worked out whole, unless the save named, if any, helps them.</summary>
public sealed record Afflict(Affect Fresh, SaveChoice Save, AfflictTexts Texts);

/// <summary>Whether the victim has the affect now, and what is read then.</summary>
public sealed record Afflicted(bool Landed, AfflictTexts Texts);

/// <summary>What is read when the affect lands; null where the content says nothing, and then nothing is.</summary>
public sealed record AfflictTexts(string? Victim, string? Room);

/// <summary>
/// <c>afflict</c> in the content: an enemy gets an affect that has a file of its own, such as blindness. The file says what
/// the affect is; the effect says for how long, what resists it and what is read.
/// </summary>
public sealed class AfflictEffect : EffectKind<HostileUse, Afflict, Afflicted>
{
    private static readonly NumberField<LevelInputs> Duration =
        new("duration", "game hours it lasts, the hour it comes to 0 its last", Randomness.Allowed) { AtLeast = 0 };

    private static readonly EffectField<SaveChoice> Save =
        new SavingThrowField("save", "saving throw that keeps it away, or none").Or(SavingThrowField.NoSave);

    private static readonly EffectField<string> Victim = new TextField("victim", "line the victim gets").Or("");

    private static readonly EffectField<string> Room = new TextField("room", "line the others in the room see").Or("");

    private static readonly EffectField<AfflictTexts> Messages = new ObjectField<AfflictTexts>("messages", "lines it says",
            messages => new AfflictTexts(Text(messages.Get(Victim)), Text(messages.Get(Room))), Victim, Room)
        .Or(new JsonObject());

    private readonly AffectField _affect;

    /// <param name="affects">The affects content can name</param>
    public AfflictEffect(AffectCatalog affects) => _affect = new AffectField("affect", "affect it gives", affects);

    public override string Kind => "afflict";

    public override string Purpose => "gives an enemy who doesn't resist it an affect that has a file of its own";

    public override IReadOnlyList<EffectField> Fields => [_affect, Duration, Save, Messages];

    public override bool ForSkillsOnly => true;

    protected override bool OnlyAdds => true;

    protected override Afflict Resolve(BoundFields fields, HostileUse use) => new(
        fields.Get(_affect).Lasting(fields.Get(Duration).At(new LevelInputs(use.Level)), use.Level, use.Origin),
        fields.Get(Save), fields.Get(Messages));

    protected override IEnumerable<SkillMessage> Tell(Afflicted result, HostileUse use, EffectOwner owner)
    {
        if (result is { Landed: true, Texts.Victim: { } victim })
        {
            yield return new SkillMessage(SkillMessageTarget.Victim, victim, use.Attack.Victim);
        }

        if (result is { Landed: true, Texts.Room: { } room })
        {
            yield return new SkillMessage(SkillMessageTarget.Others, room, use.Attack.Victim);
        }
    }

    private static string? Text(string written) => written.Length == 0 ? null : written;
}

/// <summary>
/// Gives the victim the affect, players and mobs alike, after the save. One that is on already is renewed, so that nobody has
/// it twice.
/// </summary>
/// <param name="renewal">What the hours left and the fresh ones come to</param>
public sealed class AfflictHandler(EffectiveStats stats, IRenewalPolicy renewal)
    : IEffectHandler<HostileUse, Afflict, Afflicted>
{
    public Afflicted Apply(Afflict afflict, HostileUse use)
    {
        var victim = use.Attack.Victim;
        if (afflict.Save is SaveChoice.Against(var save) && stats.Saves(victim, save))
        {
            return new Afflicted(false, afflict.Texts);
        }

        AffectParts.Give(victim, afflict.Fresh, renewal.Renew);
        return new Afflicted(true, afflict.Texts);
    }
}
