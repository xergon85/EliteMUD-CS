using System.Text.Json.Nodes;
using EliteMud.Application.Effects;
using EliteMud.Application.Formulas;
using EliteMud.Application.Skills;
using EliteMud.Application.Stats;
using EliteMud.Game;
using EliteMud.Scripting;

namespace EliteMud.Tests.Effects;

/// <summary>What <c>test-fields</c> comes to for one use: every field worked out, and nothing given to anyone.</summary>
public sealed record Fielded(int Duration, IReadOnlyList<IStatModifier> Modifiers, FieldMessages Messages);

/// <summary>Text as the content wrote it, never rendered here.</summary>
public sealed record FieldMessages(string Recipient, string Room);

/// <summary>One entry of <c>modifiers</c>: a stat the catalog lets effects change, and its amount by level.</summary>
public sealed record FieldBonus(StatInfo Stat, BoundNumber<LevelInputs> Amount);

/// <summary>
/// <c>test-fields</c>, only in the tests: the shape a timed bonus needs (a duration, a list of stat bonuses, optional
/// messages), declared once. Its handler gives back what it is asked, so a test can see every field's value.
/// </summary>
public sealed class FieldsEffect : EffectKind<FriendlyUse, Fielded, Fielded>
{
    public static readonly NumberField<LevelInputs> Duration =
        new("duration", "game hours it lasts", Randomness.Allowed);

    private static readonly StatField Stat = new("stat", "the stat it changes");

    private static readonly NumberField<LevelInputs> Amount =
        new("modifier", "how much it changes the stat, the same at every use", Randomness.Forbidden);

    public static readonly ListField<FieldBonus> Modifiers = new("modifiers", "the stats it changes",
        new ObjectField<FieldBonus>("bonus", "a stat and how much it changes",
            bonus => new FieldBonus(bonus.Get(Stat), bonus.Get(Amount)), Stat, Amount));

    private static readonly TextField Recipient = new("recipient", "what the recipient is told");

    private static readonly EffectField<string> Room = new TextField("room", "what the room is told").Or("");

    public static readonly EffectField<FieldMessages> Messages = new ObjectField<FieldMessages>(
            "messages", "what it says",
            messages => new FieldMessages(messages.Get(Recipient), messages.Get(Room)), Recipient, Room)
        .Or(new JsonObject { ["recipient"] = "You feel different." });

    public override string Kind => "test-fields";

    public override string Purpose => "works out every field and gives nothing";

    public override IReadOnlyList<EffectField> Fields => [Duration, Modifiers, Messages];

    protected override Fielded Resolve(BoundFields fields, FriendlyUse use)
    {
        var level = new LevelInputs(use.Level);
        return new Fielded(
            fields.Get(Duration).At(level),
            fields.Get(Modifiers).Select(bonus => bonus.Stat.Modifier(bonus.Amount.At(level))!).ToList(),
            fields.Get(Messages));
    }

    protected override IEnumerable<SkillMessage> Tell(Fielded result, FriendlyUse use, EffectOwner owner) => [];
}

/// <summary>Gives back what it is asked, and notes it.</summary>
public sealed class FieldsHandler : IEffectHandler<FriendlyUse, Fielded, Fielded>
{
    public List<Fielded> Asked { get; } = [];

    public Fielded Apply(Fielded effect, FriendlyUse use)
    {
        Asked.Add(effect);
        return effect;
    }
}
