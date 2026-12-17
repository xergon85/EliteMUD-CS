using System.Diagnostics;
using System.Text.Json.Nodes;
using EliteMud.Application.Affects;
using EliteMud.Application.Formulas;
using EliteMud.Application.Skills;
using EliteMud.Application.Stats;
using EliteMud.Game;
using EliteMud.Scripting;

namespace EliteMud.Application.Effects;

/// <summary>
/// What apply_affect comes to for one use: the affect of that definition, fresh, its hours and bonuses worked out at
/// the use's level, before anything changes.
/// </summary>
public sealed record ApplyAffect(ContentAffect Definition, Affect Fresh);

/// <summary>
/// The affect apply_affect gave, the hours it has, and, when it renewed one that was on, the hours that one had left.
/// </summary>
public sealed record AffectGiven(ContentAffect Affect, int Hours, int? HadLeft);

/// <summary>What the content says an affect tells; null where it says nothing, and the game's own line is used.</summary>
public sealed record AffectTexts(string? Recipient, string? Room, string? WearOff);

/// <summary>
/// <c>apply_affect</c> in the content (legacy mag_affects, magic.c:526): bonuses to stats for a time, as one affect of
/// its spell on the target, with one timer. A recast while it is on renews the time by the effect's renewal policy.
/// </summary>
public sealed class ApplyAffectEffect : EffectKind<FriendlyUse, ApplyAffect, AffectGiven>
{
    /// <summary>Game hours, at the level whoever gives it supplies; it may roll, once each time it is given.</summary>
    private static readonly NumberField<LevelInputs> Duration =
        new("duration", "game hours it lasts, the hour it comes to 0 its last", Randomness.Allowed) { AtLeast = 0 };

    private static readonly StatField Stat = new("stat", "stat it changes");

    /// <summary>Worked out again when a saved affect is restored, so it may not roll.</summary>
    private static readonly NumberField<LevelInputs> Amount =
        new("modifier", "amount it changes the stat by, at the level it is given at", Randomness.Forbidden) { Whole = true };

    private static readonly ListField<AffectBonus> Modifiers = new("modifiers", "stats it changes",
        new ObjectField<AffectBonus>("bonus", "stat and the amount it changes",
            bonus => Bonus(bonus.Get(Stat), bonus.Get(Amount)), Stat, Amount))
    {
        // Each stat once: a save of bonuses without their level tells them apart by their stat
        AtLeastOne = true, UniqueBy = (Stat, bonus => bonus.Stat.Key)
    };

    private static readonly EffectField<string> Recipient =
        new TextField("recipient", "line the one it lands on gets, instead of that it was cast").Or("");

    private static readonly EffectField<string> Room = new TextField("room", "line the others in the room see").Or("");

    private static readonly EffectField<string> WearOff =
        new TextField("wearOff", "line the one it was on gets when it wears off").Or("");

    private static readonly EffectField<AffectTexts> Messages = new ObjectField<AffectTexts>("messages", "lines it says",
            messages => new AffectTexts(Text(messages.Get(Recipient)), Text(messages.Get(Room)),
                Text(messages.Get(WearOff))),
            Recipient, Room, WearOff)
        .Or(new JsonObject());

    private readonly EffectField<IRenewalPolicy> _renewal;

    /// <param name="renewals">The renewal policies content can name; the content's default is "average"</param>
    public ApplyAffectEffect(RenewalPolicies renewals)
    {
        _renewal = new NamedField<IRenewalPolicy>(
            "renewal", "way a recast renews the time left of one that is on", renewals).Or("average");
    }

    public override string Kind => "apply_affect";

    public override string Purpose => "gives the target bonuses to stats for a time, renewed by a recast";

    public override IReadOnlyList<EffectField> Fields => [Duration, _renewal, Modifiers, Messages];

    protected override IAffectDefinition Affect(BoundFields fields, EffectOwner owner) => new ContentAffect(
        owner, fields.Get(Duration), fields.Get(_renewal), fields.Get(Modifiers), fields.Get(Messages));

    protected override ApplyAffect Resolve(BoundFields fields, FriendlyUse use) =>
        throw new UnreachableException("apply_affect is always bound with its affect");

    protected override ApplyAffect Resolve(BoundFields fields, FriendlyUse use, IAffectDefinition affect) =>
        new((ContentAffect)affect, affect.Give(use.Level, use.Origin));

    protected override IEnumerable<SkillMessage> Tell(AffectGiven given, FriendlyUse use, EffectOwner owner) =>
        AffectMessages.Cast(given.Affect, owner.Name, use.Actor, use.Target);

    /// <summary>A bonus to the stat the content names: the catalog's stat makes it, by the level given or none.</summary>
    private static AffectBonus Bonus(StatInfo stat, BoundNumber<LevelInputs> amount) =>
        stat.Bonus(level => level is { } known ? amount.At(new LevelInputs(known)) : amount.WithoutInputs())
        ?? throw new InvalidOperationException($"Stat '{stat.Key}' takes no modifier, so no affect can change it.");

    private static string? Text(string written) => written.Length == 0 ? null : written;
}

/// <summary>
/// An affect as the content defines it, made once for its spell when the content is bound. The same definition gives
/// it, renews it and restores it from a save.
/// </summary>
public sealed class ContentAffect : IAffectDefinition
{
    private readonly BoundNumber<LevelInputs> _duration;
    private readonly IRenewalPolicy _renewal;

    internal ContentAffect(
        EffectOwner owner, BoundNumber<LevelInputs> duration, IRenewalPolicy renewal,
        IReadOnlyList<AffectBonus> bonuses, AffectTexts texts)
    {
        (Source, Name, _duration, _renewal, Bonuses) = (owner.Source, owner.DisplayName, duration, renewal, [.. bonuses]);
        (ToCharMessage, ToRoomMessage, WearOffMessage) = (texts.Recipient, texts.Room, texts.WearOff);
    }

    public AffectSource Source { get; }

    public string Name { get; }

    public string? ToCharMessage { get; }

    public string? ToRoomMessage { get; }

    public string? WearOffMessage { get; }

    public IReadOnlyList<AffectBonus> Bonuses { get; }

    public int Duration(int level) => _duration.At(new LevelInputs(level));

    /// <summary>The hours a recast leaves it with, by its renewal policy.</summary>
    /// <exception cref="InvalidOperationException">If the policy gives fewer than 0</exception>
    public int Renew(int left, int fresh)
    {
        var hours = _renewal.Renew(left, fresh);
        return hours >= 0
            ? hours
            : throw new InvalidOperationException(
                $"{Name}: renewing {left} hours left with a fresh {fresh} came to {hours}, below 0.");
    }
}

/// <summary>
/// Gives an affect, worked out whole already, to anyone, players and mobs alike: renewing the time left of one of its
/// source that is on, then on the target in one step.
/// </summary>
public sealed class ApplyAffectHandler : IEffectHandler<FriendlyUse, ApplyAffect, AffectGiven>
{
    public AffectGiven Apply(ApplyAffect apply, FriendlyUse use)
    {
        var target = use.Target;
        var affect = apply.Fresh;
        int? left = target.Affects.FirstOrDefault(on => on.Source == affect.Source)?.DurationHours;
        if (left is { } hours)
        {
            affect.DurationHours = apply.Definition.Renew(hours, affect.DurationHours);
        }

        target.AddAffect(affect);
        return new AffectGiven(apply.Definition, affect.DurationHours, left);
    }
}
